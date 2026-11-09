using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Rostok.Gameplay.Levels
{
    public sealed partial class LevelWorldView
    {
        sealed class ArtSupportRegistration
        {
            public Transform Subject;
            public bool Suspended, Root, Wall;
            public Transform RequiredSupport;
            public string Label;
        }
        [Serializable]
        public sealed class ArtSupportResult
        {
            public string subject, rule, support;
            public bool passed;
            public Vector3 minimum, maximum;
            public float gap;
        }
        [Serializable]
        public sealed class ArtSupportAudit
        {
            public string room, method = "Rendered bounds contact: support below, suspension above, or rear plate on a vertical mesh face; connected to floor or ceiling";
            public int checkedObjects, passed, failed;
            public List<ArtSupportResult> objects = new List<ArtSupportResult>();
        }
        readonly List<ArtSupportRegistration> _artSupports = new List<ArtSupportRegistration>();
        Transform _sceneAuditSet;
        Transform FindAuditSet()=>_sceneAuditSet?_sceneAuditSet:transform;
        public ArtSupportAudit LastArtSupportAudit { get; private set; }

        // Register a complete physical assembly, including its visible plinth or suspension.
        // Particles, flight pickups and the robot are deliberately outside the structural audit.
        void RegisterArtSupport(Transform subject, bool suspended = false, string label = null)
        {
            if (!subject) return;
            foreach (var entry in _artSupports) if (entry.Subject == subject) return;
            _artSupports.Add(new ArtSupportRegistration { Subject = subject, Suspended = suspended, Label = label ?? subject.name });
        }
        void RegisterArtWallMount(Transform subject, Transform support = null)
        {
            RegisterArtSupport(subject);
            foreach (var entry in _artSupports) if (entry.Subject == subject)
            {
                entry.Wall = true; entry.RequiredSupport = support; break;
            }
        }
        void RegisterArtSupportRoot(Transform subject)
        {
            RegisterArtSupport(subject);
            foreach (var entry in _artSupports) if (entry.Subject == subject) { entry.Root = true; break; }
        }
        void ClearArtSupports() { _artSupports.Clear(); LastArtSupportAudit = null; }

        public ArtSupportAudit AuditArtSupports(string outputPath = null)
        {
            TrackUnregisteredScenerySurfaces();
            var report = new ArtSupportAudit { room = _spec != null ? _spec.Id : name };
            int count = _artSupports.Count;
            var bounds = new Bounds[count];
            var valid = new bool[count];
            var rooted = new bool[count];
            var candidates = new List<int>[count];
            const float tolerance = .18f;
            for (int i = 0; i < count; i++)
            {
                valid[i] = SupportBounds(_artSupports[i].Subject, out bounds[i]);
                rooted[i] = _artSupports[i].Root && valid[i];
                candidates[i] = new List<int>();
            }
            for (int i = 0; i < count; i++)
            {
                if (!valid[i] || rooted[i]) continue;
                for (int j = 0; j < count; j++)
                {
                    if (i == j || !valid[j]) continue;
                    if (!_artSupports[i].Wall && (_artSupports[j].Subject.IsChildOf(_artSupports[i].Subject)
                        || _artSupports[i].Subject.IsChildOf(_artSupports[j].Subject))) continue;
                    if (_artSupports[i].RequiredSupport && _artSupports[j].Subject != _artSupports[i].RequiredSupport) continue;
                    var a = bounds[i]; var b = bounds[j];
                    float gap = _artSupports[i].Suspended ? b.min.y - a.max.y : a.min.y - b.max.y;
                    bool overlap = Mathf.Min(a.max.x, b.max.x) >= Mathf.Max(a.min.x, b.min.x) - .04f
                        && Mathf.Min(a.max.z, b.max.z) >= Mathf.Max(a.min.z, b.min.z) - .04f;
                    if (_artSupports[i].Wall)
                    {
                        if (ArtFixtureGeometry.WallContact(_artSupports[i].Subject, _artSupports[j].Subject, out _)) candidates[i].Add(j);
                    }
                    else
                    {
                        // A clamp or a planted stem can overlap the support's volume.
                        // Test the endpoint against the entire beam/slab, rather than
                        // requiring it to sit outside one exact face of that support.
                        float endpoint = _artSupports[i].Suspended ? a.max.y : a.min.y;
                        bool withinSupport = endpoint >= b.min.y - tolerance && endpoint <= b.max.y + tolerance;
                        bool supportOnCorrectSide = _artSupports[i].Suspended ? b.center.y >= endpoint - tolerance : b.center.y <= endpoint + tolerance;
                        if (overlap && withinSupport && supportOnCorrectSide) candidates[i].Add(j);
                    }
                }
            }
            // A hovering pair cannot certify each other: each chain must reach an explicit
            // floor/ceiling root. This also catches decorations accidentally parented in midair.
            for (int pass = 0; pass < count; pass++)
            {
                bool changed = false;
                for (int i = 0; i < count; i++)
                {
                    if (rooted[i]) continue;
                    foreach (int j in candidates[i]) if (rooted[j]) { rooted[i] = true; changed = true; break; }
                }
                if (!changed) break;
            }
            for (int i = 0; i < count; i++)
            {
                var entry = _artSupports[i];
                string support = entry.Root ? "structural root" : "none";
                float gap = 0f;
                foreach (int j in candidates[i]) if (rooted[j])
                {
                    support = _artSupports[j].Label;
                    if (entry.Wall) ArtFixtureGeometry.WallContact(entry.Subject, _artSupports[j].Subject, out gap);
                    else gap = entry.Suspended ? bounds[j].min.y - bounds[i].max.y : bounds[i].min.y - bounds[j].max.y;
                    break;
                }
                var result = new ArtSupportResult { subject = entry.Label, rule = !valid[i] ? "finite rendered bounds" : entry.Root ? "floor/ceiling" : entry.Wall ? "rear plate contact with vertical mesh surface (21mm)" : entry.Suspended ? "suspension above" : "support below",
                    support = support, passed = rooted[i], minimum = bounds[i].min, maximum = bounds[i].max, gap = gap };
                report.objects.Add(result);
                if (result.passed) report.passed++; else report.failed++;
            }
            foreach(var span in ArtLongSpanAudit.Inspect(_spec!=null?transform:FindAuditSet()))
            {report.objects.Add(span);if(span.passed)report.passed++;else report.failed++;}
            report.checkedObjects = report.objects.Count;
            LastArtSupportAudit = report;
            if (!string.IsNullOrEmpty(outputPath))
            {
                string directory = Path.GetDirectoryName(outputPath);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                File.WriteAllText(outputPath, JsonUtility.ToJson(report, true));
            }
            Debug.Log("[N3Support] " + report.room + ": " + report.passed + "/" + report.checkedObjects + " supported, " + report.failed + " failed.");
            if (report.failed > 0)
                foreach (var result in report.objects) if (!result.passed) Debug.LogWarning("[N3Support] " + report.room + " / " + result.subject + ": missing " + result.rule);
            return report;
        }

        // The same contact graph is used by generated menu/tutorial scenes before batching.
        public static ArtSupportAudit AuditSceneSupports(Transform set, string outputPath)
        {
            var go = new GameObject("Temporary physical support audit");
            var audit = go.AddComponent<LevelWorldView>();
            try
            {
                audit._sceneAuditSet=set;
                foreach (Transform child in set)
                {
                    if (!SupportBounds(child, out _)) continue;
                    bool opaque = false;
                    foreach (var renderer in child.GetComponentsInChildren<MeshRenderer>(true))
                        foreach (var material in renderer.sharedMaterials) if (material && material.renderQueue < 3000) opaque = true;
                    if (!opaque) continue;
                    if (child.name == "01-floor-tile") audit.RegisterArtSupportRoot(child);
                    else if (child.name.StartsWith("Подвес:", StringComparison.Ordinal)) audit.RegisterArtSupport(child, true);
                    else if (child.name == "30-lamp-wall")
                    {
                        Transform nearest = null; float distance = float.PositiveInfinity;
                        foreach (Transform candidate in set)
                        {
                            if (!candidate.name.Contains("column") && !candidate.name.Contains("wall") && !candidate.name.Contains("arch")) continue;
                            float d = Vector3.Distance(child.position, candidate.position);
                            if (d < distance) { nearest = candidate; distance = d; }
                        }
                        audit.RegisterArtWallMount(child, nearest);
                    }
                    else audit.RegisterArtSupport(child);
                }
                return audit.AuditArtSupports(outputPath);
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        // Future opaque scenery additions cannot silently escape the audit merely
        // because their author omitted a registration call. Imported kit fixtures
        // are already tracked as complete objects; this catches loose floor/trim parts.
        void TrackUnregisteredScenerySurfaces()
        {
            if (!_scenery) return;
            var tracked = new HashSet<Transform>();
            foreach (var entry in _artSupports) if (entry.Subject) tracked.Add(entry.Subject);
            foreach (var renderer in _scenery.GetComponentsInChildren<MeshRenderer>(true))
            {
                // Static merge outputs duplicate the source geometry. The retained source
                // objects, rather than broad combined bounds, are the audited subjects.
                if (renderer.gameObject.name.StartsWith("Оранжерея: секция ", StringComparison.Ordinal)) continue;
                bool covered = false;
                for (var parent = renderer.transform; parent && parent != _scenery; parent = parent.parent)
                    if (tracked.Contains(parent)) { covered = true; break; }
                if (covered) continue;
                bool opaque = false;
                foreach (var material in renderer.sharedMaterials)
                    if (material && material.renderQueue < 3000 && (!material.HasProperty("_Surface") || material.GetFloat("_Surface") < .5f)) { opaque = true; break; }
                if (!opaque) continue;
                RegisterArtSupport(renderer.transform, false, renderer.gameObject.name);
                tracked.Add(renderer.transform);
            }
        }

        static bool FiniteArtBounds(Bounds bounds)
        {
            var min = bounds.min; var max = bounds.max;
            return !float.IsNaN(min.x) && !float.IsNaN(min.y) && !float.IsNaN(min.z)
                && !float.IsNaN(max.x) && !float.IsNaN(max.y) && !float.IsNaN(max.z)
                && !float.IsInfinity(min.x) && !float.IsInfinity(min.y) && !float.IsInfinity(min.z)
                && !float.IsInfinity(max.x) && !float.IsInfinity(max.y) && !float.IsInfinity(max.z);
        }

        static bool SupportBounds(Transform subject, out Bounds bounds)
        {
            bounds = default;
            bool has = false;
            if (!subject) return false;
            // Disabled source renderers remain after static merging; their geometry and
            // original transforms still describe each authored object accurately.
            foreach (var renderer in subject.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer is LineRenderer || renderer is ParticleSystemRenderer) continue;
                var rendered = renderer.bounds;
                if (!FiniteArtBounds(rendered)) { bounds = default; return false; }
                if (rendered.size.sqrMagnitude < .000001f) continue;
                if (!has) { bounds = renderer.bounds; has = true; } else bounds.Encapsulate(renderer.bounds);
            }
            return has;
        }
    }
}
