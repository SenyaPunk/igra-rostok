using UnityEngine;
using UnityEngine.UIElements;

namespace Rostok.Gameplay.Levels
{
    /// <summary>Пятиконечные звёзды без зависимости от отсутствующих в Lora и Nunito глифов.</summary>
    public sealed class LevelStars : MonoBehaviour
    {
        Material _gold, _empty;

        public static VisualElement Badge(int count)
        {
            count = Mathf.Clamp(count, 0, 3);
            var view = new VisualElement { pickingMode = PickingMode.Ignore, tooltip = count + " из 3 звёзд" };
            view.style.width = 126;
            view.style.height = 38;
            view.style.marginBottom = 12;
            view.generateVisualContent += context =>
            {
                var painter = context.painter2D;
                painter.lineWidth = 1.8f;
                for (int star = 0; star < 3; star++)
                {
                    painter.BeginPath();
                    for (int point = 0; point < 10; point++)
                    {
                        float angle = (90f + point * 36f) * Mathf.Deg2Rad;
                        float radius = point % 2 == 0 ? 16f : 7f;
                        var position = new Vector2(20 + star * 40 + Mathf.Cos(angle) * radius, 19 - Mathf.Sin(angle) * radius);
                        if (point == 0) painter.MoveTo(position); else painter.LineTo(position);
                    }
                    painter.ClosePath();
                    painter.fillColor = star < count ? new Color(.67f, .45f, .15f) : Color.clear;
                    painter.strokeColor = new Color(.52f, .39f, .22f);
                    painter.Fill();
                    painter.Stroke();
                }
            };
            return view;
        }

        public static void AttachToSigns(SignMenu menu)
        {
            foreach (var sign in menu.GetComponentsInChildren<MenuSign>(true))
            {
                if (!int.TryParse(sign.name.Replace("Sign_", ""), out int index) || index >= Rostok.Core.Levels.LevelCatalog.Ids.Count) continue;
                if (!sign.Note) continue;
                int count = LevelProgress.Stars(Rostok.Core.Levels.LevelCatalog.Ids[index]);
                var stars = new GameObject("Звёзды комнаты").AddComponent<LevelStars>();
                stars.transform.SetParent(sign.Note.transform.parent, false);
                stars.transform.localPosition = sign.Note.transform.localPosition + new Vector3(0, 0, -.018f);
                sign.Note.gameObject.SetActive(false);
                stars.Build(count);
            }
        }

        void Build(int count)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (!shader) shader = Shader.Find("Universal Render Pipeline/Lit");
            _gold = new Material(shader) { color = new Color(.78f, .53f, .18f) };
            _empty = new Material(shader) { color = new Color(.46f, .5f, .43f) };
            // Outer and inset rings make hollow stars available without font fallback or textures.
            var vertices = new Vector3[21];
            vertices[20] = Vector3.zero;
            for (int i = 0; i < 10; i++)
            {
                float angle = (90f - i * 36f) * Mathf.Deg2Rad;
                float radius = i % 2 == 0 ? .09f : .04f;
                vertices[i] = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                vertices[i + 10] = vertices[i] * .7f;
            }
            for (int star = 0; star < 3; star++)
            {
                var mesh = new Mesh { name = "Звезда" };
                mesh.vertices = vertices;
                var triangles = new int[star < count ? 30 : 60];
                for (int i = 0; i < 10; i++)
                {
                    int next = (i + 1) % 10;
                    if (star < count)
                    {
                        triangles[i * 3] = 20; triangles[i * 3 + 1] = i; triangles[i * 3 + 2] = next;
                    }
                    else
                    {
                        int offset = i * 6;
                        triangles[offset] = i; triangles[offset + 1] = next; triangles[offset + 2] = i + 10;
                        triangles[offset + 3] = next; triangles[offset + 4] = next + 10; triangles[offset + 5] = i + 10;
                    }
                }
                mesh.triangles = triangles;
                mesh.RecalculateNormals(); mesh.RecalculateBounds();
                var go = new GameObject("Звезда " + (star + 1));
                go.transform.SetParent(transform, false); go.transform.localPosition = new Vector3((star - 1) * .26f, 0, 0);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = star < count ? _gold : _empty;
            }
        }

        void OnDestroy()
        {
            foreach (var filter in GetComponentsInChildren<MeshFilter>()) if (filter.sharedMesh) Destroy(filter.sharedMesh);
            if (_gold) Destroy(_gold);
            if (_empty) Destroy(_empty);
        }
    }
}
