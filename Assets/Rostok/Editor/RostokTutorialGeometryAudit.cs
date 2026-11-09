using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Rostok.Editor
{
    /// <summary>Checks physical supports and wall coverage along the complete tutorial camera path.</summary>
    public static class RostokTutorialGeometryAudit
    {
        const float Tolerance = .0201f;
        const string TutorialPath = "Assets/Rostok/Scenes/Tutorial.unity";

        [Serializable]
        sealed class Part
        {
            public string name, support;
            public Vector3 position, min, max;
            public float supportGap;
            public Bounds Bounds => new Bounds((min + max) * .5f, max - min);
        }

        [Serializable]
        sealed class CameraSample
        {
            public float cameraX, visibleWallMinX, visibleWallMaxX;
        }

        [Serializable]
        sealed class Report
        {
            public float toleranceMetres = .02f, floorY;
            public string coverage = "2400x1080 (wider than 2532x1170), 20% horizontal overscan";
            public List<Part> modules = new List<Part>();
            public List<CameraSample> route = new List<CameraSample>();
            public List<string> violations = new List<string>();
        }

        [MenuItem("Rostok/Audit tutorial wall supports")]
        public static void Run()
        {
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty)
                throw new InvalidOperationException("Save the current scene before the tutorial geometry audit.");
            var setup = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                EditorSceneManager.OpenScene(TutorialPath, OpenSceneMode.Single);
                Validate(GameObject.Find("Conservatory corridor").transform, Camera.main);
            }
            finally
            {
                if (setup.Length > 0 && setup.All(s => !string.IsNullOrEmpty(s.path)))
                    EditorSceneManager.RestoreSceneManagerSetup(setup);
                else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }

        public static void Validate(Transform setRoot, Camera camera, bool menu = false)
        {
            var report = new Report();
            foreach (Transform child in setRoot)
            {
                if (!new[] { "01-floor-tile", "12-column-tall", "13-beam-horizontal", "14-greenhouse-arch", "15-window-wall", "16-wall-base" }.Contains(child.name)) continue;
                var renderers = child.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0)
                {
                    report.violations.Add(child.name + " has no renderable geometry.");
                    continue;
                }
                var bounds = renderers[0].bounds;
                foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
                report.modules.Add(new Part { name = child.name, position = child.position, min = bounds.min, max = bounds.max });
            }
            var floor = Named(report, "01-floor-tile");
            var bases = Named(report, "16-wall-base");
            var windows = Named(report, "15-window-wall");
            var columns = Named(report, "12-column-tall");
            var arches = Named(report, "14-greenhouse-arch");
            var beams = Named(report, "13-beam-horizontal");
            report.floorY = floor.Count > 0 ? floor.Max(p => p.max.y) : 0f;
            if (floor.Count == 0 || bases.Count == 0 || windows.Count == 0 || beams.Count == 0)
                report.violations.Add("Missing floor, plinth, windows or overhead beam.");

            foreach (var part in bases.Concat(columns).Concat(arches))
                CheckSupport(part, floor, report);
            foreach (var window in windows)
                CheckSupport(window, bases, report);
            // Beams may overlap the column caps; their lower face must have a column
            // or an arch below it at the same depth. The short outer cantilever is allowed.
            var connected = new HashSet<Part>();
            foreach (var beam in beams)
            {
                var support = columns.Concat(arches).FirstOrDefault(p => OverlapsXZ(p.Bounds, beam.Bounds)
                    && p.max.y >= beam.min.y - Tolerance && p.min.y <= report.floorY + Tolerance);
                if (support != null) { connected.Add(beam); beam.support = Describe(support); }
            }
            // Transverse pendant beams join the continuous lintel. Their connection must
            // reach a grounded column/arch; two floating beams cannot certify each other.
            for (int pass = 0; pass < beams.Count; pass++)
                foreach (var beam in beams)
                {
                    if (connected.Contains(beam)) continue;
                    var support = connected.FirstOrDefault(p => OverlapsXZ(p.Bounds, beam.Bounds)
                        && p.min.y <= beam.max.y + Tolerance && p.max.y >= beam.min.y - Tolerance);
                    if (support != null) { connected.Add(beam); beam.support = Describe(support); }
                }
            foreach (var beam in beams)
                if (!connected.Contains(beam)) report.violations.Add(Describe(beam) + " has no connected column, arch or lintel support.");
            float beamTop = beams.Count > 0 ? beams.Max(p => p.max.y) : 0f;
            foreach (var part in bases.Concat(windows).Concat(columns).Concat(arches))
                if (part.max.y > beamTop + Tolerance)
                    report.violations.Add(Describe(part) + " protrudes above the overhead beam by " + (part.max.y - beamTop).ToString("F4") + "m.");

            // FollowCamera traverses centres 2.8..29.7m, including the delivery celebration.
            // Check every quarter metre and both edges of its conservative camera envelope.
            float halfWidth = (3.9f - camera.transform.position.z) * Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad) * (2400f / 1080f) * 1.2f;
            var backWindows = windows.Where(p => Mathf.Abs(p.position.z - 3.9f) < .1f).ToList();
            var backBases = bases.Where(p => Mathf.Abs(p.position.z - 3.8f) < .1f).ToList();
            for (int i = 0; i <= 108; i++)
            {
                float x = menu ? camera.transform.position.x : Mathf.Lerp(2.8f, 29.7f, i / 108f);
                float left = x - halfWidth, right = x + halfWidth;
                report.route.Add(new CameraSample { cameraX = x, visibleWallMinX = left, visibleWallMaxX = right });
                CheckCoverage(backBases, left, right, "plinth", x, report);
                CheckCoverage(backWindows, left, right, "window wall", x, report);
                CheckCoverage(beams, left, right, "overhead beam", x, report);
            }
            var path = Environment.GetEnvironmentVariable("ROSTOK_GEOMETRY_AUDIT_REPORT");
            if (string.IsNullOrEmpty(path)) path = menu ? "Builds/Reports/menu-geometry.json" : "Builds/Reports/tutorial-geometry.json";
            path = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonUtility.ToJson(report, true));
            foreach (var violation in report.violations) Debug.LogError("[RostokGeometry] " + violation);
            Debug.Log("[RostokGeometry] modules=" + report.modules.Count + "; routeSamples=" + report.route.Count
                + "; floorY=" + report.floorY.ToString("F4") + "; violations=" + report.violations.Count + "; report=" + path);
            if (report.violations.Count > 0)
                throw new InvalidOperationException("Tutorial wall geometry has " + report.violations.Count + " violations. See " + path);
        }

        static List<Part> Named(Report report, string name) => report.modules.Where(p => p.name == name).ToList();
        static string Describe(Part part) => part.name + " @ " + part.position.ToString("F2");
        static bool OverlapsXZ(Bounds a, Bounds b) => a.min.x <= b.max.x + Tolerance && a.max.x >= b.min.x - Tolerance
            && a.min.z <= b.max.z + Tolerance && a.max.z >= b.min.z - Tolerance;

        static void CheckSupport(Part part, List<Part> candidates, Report report)
        {
            var support = candidates.Where(p => OverlapsXZ(p.Bounds, part.Bounds))
                .OrderBy(p => Mathf.Abs(part.min.y - p.max.y)).FirstOrDefault();
            if (support == null)
            {
                report.violations.Add(Describe(part) + " has no supporting module below it.");
                return;
            }
            part.support = Describe(support);
            part.supportGap = part.min.y - support.max.y;
            if (Mathf.Abs(part.supportGap) > Tolerance)
                report.violations.Add(Describe(part) + " support gap=" + part.supportGap.ToString("F4") + "m (limit 0.020m).");
        }

        static void CheckCoverage(List<Part> parts, float left, float right, string label, float cameraX, Report report)
        {
            float covered = left;
            foreach (var part in parts.OrderBy(p => p.min.x))
            {
                if (part.max.x < covered - Tolerance) continue;
                if (part.min.x > covered + Tolerance) break;
                covered = Mathf.Max(covered, part.max.x);
                if (covered >= right - Tolerance) return;
            }
            report.violations.Add(label + " is discontinuous near x=" + covered.ToString("F3") + "m for camera x=" + cameraX.ToString("F3") + "m.");
        }
    }
}
