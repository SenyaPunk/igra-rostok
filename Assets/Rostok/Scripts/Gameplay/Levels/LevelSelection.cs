using System.Collections.Generic;
using Rostok.Core.Levels;
using Rostok.Runtime;
using Rostok.UI.Hints;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Rostok.Gameplay.Levels
{
    /// <summary>Параметры следующей загрузки единой сцены Level.</summary>
    public static class LevelSession
    {
        public const string SceneName = "Level";
        public static string SelectedId = "seed-hall";
        public static float Adaptation = 0.5f;
        public static bool ShowSelection = true;
        public static bool Action3Available => RostokApp.Instance.Settings.HasAction3;
        public static LevelSpec CreateSpec(string id)
        {
            var settings = RostokApp.Instance.Settings;
            var spec = LevelCatalog.Create(id, settings.Difficulty, Adaptation, settings.HasAction3, settings.HoverHooks,
                settings.IsPattern ? Rostok.Core.CoContractionMode.Stand : settings.CoContraction);
            spec.FinaleFirstChannel = Rostok.Core.ControlTerms.GaugeMirrored ? Rostok.Core.ControlState.Up : Rostok.Core.ControlState.Down;
            return spec;
        }
        public static float Channel1Seconds, Channel2Seconds;
        public static bool SessionFinished, WallReminderShown;
        public static void ResetSessionChannels()
        { Channel1Seconds = Channel2Seconds = 0f; SessionFinished = WallReminderShown = false; LevelIntroCard.BeginSession(); }
        public static void BeginIfFinished()
        {
            if (SessionFinished) ResetSessionChannels();
        }
        public static void AddResult(LevelResult result)
        { Channel1Seconds += result.Channel1Seconds; Channel2Seconds += result.Channel2Seconds; }

        public static void OpenSelection()
        {
            ShowSelection = true;
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneName);
        }

        public static void Open(string id)
        {
            if (LevelProgress.IndexOf(id) < 0) return;
            SelectedId = id;
            ShowSelection = false;
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneName);
        }
    }

    /// <summary>Три комнаты используют те же объёмные таблички, что меню обучения.</summary>
    public static class LevelSelection
    {
        /// <summary>Локальная настройка старого подвеса до слияния новых табличек.</summary>
        public static void DecorateSigns(SignMenu menu)
        {
            foreach (var sign in menu.GetComponentsInChildren<MenuSign>(true))
            {
                sign.SetNudgeScale(0.3f);
                sign.ResetSwing();
                if (!int.TryParse(sign.name.Replace("Sign_", ""), out int index) || index >= LevelCatalog.Ids.Count) continue;
                if (LevelProgress.IsUnlocked(index)) continue;
                // Недоступность обозначает замок. Название остаётся контрастным и читаемым.
                sign.LabelDisabled = sign.LabelColor;
                sign.SetEnabled(false);
                var stars = sign.GetComponentInChildren<LevelStars>(true);
                if (stars) stars.gameObject.SetActive(false);
                if (!sign.Note) continue;
                var badge = new GameObject("Комната закрыта").AddComponent<LevelSignLock>();
                badge.transform.SetParent(sign.Note.transform.parent, false);
                badge.transform.localPosition = sign.Note.transform.localPosition + new Vector3(0, 0.015f, -0.025f);
                badge.Build();
            }
        }

        public static List<MenuEntry> Entries()
        {
            var entries = new List<MenuEntry>();
            for (int i = 0; i < LevelCatalog.Ids.Count; i++)
            {
                string id = LevelCatalog.Ids[i];
                var spec = LevelSession.CreateSpec(id);
                entries.Add(new MenuEntry
                {
                    Label = spec.Title,
                    Note = LevelProgress.StarText(id),
                    Enabled = LevelProgress.IsUnlocked(i),
                    DisabledReason = i == 0 ? "Сначала пройди обучение" : "Сначала заверши предыдущую комнату",
                    OnConfirm = () => LevelSession.Open(id)
                });
            }
            entries.Add(new MenuEntry
            {
                Label = "В меню",
                Note = "Прогресс сохранён",
                OnConfirm = () => SceneManager.LoadScene("MainMenu")
            });
            return entries;
        }
    }

    /// <summary>Латунный замок одной геометрией, без зависимости от глифов шрифта.</summary>
    public sealed class LevelSignLock : MonoBehaviour
    {
        Mesh _mesh;
        Material _brass, _ink;

        public void Build()
        {
            var vertices = new List<Vector3>();
            var gold = new List<int>();
            var dark = new List<int>();
            void Quad(float x0, float y0, float x1, float y1, List<int> triangles, float z = 0f)
            {
                int start = vertices.Count;
                vertices.Add(new Vector3(x0, y0, z)); vertices.Add(new Vector3(x0, y1, z));
                vertices.Add(new Vector3(x1, y1, z)); vertices.Add(new Vector3(x1, y0, z));
                triangles.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
            }
            Quad(-.10f, -.095f, .10f, .025f, gold);
            Quad(-.076f, .018f, -.047f, .057f, gold);
            Quad(.047f, .018f, .076f, .057f, gold);
            for (int i = 0; i < 14; i++)
            {
                float a = i * Mathf.PI / 14f, b = (i + 1) * Mathf.PI / 14f;
                int start = vertices.Count;
                foreach (var pair in new[] { (a, .076f), (b, .076f), (b, .047f), (a, .047f) })
                    vertices.Add(new Vector3(Mathf.Cos(pair.Item1) * pair.Item2, .057f + Mathf.Sin(pair.Item1) * pair.Item2, 0f));
                gold.AddRange(new[] { start, start + 2, start + 1, start, start + 3, start + 2 });
            }
            Quad(-.009f, -.064f, .009f, -.025f, dark, -.001f);
            for (int i = 0; i < 14; i++)
            {
                int start = vertices.Count;
                float a = i * Mathf.PI * 2f / 14f, b = (i + 1) * Mathf.PI * 2f / 14f;
                vertices.Add(new Vector3(0, -.024f, -.001f));
                vertices.Add(new Vector3(Mathf.Cos(b) * .020f, -.024f + Mathf.Sin(b) * .020f, -.001f));
                vertices.Add(new Vector3(Mathf.Cos(a) * .020f, -.024f + Mathf.Sin(a) * .020f, -.001f));
                dark.AddRange(new[] { start, start + 1, start + 2 });
            }
            _mesh = new Mesh { name = "Латунный замок", subMeshCount = 2 };
            _mesh.SetVertices(vertices); _mesh.SetTriangles(gold, 0); _mesh.SetTriangles(dark, 1);
            _mesh.RecalculateNormals(); _mesh.RecalculateBounds();
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            _brass = new Material(shader) { color = new Color(.69f, .43f, .14f) };
            _ink = new Material(shader) { color = new Color(.08f, .20f, .16f) };
            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var renderer = gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = new[] { _brass, _ink };
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void OnDestroy()
        {
            if (_mesh) Destroy(_mesh);
            if (_brass) Destroy(_brass);
            if (_ink) Destroy(_ink);
        }
    }
}
