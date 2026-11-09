using UnityEngine;

namespace Rostok.Gameplay
{
    // The upright reaches the floor; the chain suspends a brass hook above the robot.
    public sealed class HookView : MonoBehaviour
    {
        Material _brass, _mint;
        LineRenderer _progress;
        void Awake()
        {
            _brass = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            _brass.color = new Color(.75f, .52f, .22f);
            _mint = new Material(_brass); _mint.color = new Color(.45f, .95f, .7f);
            float floor = .05f - transform.position.y;
            Line("support", new[] { new Vector3(.65f, floor, .5f), new Vector3(.65f, 2.0f, .5f), new Vector3(0, 2.0f, .5f) }, .075f, _brass);
            for (int i = 0; i < 5; i++)
            {
                var points = new Vector3[17];
                for (int j = 0; j < points.Length; j++)
                { float a = j * Mathf.PI * 2 / 16; points[j] = new Vector3(Mathf.Cos(a) * .07f, 1.9f - i * .18f + Mathf.Sin(a) * .11f, .25f); }
                Line("chain", points, .025f, _brass);
            }
            var hook = new Vector3[20]; hook[0] = new Vector3(0, 1.1f, .25f);
            for (int i = 1; i < hook.Length; i++)
            { float a = Mathf.PI + (i - 1) * Mathf.PI * 1.25f / 18; hook[i] = new Vector3(.14f + Mathf.Cos(a) * .14f, .8f + Mathf.Sin(a) * .14f, .25f); }
            Line("hook", hook, .055f, _brass);
            _progress = Line("fill", new[] { Vector3.zero, Vector3.zero }, .045f, _mint);
            _progress.enabled = false;
        }
        LineRenderer Line(string label, Vector3[] points, float width, Material material)
        {
            var go = new GameObject(label); go.transform.SetParent(transform, false);
            var line = go.AddComponent<LineRenderer>(); line.useWorldSpace = false;
            line.sharedMaterial = material; line.startWidth = line.endWidth = width;
            line.positionCount = points.Length; line.SetPositions(points); line.numCapVertices = 4;
            return line;
        }
        public void SetProgress(float progress, bool attached)
        {
            _progress.enabled = progress > 0;
            if (!_progress.enabled) return;
            int count = Mathf.Max(2, Mathf.CeilToInt(progress * 48) + 1); _progress.positionCount = count;
            for (int i = 0; i < count; i++)
            { float a = Mathf.PI * 2 * progress * i / (count - 1); _progress.SetPosition(i, new Vector3(Mathf.Cos(a) * .4f, .8f + Mathf.Sin(a) * .4f, -.1f)); }
        }
        void OnDestroy() { if (_brass) Destroy(_brass); if (_mint) Destroy(_mint); }
    }
}
