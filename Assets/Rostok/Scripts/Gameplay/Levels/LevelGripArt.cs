using System.Collections.Generic;
using Rostok.Core.Levels;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rostok.Gameplay.Levels
{
    public sealed partial class LevelWorldView
    {
        sealed class GripArt
        {
            public Transform Capsule;
            public LineRenderer Ring, Progress;
            public GameObject Cracks;
        }
        readonly List<GripArt> _gripArt = new List<GripArt>();
        readonly List<GameObject> _deliverySeeds = new List<GameObject>();
        bool _gripDelivered;
        float _deliveryAge;
        Vector3 _deliveryStart;
        public Transform GripTarget(int index) => index >= 0 && index < _gripArt.Count ? _gripArt[index].Capsule : null;

        void BuildGripArt()
        {
            ClearGripArt();
            var glow = Mat("Круг капсулы", new Color(.33f, .92f, .72f));
            glow.EnableKeyword("_EMISSION"); glow.SetColor("_EmissionColor", new Color(.14f, .7f, .4f));
            var capsuleMat = Mat("Оболочка семени", new Color(.93f, .79f, .45f), .35f, .55f);
            for (int i = 0; i < _spec.GripSpots.Count; i++)
            {
                var spot = _spec.GripSpots[i];
                var root = new GameObject("Капсула семени " + (i + 1)).transform;
                root.SetParent(_mechanics, false); root.localPosition = new Vector3(spot.X, spot.Y, -.5f);
                float height = Mathf.Max(.2f, spot.Y - .2f);
                Box("Подставка от пола", new Vector3(0, -spot.Y + height * .5f, .2f), new Vector3(.45f, height, .45f), _cream, root);
                Box("Чаша капсулы", new Vector3(0, -.25f, 0), new Vector3(1.05f, .15f, .8f), _brass, root);
                var capsule = Sphere("Капсула", Vector3.zero, new Vector3(.44f, .6f, .36f), capsuleMat, root).transform;
                Sphere("Семя внутри", new Vector3(0, .02f, -.2f), new Vector3(.14f, .22f, .12f), _sage, capsule);
                var cracks = new GameObject("Треснувшая оболочка"); cracks.transform.SetParent(root, false);
                for (int shard = 0; shard < 3; shard++)
                    Sphere("Осколок", new Vector3((shard - 1) * .2f, -.18f, -.1f), new Vector3(.16f, .08f, .12f), capsuleMat, cracks.transform);
                cracks.SetActive(false);
                var ring = GripRing("Светящийся круг", root, glow, .72f, .025f);
                SetGripArc(ring, 1f, .72f);
                var progress = GripRing("Кольцо входа и хвата", root, glow, .81f, .045f);
                _gripArt.Add(new GripArt { Capsule = capsule, Ring = ring, Progress = progress, Cracks = cracks });
            }
        }

        LineRenderer GripRing(string title, Transform parent, Material material, float radius, float width)
        {
            var go = new GameObject(title); go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0, 0, -.25f);
            var line = go.AddComponent<LineRenderer>(); line.useWorldSpace = false;
            line.sharedMaterial = material; line.widthMultiplier = width;
            line.shadowCastingMode = ShadowCastingMode.Off; line.receiveShadows = false;
            line.numCapVertices = 4; line.numCornerVertices = 3;
            SetGripArc(line, 0f, radius); return line;
        }
        static void SetGripArc(LineRenderer line, float progress, float radius)
        {
            if (progress <= .0001f) { line.positionCount = 0; return; }
            const int count = 48; line.positionCount = count + 1;
            for (int i = 0; i <= count; i++)
            {
                float a = Mathf.PI * .5f - Mathf.PI * 2f * progress * i / count;
                line.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0));
            }
        }
        void SyncGripArt(LevelSimulation sim, float dt)
        {
            for (int i = 0; i < _gripArt.Count; i++)
            {
                var art = _gripArt[i]; bool available = sim.IsCapsuleAvailable(i);
                art.Capsule.gameObject.SetActive(available);
                art.Cracks.SetActive(!available && !sim.GripTaken[i] && !sim.GripMissed[i]);
                bool gripping = sim.CurrentMode == RostokMode.Grip && sim.ActiveGripIndex == i;
                art.Ring.gameObject.SetActive(!sim.GripTaken[i] && !sim.GripMissed[i]);
                art.Progress.gameObject.SetActive(available);
                if (gripping)
                {
                    art.Capsule.localScale = new Vector3(.44f * (1f - sim.GripForce * .18f), .6f, .36f);
                    SetGripArc(art.Progress, sim.GripProgress, .81f);
                }
                else
                {
                    art.Capsule.localScale = new Vector3(.44f, .6f, .36f);
                    SetGripArc(art.Progress, sim.NearGripIndex == i ? sim.GripEntryProgress : 0f, .81f);
                }
            }
            // Seeds are stored inside Rostok. The claw stays empty until the whole batch is delivered.
            if (sim.Finished && !_gripDelivered && sim.Result.SeedsCollected > 0 && Robot)
            {
                _deliveryStart = Robot.transform.position; _deliveryAge = 0f; _gripDelivered = true;
                for (int i = 0; i < sim.Result.SeedsCollected; i++)
                    _deliverySeeds.Add(Sphere("Доставь семя в приёмник", _deliveryStart - _mechanics.position,
                        new Vector3(.16f, .22f, .14f), _brass, _mechanics));
            }
            if (_gripDelivered)
            {
                _deliveryAge += dt;
                for (int i = 0; i < _deliverySeeds.Count; i++)
                {
                    var seed = _deliverySeeds[i]; if (!seed) continue;
                    float t = Mathf.Clamp01((_deliveryAge - i * .08f) / .8f);
                    seed.transform.position = Vector3.Lerp(_deliveryStart, Point(_spec.FinishX + .8f, _spec.FinishY - .9f), t);
                    seed.transform.localScale = Vector3.one * Mathf.Lerp(.18f, .02f, t);
                    if (t >= 1f) seed.SetActive(false);
                }
            }
        }
        void ClearGripArt()
        {
            foreach (var seed in _deliverySeeds) if (seed) Destroy(seed);
            _deliverySeeds.Clear(); _gripDelivered = false; _deliveryAge = 0f; _gripArt.Clear();
        }
    }
}
