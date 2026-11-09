using System.Collections.Generic;
using Rostok.Core.Levels;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rostok.Gameplay.Levels
{
    // Art for the level mechanics is kept separate from route generation and simulation.
    public sealed partial class LevelWorldView
    {
        sealed class HookArt
        {
            public Transform Pivot, Ring;
            public float X, Y;
        }
        sealed class GustArt
        {
            public Transform Leaves;
            public GustZone Zone;
        }
        sealed class GateArt
        {
            public Transform Panel, Progress;
            public Renderer Lamp;
            public float Height;
        }
        sealed class BudArt
        {
            public Transform Petals;
            public Vector3 Size;
            public int Command;
        }
        readonly List<GateArt> _gateArt = new List<GateArt>();
        readonly List<Renderer> _sprinklerLamps = new List<Renderer>();
        readonly List<HookArt> _hookArt = new List<HookArt>();
        readonly List<GustArt> _gustArt = new List<GustArt>();
        readonly List<BudArt> _budArt = new List<BudArt>();
        readonly List<Vector3> _artVertices = new List<Vector3>();
        readonly List<int> _artIndices = new List<int>();
        readonly List<Color32> _artColors = new List<Color32>();
        readonly List<Vector2> _artUvs = new List<Vector2>();
        Mesh _sprayMesh, _sprayBodyMesh, _sprayCoreMesh, _sprayHighlightMesh, _gustMesh, _glintMesh;
        Mesh _wateringBodyMesh, _wateringCoreMesh, _wateringDropsMesh;
        Texture2D _sprayDropTexture, _sprayBodyTexture;
        Material _sprayMaterial, _sprayBodyMaterial, _sprayCoreMaterial, _sprayHighlightMaterial, _sprinklerWarning;
        Material _gatePanelMaterial, _gateClosed, _gateOpen;
        Material _windMaterial, _ringMaterial, _glintMaterial;
        float _artWaterLength, _artWaterMargin;

        Material ArtTransparent(string title, Color color)
        {
            return SceneTransparent(title, color);
        }

        Material ArtSignalMaterial(string title, Color color)
        {
            // Primitive lamp / gauge meshes do not carry particle vertex streams.
            var material = Mat(title, color, .15f, .6f);
            material.EnableKeyword("_EMISSION"); material.SetColor("_EmissionColor", color * .7f);
            return material;
        }

        Mesh ArtDynamicMesh(string title, Material material, Transform parent = null)
        {
            var go = new GameObject(title);
            go.transform.SetParent(parent ? parent : _mechanics, false);
            var mesh = new Mesh { name = title };
            mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            _ownedMeshes.Add(mesh);
            return mesh;
        }

        void ArtBeginMesh() { _artVertices.Clear(); _artIndices.Clear(); _artColors.Clear(); _artUvs.Clear(); }
        void ArtQuad(Vector3 p, Vector3 across, Vector3 along)
        {
            int k = _artVertices.Count;
            _artVertices.Add(p - across - along); _artVertices.Add(p + across - along);
            _artVertices.Add(p + across + along); _artVertices.Add(p - across + along);
            // The particle shader multiplies material colour by vertex colour. Supply opaque
            // white and a full UV quad explicitly for procedural stream / glint geometry.
            Color32 white = new Color32(255, 255, 255, 255);
            _artColors.Add(white); _artColors.Add(white); _artColors.Add(white); _artColors.Add(white);
            _artUvs.Add(Vector2.zero); _artUvs.Add(Vector2.right); _artUvs.Add(Vector2.one); _artUvs.Add(Vector2.up);
            _artIndices.Add(k); _artIndices.Add(k + 2); _artIndices.Add(k + 1);
            _artIndices.Add(k); _artIndices.Add(k + 3); _artIndices.Add(k + 2);
        }
        void ArtEndMesh(Mesh mesh)
        {
            if (!mesh) return;
            mesh.Clear(); mesh.SetVertices(_artVertices); mesh.SetColors(_artColors); mesh.SetUVs(0, _artUvs); mesh.SetTriangles(_artIndices, 0);
            mesh.RecalculateBounds(); mesh.RecalculateNormals();
        }

        LineRenderer ArtLine(string title, Transform root, Material material, float width, int count)
        {
            var line = new GameObject(title).AddComponent<LineRenderer>();
            line.transform.SetParent(root, false); line.useWorldSpace = false;
            line.sharedMaterial = material; line.startWidth = line.endWidth = width;
            line.numCornerVertices = 3; line.numCapVertices = 3; line.positionCount = count;
            line.shadowCastingMode = ShadowCastingMode.Off; line.receiveShadows = false;
            return line;
        }

        void CombinePlantCrown(Transform crown)
        {
            var groups = new Dictionary<Material, List<CombineInstance>>();
            var parts = new List<GameObject>();
            foreach (var filter in crown.GetComponentsInChildren<MeshFilter>())
            {
                var renderer = filter.GetComponent<MeshRenderer>();
                if (!renderer || !filter.sharedMesh) continue;
                var materials = renderer.sharedMaterials;
                for (int submesh = 0; submesh < filter.sharedMesh.subMeshCount; submesh++)
                {
                    var material = materials[Mathf.Min(submesh, materials.Length - 1)];
                    if (!groups.TryGetValue(material, out var group))
                    {
                        group = new List<CombineInstance>(); groups.Add(material, group);
                    }
                    group.Add(new CombineInstance { mesh = filter.sharedMesh, subMeshIndex = submesh, transform = crown.worldToLocalMatrix * filter.transform.localToWorldMatrix });
                }
                parts.Add(filter.gameObject);
            }
            foreach (var group in groups)
            {
                var mesh = new Mesh { name = "Объединённая геометрия механики" };
                mesh.CombineMeshes(group.Value.ToArray(), true, true); _ownedMeshes.Add(mesh);
                var go = new GameObject("Детали механики"); go.transform.SetParent(crown, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>(); renderer.sharedMaterial = group.Key;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            foreach (var part in parts) { part.SetActive(false); Destroy(part); }
        }

        Texture2D ArtWaterTexture(bool droplet)
        {
            const int width = 32, height = 64;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false, true)
            {
                name = droplet ? "Мягкая капля воды" : "Поперечное перо струи",
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                float u = x / (width - 1f), v = y / (height - 1f);
                // A rounded head with a fine trailing tip avoids rectangular particle silhouettes.
                float radius = droplet ? .42f * Mathf.Sin(Mathf.PI * Mathf.Pow(v, .68f)) : .5f;
                float edge = Mathf.Clamp01(1f - Mathf.Abs(u - .5f) / Mathf.Max(.001f, radius));
                float alpha = Mathf.Pow(edge, droplet ? 1.1f : 1.8f);
                if (droplet) alpha *= Mathf.Pow(Mathf.Sin(Mathf.PI * v), .5f);
                pixels[y * width + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
            }
            texture.SetPixels32(pixels); texture.Apply(false, true); return texture;
        }

        void ArtMakeSprinklers()
        {
            // All jets share four meshes: a soft moving body, a narrow bright core, drops and splashes.
            // The body is divided into small segments so the jet drains from the nozzle down.
            _sprayBodyMaterial = ArtTransparent("Струя: полупрозрачный поток", new Color(.43f, .79f, .93f, .35f));
            _sprayCoreMaterial = ArtTransparent("Струя: светлое водяное ядро", new Color(.78f, .95f, 1f, .76f));
            _sprayMaterial = ArtTransparent("Капли: прозрачная вода", new Color(.70f, .93f, 1f, .9f));
            _sprayHighlightMaterial = ArtTransparent("Водяные блики и брызги", new Color(1f, 1f, 1f, .96f));
            _sprayDropTexture = ArtWaterTexture(true); _sprayBodyTexture = ArtWaterTexture(false);
            _sprayBodyMaterial.SetTexture("_BaseMap", _sprayBodyTexture);
            _sprayCoreMaterial.SetTexture("_BaseMap", _sprayBodyTexture);
            _sprayMaterial.SetTexture("_BaseMap", _sprayDropTexture);
            _sprayHighlightMaterial.SetTexture("_BaseMap", _sprayDropTexture);
            _sprinklerWarning = ArtSignalMaterial("Поливалка: янтарное предупреждение", new Color(1f, .58f, .12f, 1f));
            _sprayBodyMesh = ArtDynamicMesh("Непрерывный поток поливалок", _sprayBodyMaterial);
            _sprayCoreMesh = ArtDynamicMesh("Светлое ядро падающей воды", _sprayCoreMaterial);
            _sprayMesh = ArtDynamicMesh("Плотные капли поливалок", _sprayMaterial);
            _sprayHighlightMesh = ArtDynamicMesh("Блики струи и брызги на полу", _sprayHighlightMaterial);
            foreach (var s in _spec.Sprinklers)
            {
                var holder = new GameObject("Поливалка: латунная форсунка на балке").transform;
                holder.SetParent(_mechanics, false); holder.localPosition = new Vector3(s.X, 0, 0);
                float beamY = Mathf.Max(7f, s.JetHeight + .5f);
                Box("Балка форсунки", new Vector3(0, beamY, .1f), new Vector3(1.8f, .16f, .2f), _brass, holder);
                Shape(PrimitiveType.Cylinder, "Труба от балки", new Vector3(0, (beamY + s.JetHeight + .35f) / 2, 0), new Vector3(.11f, (beamY - s.JetHeight - .35f) / 2, .11f), _brass, holder);
                ArtCeilingSuspension(holder, 0f, beamY + .08f, .1f, .65f);
                Shape(PrimitiveType.Cylinder, "Латунный патрубок", new Vector3(0, s.JetHeight + .22f, 0), new Vector3(.2f, .18f, .2f), _brass, holder);
                Shape(PrimitiveType.Cylinder, "Раструб форсунки", new Vector3(0, s.JetHeight + .04f, 0), new Vector3(s.Width * .55f, .065f, .36f), _brass, holder);
                Shape(PrimitiveType.Cylinder, "Тёмное отверстие", new Vector3(0, s.JetHeight - .025f, 0), new Vector3(s.Width * .42f, .015f, .25f), _dark, holder);
                // This housing remains legible while the warning light itself flashes before emission.
                Sphere("Корпус сигнала поливалки", new Vector3(s.Width * .36f, s.JetHeight + .25f, -.25f), Vector3.one * .23f, _dark, holder);
                CombinePlantCrown(holder);
                var lamp = Sphere("Предупреждение за 0.6 с до струи", new Vector3(s.Width * .36f, s.JetHeight + .25f, -.37f), Vector3.one * .14f, _sprinklerWarning, holder).GetComponent<Renderer>();
                lamp.enabled = false; _sprinklerLamps.Add(lamp);
            }
        }

        void ArtMakeWatering()
        {
            _watering = new GameObject("Струя полива");
            _watering.transform.SetParent(_mechanics, false);
            _wateringBodyMesh = ArtDynamicMesh("Полив: мягкий голубой поток", _sprayBodyMaterial, _watering.transform);
            _wateringCoreMesh = ArtDynamicMesh("Полив: светлое ядро воды", _sprayCoreMaterial, _watering.transform);
            _wateringDropsMesh = ArtDynamicMesh("Полив: движущиеся капли и брызги", _sprayMaterial, _watering.transform);
            _watering.SetActive(false);
        }

        void ArtSyncWatering(LevelSimulation sim)
        {
            _watering.SetActive(sim.Mode == LevelMode.Watering);
            if (!_watering.activeSelf) return;
            Vector3 from = new Vector3(sim.Flight.X + .25f, sim.Flight.Y - .1f, -.34f);
            Vector3 to = from + Vector3.right * .9f + Vector3.down * .3f;
            float nearest = 2f;
            foreach (var flower in _spec.Flowers)
            {
                float distance = Vector2.Distance(new Vector2(flower.X, flower.Y), new Vector2(sim.Flight.X, sim.Flight.Y));
                if (distance < nearest) { nearest = distance; to = new Vector3(flower.X, flower.Y, -.34f); }
            }
            const int segments = 14;
            for (int layer = 0; layer < 2; layer++)
            {
                ArtBeginMesh();
                for (int i = 0; i < segments; i++)
                {
                    float a = i / (float)segments, b = (i + 1f) / segments;
                    Vector3 start = WateringPoint(from, to, a), end = WateringPoint(from, to, b);
                    Vector3 along = end - start;
                    Vector3 across = Vector3.Cross(along.normalized, Vector3.forward);
                    float ripple = 1f + .12f * Mathf.Sin(i * .9f - sim.Time * 11f);
                    float halfWidth = (layer == 0 ? .075f : .028f) * Mathf.Lerp(.7f, 1.25f, b) * ripple;
                    ArtQuad((start + end) * .5f - Vector3.forward * (layer * .012f), across * halfWidth, along * .54f);
                }
                ArtEndMesh(layer == 0 ? _wateringBodyMesh : _wateringCoreMesh);
            }
            ArtBeginMesh();
            for (int i = 0; i < 10; i++)
            {
                float phase = Mathf.Repeat(sim.Time * 1.7f + i * .137f, 1f);
                Vector3 point = WateringPoint(from, to, phase);
                point += Vector3.up * (Mathf.Sin(i * 5.7f + sim.Time * 9f) * .045f) - Vector3.forward * .035f;
                ArtQuad(point, Vector3.right * .025f, Vector3.up * .052f);
            }
            for (int i = 0; i < 6; i++)
            {
                float age = Mathf.Repeat(sim.Time * 2.2f + i * .173f, 1f);
                float side = i % 2 == 0 ? -1f : 1f;
                Vector3 point = to + new Vector3(side * (.04f + age * .22f), age * .32f - age * age * .46f, -.045f);
                float size = Mathf.Sin(age * Mathf.PI);
                ArtQuad(point, Vector3.right * (.026f * size), Vector3.up * (.045f * size));
            }
            ArtEndMesh(_wateringDropsMesh);
        }

        static Vector3 WateringPoint(Vector3 from, Vector3 to, float t)
            => Vector3.Lerp(from, to, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * .13f);

        void MakeGate(float x, float y, float halfHeight)
        {
            if (!_gatePanelMaterial)
            {
                _gatePanelMaterial = Mat("Шлюз: сплошное тёплое дерево", new Color(.28f, .18f, .10f), .12f, .28f);
                _gateClosed = ArtSignalMaterial("Шлюз закрыт: янтарная лампа", new Color(1f, .61f, .16f, 1f));
                _gateOpen = ArtSignalMaterial("Шлюз открыт: мятная лампа", new Color(.42f, 1f, .72f, 1f));
            }
            var root = new GameObject("Шлюз: затвор в латунных направляющих").transform;
            root.SetParent(_mechanics, false); root.localPosition = new Vector3(x, y, 0);
            foreach (float side in new[] { -.54f, .54f })
            {
                Box("Неподвижная латунная направляющая", new Vector3(side, .2f, -.03f), new Vector3(.14f, halfHeight * 2 + .65f, .58f), _brass, root);
                Box("Паз направляющей", new Vector3(side, .16f, -.345f), new Vector3(.048f, halfHeight * 2 + .56f, .045f), _dark, root);
            }
            Box("Верхняя кассета затвора", new Vector3(0, halfHeight + .28f, .02f), new Vector3(1.25f, .38f, .68f), _brass, root);
            ArtCeilingSuspension(root, y, halfHeight + .47f, .02f, .48f);
            // The guide feet start at the bottom of the existing rails and reach the floor.
            const float floorTop = -.04f;
            float guideBottom = y - halfHeight - .125f;
            if (guideBottom > floorTop + .12f)
                foreach (float side in new[] { -.54f, .54f })
                {
                    Box("Ножка направляющей до пола", new Vector3(side, (guideBottom + floorTop) * .5f - y, .12f),
                        new Vector3(.14f, guideBottom - floorTop, .32f), _brass, root);
                    Box("Опора направляющей на полу", new Vector3(side, floorTop + .06f - y, .12f),
                        new Vector3(.38f, .12f, .58f), _dark, root);
                }
            Box("Тёмный корпус индикатора", new Vector3(0, halfHeight - .25f, -.36f), new Vector3(.48f, .28f, .14f), _dark, root);
            CombinePlantCrown(root);
            var lamp = Sphere("Индикатор: закрыт / открыт", new Vector3(0, halfHeight - .25f, -.47f), new Vector3(.29f, .18f, .10f), _gateClosed, root).GetComponent<Renderer>();
            var moving = new GameObject("Сплошная поднимающаяся панель").transform;
            moving.SetParent(root, false);
            Box("Непрозрачная деревянная панель", Vector3.zero, new Vector3(.96f, halfHeight * 2 + .12f, .42f), _gatePanelMaterial, moving);
            Box("Латунный нижний башмак", new Vector3(0, -halfHeight, -.04f), new Vector3(.96f, .14f, .48f), _brass, moving);
            // One inset plate emphasizes a single solid shutter, without ladder-like crossbars.
            Box("Цельная металлическая накладка", new Vector3(0, 0, -.23f), new Vector3(.70f, halfHeight * 2 - .5f, .055f), _dark, moving);
            Box("Обод шкалы силы", new Vector3(0, halfHeight * .42f, -.28f), new Vector3(.77f, .23f, .035f), _brass, moving);
            Box("Фон шкалы силы", new Vector3(0, halfHeight * .42f, -.305f), new Vector3(.65f, .12f, .03f), _dark, moving);
            CombinePlantCrown(moving);
            var progress = Box("Заполнение силы на затворе", new Vector3(-.325f, halfHeight * .42f, -.33f), new Vector3(.001f, .12f, .025f), _gateOpen, moving).transform;
            _gates.Add(moving); _gateArt.Add(new GateArt { Panel = moving, Progress = progress, Lamp = lamp, Height = halfHeight });
        }

        void ArtSyncGates(LevelSimulation sim, float dt)
        {
            for (int i = 0; i < _gateArt.Count; i++)
            {
                var art = _gateArt[i];
                float open = sim.SluiceOpen[i] ? 1f : 0f;
                var p = art.Panel.localPosition;
                p.y = Mathf.Lerp(p.y, open * (art.Height * 2 + .42f), 1f - Mathf.Exp(-dt * 4f));
                art.Panel.localPosition = p;
                art.Lamp.sharedMaterial = sim.SluiceOpen[i] ? _gateOpen : _gateClosed;
                float fill = sim.SluiceOpen[i] ? 1f : Mathf.Clamp01(sim.SluiceProgress[i] / Mathf.Max(.01f, _spec.Sluices[i].HoldSeconds));
                art.Progress.localScale = new Vector3(Mathf.Max(.001f, .65f * fill), .12f, .025f);
                art.Progress.localPosition = new Vector3(-.325f + .325f * fill, art.Height * .42f, -.33f);
            }
        }

        void ArtMakeAnchor(float x, float y)
        {
            if (!_ringMaterial) _ringMaterial = ArtTransparent("Крюк: мятное приглашение", new Color(.5f, 1f, .8f, .34f));
            var fixture = new GameObject("Крюк: подвесная балка").transform;
            fixture.SetParent(_mechanics, false); fixture.localPosition = new Vector3(x, y, .05f);
            Box("Балка над цепью", new Vector3(0, 1.48f, .1f), new Vector3(1.6f, .14f, .2f), _brass, fixture);
            ArtCeilingSuspension(fixture, y, 1.55f, .1f, .62f);
            // Suspension pivot is above the hook; the target moves with the chain.
            var pivot = new GameObject("Короткая раскачивающаяся цепь").transform;
            pivot.SetParent(fixture, false); pivot.localPosition = new Vector3(0, 1.4f, 0);
            ArtMakeChain(pivot);
            var hookPath = new List<Vector3> { new Vector3(0, -.92f, 0), new Vector3(0, -1.13f, 0) };
            for (int j = 0; j < 28; j++)
            {
                float a = Mathf.Lerp(90, 330, j / 27f) * Mathf.Deg2Rad;
                hookPath.Add(new Vector3(.2f + Mathf.Cos(a) * .2f, -1.34f + Mathf.Sin(a) * .2f, 0));
            }
            ArtTube("Объёмный латунный крюк", pivot, hookPath, .052f, _brass);
            var target = new GameObject("GripPoint крюка").transform; target.SetParent(pivot, false);
            target.localPosition = new Vector3(.2f, -1.54f, -.035f); _anchors.Add(target);
            var ring = ArtLine("Радиус захвата: мягкое мятное кольцо", fixture, _ringMaterial, .045f, 49);
            for (int j = 0; j < 49; j++)
            {
                float a = j * Mathf.PI * 2 / 48;
                ring.SetPosition(j, new Vector3(.2f + Mathf.Cos(a) * .49f, -.14f + Mathf.Sin(a) * .49f, -.08f));
            }
            ring.gameObject.SetActive(false);
            _hookArt.Add(new HookArt { Pivot = pivot, Ring = ring.transform, X = x, Y = y });
        }

        void ArtCeilingSuspension(Transform fixture, float fixtureY, float beamTop, float beamZ, float halfSpan)
        {
            // All fixtures connect to the continuous structural beam at route y=8.5, z=4.
            // The rods rise behind the corridor, above the mechanism, leaving the flight band open.
            float ceilingY = 8.5f - fixtureY;
            float ceilingZ = 4f - fixture.localPosition.z;
            foreach (float side in new[] { -halfSpan, halfSpan })
            {
                var bottom = new Vector3(side, beamTop, beamZ);
                var top = new Vector3(side, ceilingY, ceilingZ);
                ArtTube("Подвеска к потолочной балке", fixture, new List<Vector3> { bottom, top }, .032f, _brass);
                Box("Хомут потолочной балки", top, new Vector3(.22f, .22f, .36f), _dark, fixture);
                Box("Пятка подвески на планке", bottom, new Vector3(.19f, .12f, .24f), _brass, fixture);
            }
        }

        void ArtTube(string title, Transform parent, List<Vector3> path, float radius, Material material)
        {
            var vertices = new List<Vector3>(); var indices = new List<int>();
            const int sides = 8;
            for (int j = 0; j < path.Count; j++)
            {
                Vector3 tangent = j == 0 ? path[1] - path[0] : j == path.Count - 1 ? path[j] - path[j - 1] : path[j + 1] - path[j - 1];
                Vector3 radial = Vector3.Cross(tangent.normalized, Vector3.forward).normalized;
                for (int k = 0; k < sides; k++)
                {
                    float a = k * Mathf.PI * 2 / sides;
                    vertices.Add(path[j] + (radial * Mathf.Cos(a) + Vector3.forward * Mathf.Sin(a)) * radius);
                    if (j == path.Count - 1) continue;
                    int v = j * sides + k, next = (j + 1) * sides + k;
                    int side = j * sides + (k + 1) % sides, nextSide = (j + 1) * sides + (k + 1) % sides;
                    indices.Add(v); indices.Add(next); indices.Add(side);
                    indices.Add(side); indices.Add(next); indices.Add(nextSide);
                }
            }
            var mesh = new Mesh { name = title }; mesh.SetVertices(vertices); mesh.SetTriangles(indices, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            _ownedMeshes.Add(mesh);
            var go = new GameObject(title); go.transform.SetParent(parent, false); go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>(); renderer.sharedMaterial = material; renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        void ArtMakeChain(Transform pivot)
        {
            var vertices = new List<Vector3>(); var triangles = new List<int>();
            const int segments = 12, sides = 6;
            for (int link = 0; link < 5; link++)
            {
                int start = vertices.Count;
                Vector3 across = link % 2 == 0 ? Vector3.right : Vector3.forward;
                Vector3 normal = Vector3.Cross(across, Vector3.up);
                for (int j = 0; j < segments; j++)
                {
                    float a = j * Mathf.PI * 2 / segments;
                    Vector3 radial = across * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a);
                    Vector3 centre = across * (Mathf.Cos(a) * .075f) + Vector3.up * (-.1f - link * .19f + Mathf.Sin(a) * .115f);
                    for (int k = 0; k < sides; k++)
                    {
                        float b = k * Mathf.PI * 2 / sides;
                        vertices.Add(centre + (radial * Mathf.Cos(b) + normal * Mathf.Sin(b)) * .018f);
                        int v = start + j * sides + k;
                        int next = start + ((j + 1) % segments) * sides + k;
                        int side = start + j * sides + (k + 1) % sides;
                        int nextSide = start + ((j + 1) % segments) * sides + (k + 1) % sides;
                        triangles.Add(v); triangles.Add(next); triangles.Add(side);
                        triangles.Add(side); triangles.Add(next); triangles.Add(nextSide);
                    }
                }
            }
            var mesh = new Mesh { name = "Пять объёмных звеньев цепи" };
            mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds(); _ownedMeshes.Add(mesh);
            var go = new GameObject("Латунная цепь из пяти звеньев"); go.transform.SetParent(pivot, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>(); renderer.sharedMaterial = _brass; renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        void ArtMakeWater(float length, float margin)
        {
            _artWaterLength = length; _artWaterMargin = margin;
            var material = WaterMaterial ? WaterMaterial : _blue;
            _water = Box("Вода каналов с рябью", new Vector3(length / 2, .08f, .6f), new Vector3(length + margin * 2, .07f, 3.4f), material, _scenery).transform;
            foreach (float z in new[] { -1.23f, 2.43f })
            {
                Box("Каменный бортик канала", new Vector3(length / 2, .13f, z), new Vector3(length + margin * 2, .3f, .22f), _cream, _scenery);
                Box("Латунная кромка бортика", new Vector3(length / 2, .29f, z), new Vector3(length + margin * 2, .055f, .24f), _brass, _scenery);
            }
            _glintMaterial = ArtTransparent("Светлые блики на воде", new Color(.75f, .95f, .91f, .37f));
            _glintMesh = ArtDynamicMesh("Течение: короткие блики вдоль воды", _glintMaterial);
        }

        void ArtMakeGusts()
        {
            _windMaterial = ArtTransparent("Порыв: полупрозрачные короткие штрихи", new Color(.84f, .98f, .9f, .28f));
            _gustMesh = ArtDynamicMesh("Порывы: движущиеся частицы", _windMaterial);
            foreach (var zone in _spec.Gusts)
            {
                var leaves = Model("12-fern-rosette", true, _mechanics, new Vector3((zone.StartX + zone.EndX) / 2, .1f, 2.8f), 1.4f);
                if (leaves) CombinePlantCrown(leaves.transform);
                _gustArt.Add(new GustArt { Zone = zone, Leaves = leaves ? leaves.transform : null });
            }
        }

        void ArtMakeFinalPlant(float x, float y)
        {
            var plantRoot = new GameObject("Сердце оранжереи: растение высотой 3 метра").transform;
            plantRoot.SetParent(_scenery, false); plantRoot.localPosition = new Vector3(x + .15f, 1f, 1f);
            var authored = Model("11-shrub-flowering", true, plantRoot, Vector3.zero, 1f);
            if (authored)
            {
                Bounds bounds = default; bool has = false;
                foreach (var renderer in authored.GetComponentsInChildren<Renderer>())
                {
                    if (!has) { bounds = renderer.bounds; has = true; } else bounds.Encapsulate(renderer.bounds);
                }
                if (has && bounds.size.y > .01f)
                {
                    float scale = 3.15f / bounds.size.y;
                    authored.transform.localScale = Vector3.one * scale;
                    authored.transform.localPosition -= new Vector3(bounds.center.x - plantRoot.position.x, bounds.min.y - plantRoot.position.y, bounds.center.z - plantRoot.position.z) * scale;
                }
            }
            Model("22-planter-round", true, _scenery, new Vector3(x + .15f, .88f, 1f), 1.65f);
            // Eight visible buds are tied to the eight actual final commands.
            for (int i = 0; i < _spec.FinalCommands.Count; i++)
            {
                float side = i % 2 == 0 ? -1 : 1;
                float h = .9f + (i / 2) * .62f;
                float spread = .68f + Mathf.Sin(i * 1.8f) * .22f;
                var bud = new GameObject("Бутон команды " + (i + 1)).transform;
                bud.SetParent(_mechanics, false);
                bud.localPosition = plantRoot.localPosition + new Vector3(side * spread, h, -.7f);
                var petals = new GameObject("Раскрывающиеся лепестки").transform; petals.SetParent(bud, false);
                for (int p = 0; p < 7; p++)
                {
                    float a = p * Mathf.PI * 2 / 7;
                    var petal = Sphere("Лепесток", new Vector3(Mathf.Cos(a) * .23f, Mathf.Sin(a) * .23f, 0), new Vector3(.36f, .19f, .1f), _petal, petals);
                    petal.transform.localRotation = Quaternion.Euler(0, 0, a * Mathf.Rad2Deg);
                }
                Sphere("Золотое сердце бутона", new Vector3(0, 0, -.065f), new Vector3(.19f, .19f, .12f), _brass, petals);
                CombinePlantCrown(petals);
                petals.localScale = new Vector3(.24f, .5f, .7f);
                _budArt.Add(new BudArt { Petals = petals, Command = i, Size = Vector3.one });
            }
        }

        void ArtSyncSprinklers(LevelSimulation sim)
        {
            if (!_sprayMesh) return;
            const float speed = 8.5f;
            ArtBeginMesh();
            foreach (var s in _spec.Sprinklers)
            {
                float travel = s.JetHeight / speed;
                const int segments = 40;
                for (int j = 0; j < segments; j++)
                {
                    float fraction = (j + .5f) / segments;
                    if (!s.IsOn(sim.Time - fraction * travel)) continue;
                    float y = s.JetHeight * (1f - fraction);
                    for (int lane = 0; lane < 5; lane++)
                    {
                        float ripple = Mathf.Sin(j * .68f + lane * 2f - sim.Time * 12f) * .018f;
                        float fan = .66f + .34f * fraction;
                        float across = (lane - 2) * s.Width * .16f * fan + ripple;
                        float width = s.Width * (.12f + .012f * Mathf.Sin(j + lane)) * fan;
                        ArtQuad(new Vector3(s.X + across, y, .08f + lane * .006f), Vector3.right * width, Vector3.up * (s.JetHeight / segments * .53f));
                    }
                }
            }
            ArtEndMesh(_sprayBodyMesh);
            ArtBeginMesh();
            foreach (var s in _spec.Sprinklers)
            {
                float travel = s.JetHeight / speed;
                const int segments = 40;
                for (int j = 0; j < segments; j++)
                {
                    float fraction = (j + .5f) / segments;
                    if (!s.IsOn(sim.Time - fraction * travel)) continue;
                    float ripple = Mathf.Sin(j * .33f - sim.Time * 6f) * .017f;
                    ArtQuad(new Vector3(s.X + ripple, s.JetHeight * (1f - fraction), .015f), Vector3.right * (.037f + .015f * fraction), Vector3.up * (s.JetHeight / segments * .53f));
                }
            }
            ArtEndMesh(_sprayCoreMesh);
            ArtBeginMesh();
            for (int i = 0; i < _spec.Sprinklers.Count; i++)
            {
                var s = _spec.Sprinklers[i];
                float travel = s.JetHeight / speed;
                const int drops = 280;
                for (int p = 0; p < drops; p++)
                {
                    float age = Mathf.Repeat(sim.Time + p * travel / drops, travel);
                    if (!s.IsOn(sim.Time - age)) continue;
                    float lateral = Mathf.Sin(p * 12.9898f) * s.Width * .47f * (.66f + .34f * age / travel);
                    float shimmer = .5f + .5f * Mathf.Sin(p * 5.31f);
                    var position = new Vector3(s.X + lateral + Mathf.Sin(age * 17f + p) * .018f, s.JetHeight - age * speed, -.05f - .025f * shimmer);
                    ArtQuad(position, Vector3.right * (.022f + .012f * shimmer), Vector3.up * (.045f + .035f * shimmer));
                }
                float phase = Mathf.Repeat(sim.Time + s.Phase, s.Period);
                bool warning = !s.IsOn(sim.Time) && phase >= s.Period - .6f;
                if (i < _sprinklerLamps.Count) _sprinklerLamps[i].enabled = warning && Mathf.Repeat(sim.Time * 5f, 1f) < .72f;
                if (!warning) continue;
                for (int p = 0; p < 12; p++)
                {
                    float fall = Mathf.Repeat(sim.Time * 2.4f + p * .17f, 1f);
                    ArtQuad(new Vector3(s.X + Mathf.Sin(p * 7.9f) * s.Width * .28f, s.JetHeight - fall * .52f, -.09f), Vector3.right * .034f, Vector3.up * .055f);
                }
            }
            ArtEndMesh(_sprayMesh);
            ArtBeginMesh();
            foreach (var s in _spec.Sprinklers)
            {
                float travel = s.JetHeight / speed;
                for (int p = 0; p < 72; p++)
                {
                    float age = Mathf.Repeat(sim.Time + p * travel / 72f, travel);
                    if (!s.IsOn(sim.Time - age)) continue;
                    float x = s.X + Mathf.Sin(p * 7.91f) * s.Width * .44f * (.66f + .34f * age / travel);
                    ArtQuad(new Vector3(x, s.JetHeight - age * speed, -.12f), Vector3.right * .016f, Vector3.up * (.055f + .025f * Mathf.Sin(p)));
                }
                for (int p = 0; p < 40; p++)
                {
                    float age = Mathf.Repeat(sim.Time * 2.5f + p * .618f, 1f);
                    if (!s.IsOn(sim.Time - travel - age * .38f)) continue;
                    float side = p % 2 == 0 ? -1f : 1f;
                    float x = s.X + Mathf.Sin(p * 3.73f) * s.Width * .36f + side * age * .70f;
                    float y = .08f + Mathf.Sin(age * Mathf.PI) * (.20f + .30f * Mathf.Repeat(p * .371f, 1f));
                    ArtQuad(new Vector3(x, y, -2.4f - .08f * Mathf.Sin(p)), new Vector3(.026f, side * .012f, 0), new Vector3(side * .017f, .035f, 0));
                }
                // Short bright ripples anchor the flow to the floor rather than a hanging dotted line.
                if (s.IsOn(sim.Time - travel))
                    for (int p = 0; p < 7; p++)
                    {
                        float spread = Mathf.Repeat(sim.Time * 1.8f + p / 7f, 1f);
                        ArtQuad(new Vector3(s.X + (p - 3) * .17f, .065f, -2.4f + spread * .04f), Vector3.right * (.07f + spread * .1f), Vector3.up * .012f);
                    }
            }
            ArtEndMesh(_sprayHighlightMesh);
        }

        void ArtSync(LevelSimulation sim, float dt)
        {
            ArtSyncSprinklers(sim);
            for (int i = 0; i < _hookArt.Count; i++)
            {
                var art = _hookArt[i];
                art.Pivot.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(sim.Time * 1.9f + i) * (sim.IsAnchored && sim.ActiveAnchorIndex == i ? 2.6f : 1.15f));
                float distance = Vector2.Distance(new Vector2(sim.Flight.X, sim.Flight.Y), new Vector2(art.X, art.Y));
                bool nearby = distance <= _spec.Anchors[i].Radius && !sim.IsAnchored;
                art.Ring.gameObject.SetActive(nearby);
                if (nearby) art.Ring.localScale = Vector3.one * (1f + Mathf.Sin(sim.Time * 3f) * .055f);
            }
            if (_gustMesh)
            {
                ArtBeginMesh();
                foreach (var art in _gustArt)
                {
                    float force = art.Zone.VelocityAt(sim.Time);
                    if (art.Leaves) art.Leaves.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(sim.Time * (force != 0 ? 6 : 1.3f)) * (force != 0 ? 7 : 1));
                    if (Mathf.Abs(force) < .001f) continue;
                    for (int p = 0; p < 36; p++)
                    {
                        float x = Mathf.Lerp(art.Zone.StartX, art.Zone.EndX, Mathf.Repeat(p * .618033f, 1f));
                        float y = _spec.Route.CenterAt(x) + (Mathf.Repeat(p * .324717f + sim.Time * Mathf.Sign(force) * .29f, 1f) - .5f) * 3.6f;
                        ArtQuad(new Vector3(x + Mathf.Sin(sim.Time + p) * .1f, y, .45f), Vector3.right * .014f, Vector3.up * (.11f + .05f * Mathf.Sin(p)));
                    }
                }
                ArtEndMesh(_gustMesh);
            }
            if (_glintMesh)
            {
                ArtBeginMesh();
                for (float x = -_artWaterMargin; x < _artWaterLength + _artWaterMargin; x += 1.7f)
                {
                    float drift = .34f;
                    foreach (var current in _spec.Currents) if (x >= current.StartX && x <= current.EndX) { drift = current.Drift; break; }
                    float slide = Mathf.Repeat(sim.Time * drift, 1.7f);
                    for (int z = 0; z < 3; z++)
                    {
                        float depth = -.65f + z * 1f + Mathf.Sin(x * 2.7f + z) * .19f;
                        float shimmer = .08f + .13f * (.5f + .5f * Mathf.Sin(sim.Time * 1.7f + x + z));
                        ArtQuad(new Vector3(x + slide, .123f, depth), Vector3.right * shimmer, Vector3.forward * .018f);
                    }
                }
                ArtEndMesh(_glintMesh);
            }
            foreach (var bud in _budArt)
            {
                bool open = sim.CurrentCommandIndex > bud.Command || sim.Finished;
                var target = open ? bud.Size : new Vector3(.24f, .5f, .7f);
                bud.Petals.localScale = Vector3.Lerp(bud.Petals.localScale, target, 1f - Mathf.Exp(-dt * 4f));
                bud.Petals.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(sim.Time * .9f + bud.Command) * 3f);
            }
        }

        void ArtClear()
        {
            if (_sprayDropTexture) Destroy(_sprayDropTexture);
            if (_sprayBodyTexture) Destroy(_sprayBodyTexture);
            _sprayDropTexture = null; _sprayBodyTexture = null;
            _hookArt.Clear(); _gustArt.Clear(); _budArt.Clear(); _gateArt.Clear(); _sprinklerLamps.Clear();
            _wateringBodyMesh = _wateringCoreMesh = _wateringDropsMesh = null;
            _sprayMesh = null; _sprayBodyMesh = null; _sprayCoreMesh = null; _sprayHighlightMesh = null; _gustMesh = null; _glintMesh = null;
            _sprayMaterial = null; _sprayBodyMaterial = null; _sprayCoreMaterial = null; _sprayHighlightMaterial = null; _sprinklerWarning = null;
            _gatePanelMaterial = null; _gateClosed = null; _gateOpen = null;
            _windMaterial = null; _ringMaterial = null; _glintMaterial = null;
        }
    }
}
