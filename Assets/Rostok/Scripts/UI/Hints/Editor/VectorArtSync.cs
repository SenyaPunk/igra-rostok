using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Unity.VectorGraphics;
using Unity.VectorGraphics.Editor;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.UIElements;

namespace Rostok.UI.Hints.Editor
{
    [InitializeOnLoad]
    public sealed class VectorArtSync : IPreprocessBuildWithReport
    {
        const string Art = "Assets/Rostok/Art/Vector";
        static readonly string Source = Environment.GetEnvironmentVariable("ROSTOK_VECTOR_SOURCE") ?? Path.GetFullPath(Path.Combine(Application.dataPath, "../../rostok-orch/vector"));
        static DateTime _readyTime;
        static double _nextPoll;
        static bool _busy;
        public int callbackOrder => -100;
        static VectorArtSync() { EditorApplication.update += Poll; }
        static void Poll()
        {
            if (_busy || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.timeSinceStartup < _nextPoll) return;
            _nextPoll = EditorApplication.timeSinceStartup + 3;
            string ready = Path.Combine(Source, "READY.md");
            if (File.Exists(ready) && File.GetLastWriteTimeUtc(ready) != _readyTime) Sync();
        }
        public void OnPreprocessBuild(BuildReport report)
        {
            try { Sync(); }
            catch (Exception e) { throw new BuildFailedException("Vector scene sync failed: " + e.Message); }
        }
        [MenuItem("Росток/Подсказки/Синхронизировать графику")]
        public static void Sync()
        {
            if (_busy || !File.Exists(Path.Combine(Source, "READY.md"))) return;
            _busy = true;
            try
            {
                var ready = File.ReadAllText(Path.Combine(Source, "READY.md"));
                var scenes = new HashSet<string>();
                foreach (Match match in Regex.Matches(ready, @"`([a-z0-9_]+)`"))
                    if (Directory.Exists(Path.Combine(Source, "scenes", match.Groups[1].Value))) scenes.Add(match.Groups[1].Value);
                Copy(Path.Combine(Source, "READY.md"), Art + "/READY.md");
                CopyTree(Path.Combine(Source, "icons"), Art + "/icons");
                RemoveStale(Path.Combine(Source, "icons"), Art + "/icons");
                foreach (var scene in scenes)
                { CopyTree(Path.Combine(Source, "scenes", scene), Art + "/scenes/" + scene); RemoveStale(Path.Combine(Source, "scenes", scene), Art + "/scenes/" + scene); }
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                foreach (string path in Directory.GetFiles(Art, "*.svg", SearchOption.AllDirectories))
                {
                    var importer = AssetImporter.GetAtPath(path) as SVGImporter;
                    if (importer == null) throw new InvalidOperationException("No built-in SVGImporter: " + path);
                    if (importer.SvgType != SVGType.VectorImage || importer.ViewportOptions != ViewportOptions.PreserveViewport)
                    { importer.SvgType = SVGType.VectorImage; importer.ViewportOptions = ViewportOptions.PreserveViewport; importer.SaveAndReimport(); }
                }
                Directory.CreateDirectory("Assets/Rostok/Resources/Hints/Scenes");
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                foreach (var scene in scenes)
                {
                    string directory = Art + "/scenes/" + scene;
                    string json = File.ReadAllText(directory + "/scene.json");
                    var data = VectorSceneData.Parse(json);
                    Save("Assets/Rostok/Resources/Hints/Scenes/" + scene + ".asset", json,
                        data.Layers.Select(l => Drawing(directory + "/" + l.Svg, l.Svg)).ToArray());
                }
                Save("Assets/Rostok/Resources/Hints/Icons.asset", "", Directory.GetFiles(Art + "/icons", "*.svg").OrderBy(p => p).Select(p => Drawing(p, Path.GetFileNameWithoutExtension(p))).ToArray());
                AssetDatabase.SaveAssets();
                _readyTime = File.GetLastWriteTimeUtc(Path.Combine(Source, "READY.md"));
                Debug.Log("N2 vector sync: " + string.Join(", ", scenes));
            }
            finally { _busy = false; }
        }
        static VectorSceneAsset.Drawing Drawing(string path, string id)
        {
            string text = File.ReadAllText(path);
            if (text.Contains("<linearGradient") || text.Contains("<radialGradient"))
                return RasterDrawing(path, id, text);
            // The 6000.3 SVGImporter crops VectorImage to content bounds even with
            // PreserveViewport. Build the same native vector data with an explicit canvas.
            string generated = path + ".vector.asset";
            string hash = Hash128.Compute(text).ToString() + "/viewport-v3";
            var vector = AssetDatabase.LoadAssetAtPath<VectorImage>(generated);
            var generatedImporter = AssetImporter.GetAtPath(generated);
            if (!vector || generatedImporter.userData != hash)
            {
                using (var reader = new StringReader(text))
                {
                    var info = SVGParser.ImportSVG(reader, ViewportOptions.PreserveViewport);
                    var built = VectorUtils.BuildVectorImage(info, info.SceneViewport);
                    built.name = Path.GetFileNameWithoutExtension(path);
                    var atlas = new SerializedObject(built).FindProperty("atlas").objectReferenceValue;
                    if (!vector) { vector = built; AssetDatabase.CreateAsset(vector, generated); }
                    else { EditorUtility.CopySerialized(built, vector); UnityEngine.Object.DestroyImmediate(built); EditorUtility.SetDirty(vector); }
                    if (atlas && !AssetDatabase.Contains(atlas))
                    {
                        atlas.name = "Gradient atlas"; atlas.hideFlags = HideFlags.None;
                        AssetDatabase.AddObjectToAsset(atlas, generated);
                    }
                    generatedImporter = AssetImporter.GetAtPath(generated);
                    generatedImporter.userData = hash; AssetDatabase.WriteImportSettingsIfDirty(generated);
                }
            }
            if (!vector) throw new InvalidOperationException("SVG did not build as VectorImage: " + path);
            string assetName = Path.GetFileNameWithoutExtension(generated);
            if (vector.name != assetName) { vector.name = assetName; EditorUtility.SetDirty(vector); }
            return new VectorSceneAsset.Drawing { path = id, vector = vector };
        }
        static VectorSceneAsset.Drawing RasterDrawing(string source, string id, string text)
        {
            string target = source + ".x3.png";
            if (!File.Exists(target) || File.GetLastWriteTimeUtc(target) < File.GetLastWriteTimeUtc(source))
            {
                var start = new System.Diagnostics.ProcessStartInfo("python3") { UseShellExecute = false };
                start.Arguments = "-c \"import sys,cairosvg;cairosvg.svg2png(url=sys.argv[1],write_to=sys.argv[2],scale=3)\" \"" + Path.GetFullPath(source) + "\" \"" + Path.GetFullPath(target) + "\"";
                using (var process = System.Diagnostics.Process.Start(start))
                { process.WaitForExit(); if (process.ExitCode != 0) throw new InvalidOperationException("CairoSVG rasterization failed: " + source); }
                AssetDatabase.ImportAsset(target, ImportAssetOptions.ForceSynchronousImport);
            }
            var importer = (TextureImporter)AssetImporter.GetAtPath(target);
            importer.textureType = TextureImporterType.Default; importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true; importer.wrapMode = TextureWrapMode.Clamp;
            importer.maxTextureSize = 8192; importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            AssetDatabase.DeleteAsset(source + ".vector.asset");
            return new VectorSceneAsset.Drawing { path = id, raster = AssetDatabase.LoadAssetAtPath<Texture2D>(target) };
        }
        static void Save(string path, string json, VectorSceneAsset.Drawing[] drawings)
        {
            var asset = AssetDatabase.LoadAssetAtPath<VectorSceneAsset>(path);
            if (!asset) { asset = ScriptableObject.CreateInstance<VectorSceneAsset>(); AssetDatabase.CreateAsset(asset, path); }
            asset.json = json; asset.drawings = drawings; EditorUtility.SetDirty(asset);
        }
        static void RemoveStale(string source, string target)
        {
            if (!Directory.Exists(target)) return;
            foreach (var path in Directory.GetFiles(target, "*", SearchOption.AllDirectories))
            {
                if (path.EndsWith(".meta") || path.EndsWith(".vector.asset") || path.EndsWith(".x3.png")) continue;
                if (File.Exists(Path.Combine(source, Path.GetRelativePath(target, path)))) continue;
                AssetDatabase.DeleteAsset(path + ".vector.asset"); AssetDatabase.DeleteAsset(path + ".x3.png"); AssetDatabase.DeleteAsset(path);
            }
        }
        static void CopyTree(string source, string target)
        {
            if (!Directory.Exists(source)) return;
            foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
                if (!file.EndsWith(".meta", StringComparison.Ordinal)) Copy(file, target + "/" + Path.GetRelativePath(source, file));
        }
        static void Copy(string source, string target)
        {
            byte[] content = File.ReadAllBytes(source);
            if (File.Exists(target) && content.SequenceEqual(File.ReadAllBytes(target))) return;
            Directory.CreateDirectory(Path.GetDirectoryName(target)); File.WriteAllBytes(target, content);
        }
    }
}
