using System.Collections.Generic;
using Rostok.Gameplay;
using Rostok.Runtime;
using UnityEngine;

namespace Rostok.UI.Hints
{
    // Attached only by the mode screen. General menu signs keep their existing suspension.
    [DefaultExecutionOrder(900)]
    public sealed class ModeSignHighlight : MonoBehaviour
    {
        public SignMenu Menu;
        readonly Dictionary<MenuSign, Vector3> _scales = new Dictionary<MenuSign, Vector3>();
        readonly Dictionary<MenuSign, Vector3> _positions = new Dictionary<MenuSign, Vector3>();
        readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();
        readonly Dictionary<Renderer, Color> _colors = new Dictionary<Renderer, Color>();
        readonly List<Vector3> _points = new List<Vector3>();
        LineRenderer _arrow;
        Material _arrowMaterial;
        void LateUpdate()
        {
            if (!Menu) return;
            if (!_arrow) BuildArrow();
            _arrow.gameObject.SetActive(false);
            var camera = Camera.main;
            foreach (var sign in Menu.GetComponentsInChildren<MenuSign>())
            {
                if (!_scales.ContainsKey(sign)) { _scales.Add(sign, sign.transform.localScale); _positions.Add(sign, sign.transform.localPosition); }
                bool selected = Menu.IndexOf(sign) == Menu.Index;
                float blend = RostokApp.Instance.Settings.Accessibility.ReduceMotion ? 1 : 1 - Mathf.Exp(-Time.unscaledDeltaTime * 12);
                sign.transform.localScale = Vector3.Lerp(sign.transform.localScale, _scales[sign] * (selected ? 1.08f : .97f), blend);
                Vector3 forward = camera ? sign.transform.parent.InverseTransformVector(-camera.transform.forward * .12f) : Vector3.back * .12f;
                sign.transform.localPosition = Vector3.Lerp(sign.transform.localPosition, _positions[sign] + (selected ? forward : Vector3.zero), blend);
                foreach (var renderer in sign.GetComponentsInChildren<Renderer>())
                {
                    if (renderer == sign.Label?.GetComponent<Renderer>() || renderer == sign.Note?.GetComponent<Renderer>()) continue;
                    if (!_colors.TryGetValue(renderer, out var original)) { original = renderer.sharedMaterial && renderer.sharedMaterial.HasProperty("_BaseColor") ? renderer.sharedMaterial.GetColor("_BaseColor") : Color.white; _colors.Add(renderer, original); }
                    renderer.GetPropertyBlock(_block);
                    _block.SetColor("_BaseColor", renderer == sign.Rim && selected ? new Color(1, .96f, .76f) : original * (selected ? 1 : .50f));
                    if (renderer == sign.Rim) _block.SetColor("_EmissionColor", selected ? new Color(.65f, .85f, .58f) * .9f : Color.black);
                    renderer.SetPropertyBlock(_block);
                }
                if (sign.Label) sign.Label.color = selected ? sign.LabelColor : Color.Lerp(sign.LabelColor, new Color(.26f, .31f, .27f), .6f);
                if (selected && camera)
                {
                    _arrow.gameObject.SetActive(true);
                    Vector3 tip = sign.RobotAnchor ? sign.RobotAnchor.position : sign.transform.position;
                    Vector3 right = camera.transform.right * .33f, up = camera.transform.up * .18f;
                    tip -= camera.transform.forward * .07f;
                    _points.Clear(); _points.Add(tip - right * 1.8f); _points.Add(tip); _points.Add(tip - right + up); _points.Add(tip); _points.Add(tip - right - up);
                    _arrow.positionCount = _points.Count; _arrow.SetPositions(_points.ToArray());
                }
            }
        }
        void BuildArrow()
        {
            var go = new GameObject("Mode selection arrow"); go.transform.SetParent(transform, false);
            _arrow = go.AddComponent<LineRenderer>();
            _arrowMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            _arrowMaterial.SetColor("_BaseColor", new Color(1, .95f, .72f)); _arrow.sharedMaterial = _arrowMaterial;
            _arrow.startWidth = _arrow.endWidth = .045f; _arrow.numCapVertices = 4; _arrow.numCornerVertices = 4;
            _arrow.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; _arrow.receiveShadows = false;
        }
        void OnDisable() { if (_arrow) _arrow.gameObject.SetActive(false); }
        void OnDestroy() { if (_arrowMaterial) Destroy(_arrowMaterial); }
    }
}
