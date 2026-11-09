using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.UIElements;

namespace Rostok.UI.Hints
{
    public sealed class VectorSceneData
    {
        public sealed class Layer { public string Id, Svg, Parent; public Vector2 Pivot; }
        public struct Key { public float Time, Value; public string Ease; }
        public sealed class Track { public string Layer, Prop; public Key[] Keys; }
        public struct Caption { public float Time; public string Text; }
        public sealed class Parameter { public string Prop; public string[] Layers; public readonly Dictionary<string, float[]> Values = new Dictionary<string, float[]>(); }
        public Vector2 Size;
        public float Duration;
        public bool Loop;
        public readonly List<Layer> Layers = new List<Layer>();
        public readonly List<Track> Tracks = new List<Track>();
        public readonly List<Caption> Captions = new List<Caption>();
        public readonly Dictionary<string, Parameter> Params = new Dictionary<string, Parameter>();

        public static float Default(string prop) => prop == "s" || prop == "sx" || prop == "sy" || prop == "opacity" ? 1f : 0f;
        static bool IsProperty(string prop) => prop == "x" || prop == "y" || prop == "rot" || prop == "s" || prop == "sx" || prop == "sy" || prop == "opacity";
        public static float Ease(float t, string ease)
        {
            t = Mathf.Clamp01(t);
            switch (ease)
            {
                case "in": return t * t * t;
                case "out": return 1f - Mathf.Pow(1f - t, 3);
                case "inOut": return t < .5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3) / 2f;
                case "step": return t < 1f ? 0f : 1f;
                default: return t;
            }
        }
        public static float Evaluate(Key[] keys, float time, float fallback = 0)
        {
            if (keys == null || keys.Length == 0) return fallback;
            if (time < keys[0].Time) return keys[0].Value;
            for (int i = 1; i < keys.Length; i++)
                if (time < keys[i].Time)
                {
                    float span = keys[i].Time - keys[i - 1].Time;
                    return Mathf.LerpUnclamped(keys[i - 1].Value, keys[i].Value, Ease((time - keys[i - 1].Time) / span, keys[i].Ease));
                }
            return keys[keys.Length - 1].Value;
        }
        public string CaptionAt(float time)
        {
            string text = "";
            foreach (var caption in Captions) { if (caption.Time > time) break; text = caption.Text; }
            return text;
        }
        public static VectorSceneData Parse(string json)
        {
            var root = (Dictionary<string, object>)SceneJson.Read(json);
            var data = new VectorSceneData();
            var size = List(root["size"]);
            data.Size = new Vector2(Number(size[0]), Number(size[1]));
            data.Duration = root.TryGetValue("duration", out var duration) ? Number(duration) : 6f;
            if (data.Size.x <= 0 || data.Size.y <= 0 || data.Duration <= 0) throw new FormatException("Scene size and duration must be positive");
            data.Loop = root.TryGetValue("loop", out var loop) && (bool)loop;
            var ids = new HashSet<string>();
            foreach (var item in List(root["layers"]))
            {
                var row = Map(item);
                var layer = new Layer { Id = (string)row["id"], Svg = (string)row["svg"], Pivot = data.Size * .5f };
                if (!ids.Add(layer.Id)) throw new FormatException("Duplicate layer: " + layer.Id);
                if (layer.Svg.Contains("..") || Path.IsPathRooted(layer.Svg)) throw new FormatException("Layer SVG must be relative");
                if (row.TryGetValue("parent", out var parent)) layer.Parent = (string)parent;
                if (row.TryGetValue("pivot", out var pivot)) { var p = List(pivot); layer.Pivot = new Vector2(Number(p[0]), Number(p[1])); }
                data.Layers.Add(layer);
            }
            foreach (var layer in data.Layers)
            {
                var visited = new HashSet<string> { layer.Id };
                var parent = layer.Parent;
                while (!string.IsNullOrEmpty(parent))
                {
                    if (!ids.Contains(parent) || !visited.Add(parent)) throw new FormatException("Missing or cyclic parent: " + parent);
                    parent = data.Layers.Find(l => l.Id == parent).Parent;
                }
            }
            if (root.TryGetValue("tracks", out var tracks)) foreach (var item in List(tracks))
            {
                var row = Map(item);
                var track = new Track { Layer = (string)row["layer"], Prop = (string)row["prop"] };
                if (!ids.Contains(track.Layer) || !IsProperty(track.Prop)) throw new FormatException("Invalid track: " + track.Layer + "/" + track.Prop);
                var keys = new List<Key>();
                foreach (var entry in List(row["keys"]))
                {
                    var k = List(entry); var key = new Key { Time = Number(k[0]), Value = Number(k[1]), Ease = k.Count > 2 ? (string)k[2] : "linear" };
                    if (key.Time < 0) throw new FormatException("Key time cannot be negative");
                    if (key.Ease != "linear" && key.Ease != "in" && key.Ease != "out" && key.Ease != "inOut" && key.Ease != "step") throw new FormatException("Unknown ease: " + key.Ease);
                    keys.Add(key);
                }
                track.Keys = keys.OrderBy(k => k.Time).ToArray(); data.Tracks.Add(track);
            }
            if (root.TryGetValue("caption", out var captions)) foreach (var item in List(captions))
            { var c = List(item); data.Captions.Add(new Caption { Time = Number(c[0]), Text = (string)c[1] }); }
            data.Captions.Sort((a, b) => a.Time.CompareTo(b.Time));
            if (root.TryGetValue("params", out var parameters)) foreach (var entry in Map(parameters))
            {
                var row = Map(entry.Value); var layers = List(row["layer"]);
                var p = new Parameter { Prop = (string)row["prop"], Layers = new string[layers.Count] };
                if (!IsProperty(p.Prop)) throw new FormatException("Invalid parameter property");
                for (int i = 0; i < layers.Count; i++) { p.Layers[i] = (string)layers[i]; if (!ids.Contains(p.Layers[i])) throw new FormatException("Invalid parameter layer"); }
                foreach (var value in Map(row["values"]))
                {
                    var list = List(value.Value); if (list.Count != layers.Count) throw new FormatException("Parameter values must match layers");
                    var values = new float[list.Count]; for (int i = 0; i < values.Length; i++) values[i] = Number(list[i]);
                    p.Values.Add(value.Key, values);
                }
                data.Params.Add(entry.Key, p);
            }
            return data;
        }
        static Dictionary<string, object> Map(object value) => (Dictionary<string, object>)value;
        static List<object> List(object value) => (List<object>)value;
        static float Number(object value)
        {
            float n = Convert.ToSingle(value, CultureInfo.InvariantCulture);
            if (float.IsNaN(n) || float.IsInfinity(n)) throw new FormatException("Non-finite scene number");
            return n;
        }
    }

    // scene.json uses heterogeneous tuples, which JsonUtility does not support.
    internal sealed class SceneJson
    {
        readonly string _text; int _at;
        SceneJson(string text) { _text = text; }
        public static object Read(string text)
        {
            var parser = new SceneJson(text); var value = parser.Value(); parser.Space();
            if (parser._at != text.Length) throw new FormatException("Trailing JSON data");
            return value;
        }
        void Space() { while (_at < _text.Length && char.IsWhiteSpace(_text[_at])) _at++; }
        char Take() { if (_at >= _text.Length) throw new FormatException("Unexpected end of JSON"); return _text[_at++]; }
        void Expect(char c) { Space(); if (Take() != c) throw new FormatException("Expected " + c); }
        object Value()
        {
            Space(); if (_at >= _text.Length) throw new FormatException("Missing JSON value");
            char c = _text[_at];
            if (c == '"') return String();
            if (c == '{')
            {
                _at++; var map = new Dictionary<string, object>(); Space();
                if (_at < _text.Length && _text[_at] == '}') { _at++; return map; }
                while (true) { Space(); string key = String(); Expect(':'); map.Add(key, Value()); Space(); c = Take(); if (c == '}') return map; if (c != ',') throw new FormatException("Expected comma"); }
            }
            if (c == '[')
            {
                _at++; var list = new List<object>(); Space();
                if (_at < _text.Length && _text[_at] == ']') { _at++; return list; }
                while (true) { list.Add(Value()); Space(); c = Take(); if (c == ']') return list; if (c != ',') throw new FormatException("Expected comma"); }
            }
            foreach (var literal in new[] { "true", "false", "null" })
                if (_text.IndexOf(literal, _at, StringComparison.Ordinal) == _at)
                { _at += literal.Length; if (literal == "null") return null; return literal == "true"; }
            int start = _at;
            while (_at < _text.Length && "-+0123456789.eE".IndexOf(_text[_at]) >= 0) _at++;
            if (start == _at) throw new FormatException("Invalid JSON value");
            return double.Parse(_text.Substring(start, _at - start), CultureInfo.InvariantCulture);
        }
        string String()
        {
            if (Take() != '"') throw new FormatException("Expected string");
            var s = new StringBuilder();
            while (true)
            {
                char c = Take(); if (c == '"') return s.ToString();
                if (c != '\\') { s.Append(c); continue; }
                c = Take();
                switch (c)
                {
                    case 'u': if (_at + 4 > _text.Length) throw new FormatException("Invalid unicode escape"); s.Append((char)int.Parse(_text.Substring(_at, 4), NumberStyles.HexNumber)); _at += 4; break;
                    case 'n': s.Append('\n'); break; case 'r': s.Append('\r'); break; case 't': s.Append('\t'); break;
                    case 'b': s.Append('\b'); break; case 'f': s.Append('\f'); break;
                    case '"': case '\\': case '/': s.Append(c); break;
                    default: throw new FormatException("Invalid JSON escape");
                }
            }
        }
    }
}
