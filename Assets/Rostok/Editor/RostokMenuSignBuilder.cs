using System;
using System.IO;
using Rostok.Gameplay;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Rostok.Editor
{
    /// <summary>Builds the garden sign used by the authored SignMenu controller.</summary>
    public static class RostokMenuSignBuilder
    {
        public const float BoardWidth = 2.5f;
        public const float BoardHeight = .70f;
        public const float BoardDepth = .06f;
        public const float BoardCenterY = -.25f;
        public const float ChainLength = .40f;
        public const float LabelFontSize = 4.0f;
        const float SwingHeight = BoardCenterY + BoardHeight * .5f + ChainLength;
        const float BoardInBoardY = -BoardHeight * .5f;

        /// <summary>
        /// The origin is the menu slot. The board is 2.5 x 0.7 metres, centred 0.25m below it;
        /// frame the menu or scale its parent so the longest label remains readable.
        /// Reimport/canonicalize the saved prefab before constructing scene instances.
        /// </summary>
        public static MenuSign BuildMenuSignPrefab(TMP_FontAsset font, string outputPath)
        {
            if (!font) throw new ArgumentNullException(nameof(font));
            if (string.IsNullOrEmpty(outputPath) || !outputPath.StartsWith("Assets/", StringComparison.Ordinal)
                || !outputPath.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Expected an Assets/.../*.prefab path.", nameof(outputPath));

            string directory = Path.GetDirectoryName(outputPath).Replace('\\', '/');
            Directory.CreateDirectory(directory);
            AssetDatabase.Refresh();
            string stem = Path.GetFileNameWithoutExtension(outputPath);
            var cream = Lit(directory + "/" + stem + "Cream.mat", new Color(.94f, .93f, .84f), 0f, .22f);
            var brass = Lit(directory + "/" + stem + "Rim.mat", new Color(.72f, .57f, .35f), .45f, .32f, true);
            var chain = Lit(directory + "/" + stem + "Chains.mat", new Color(.30f, .25f, .15f), .55f, .28f);
            var metal = Lit(directory + "/" + stem + "Support.mat", new Color(.045f, .16f, .12f), .65f, .30f);
            var loopMesh = BuildLoopMesh(directory + "/" + stem + "Loop.asset");

            var root = new GameObject("MenuSign");
            root.transform.localScale = Vector3.one * .82f; // Keep lower hooks clear of the board above.
            try
            {
                var sign = root.AddComponent<MenuSign>();
                var swing = Node("SwingPivot", root.transform, new Vector3(0f, SwingHeight, 0f));
                sign.SwingPivot = swing;
                sign.ChainLength = ChainLength;
                var board = Node("Board", swing, new Vector3(0f, -ChainLength, 0f));
                sign.Board = board;
                sign.HookLeft = Node("HookLeft", root.transform, new Vector3(-.68f, SwingHeight, 0f));
                sign.HookRight = Node("HookRight", root.transform, new Vector3(.68f, SwingHeight, 0f));
                sign.AttachLeft = Node("AttachLeft", board, new Vector3(-.68f, 0f, 0f));
                sign.AttachRight = Node("AttachRight", board, new Vector3(.68f, 0f, 0f));
                foreach (var hook in new[] { sign.HookLeft, sign.HookRight })
                    Loop("BrassHook", hook, new Vector3(0f, .017f, 0f), .017f, loopMesh, brass);
                foreach (var eye in new[] { sign.AttachLeft, sign.AttachRight })
                    Loop("BoardEyelet", eye, new Vector3(0f, -.026f, 0f), .026f, loopMesh, brass);
                sign.RopeLeft = Primitive("RopeLeft", PrimitiveType.Cylinder, root.transform,
                    new Vector3(-.68f, SwingHeight - ChainLength * .5f, 0f),
                    new Vector3(sign.RopeRadius * 2f, ChainLength * .5f, sign.RopeRadius * 2f), chain).transform;
                sign.RopeRight = Primitive("RopeRight", PrimitiveType.Cylinder, root.transform,
                    new Vector3(.68f, SwingHeight - ChainLength * .5f, 0f),
                    new Vector3(sign.RopeRadius * 2f, ChainLength * .5f, sign.RopeRadius * 2f), chain).transform;

                const float postX = 1.52f, postZ = .10f;
                float armY = SwingHeight + .05f;
                Primitive("BracketArm", PrimitiveType.Cube, root.transform,
                    new Vector3(.06f, armY, 0f), new Vector3(2.92f, .03f, .075f), metal);
                Primitive("BracketElbow", PrimitiveType.Cube, root.transform,
                    new Vector3(postX, armY, .05f), new Vector3(.10f, .10f, .20f), metal);
                sign.SupportPost = Primitive("SupportPost", PrimitiveType.Cylinder, root.transform,
                    new Vector3(postX, armY - .6f, postZ), new Vector3(.09f, .6f, .09f), metal).transform;
                sign.SupportRing = Primitive("SupportRing", PrimitiveType.Cylinder, root.transform,
                    new Vector3(postX, armY - .07f, postZ), new Vector3(.12f, .0225f, .12f), brass).transform;
                sign.SupportFoot = Primitive("SupportFoot", PrimitiveType.Cylinder, root.transform,
                    new Vector3(postX, armY - 1.175f, postZ), new Vector3(.30f, .025f, .30f), metal).transform;
                foreach (float dx in new[] { -.08f, .08f })
                    Primitive("FootBolt", PrimitiveType.Sphere, sign.SupportFoot,
                        new Vector3(dx / .30f, 1f, 0f), new Vector3(.07f, .40f, .07f), brass);

                // The slightly larger rear plate presents a single continuous emissive rim.
                // The cream face covers its centre from the camera at negative Z.
                var rim = Primitive("BrassRim", PrimitiveType.Cube, board,
                    new Vector3(0f, BoardInBoardY, .018f), new Vector3(BoardWidth + .07f, BoardHeight + .07f, .045f), brass);
                sign.Rim = rim.GetComponent<Renderer>();
                Primitive("CreamBoard", PrimitiveType.Cube, board,
                    new Vector3(0f, BoardInBoardY, 0f), new Vector3(BoardWidth, BoardHeight, BoardDepth), cream, true);

                var labelObject = new GameObject("Label", typeof(RectTransform), typeof(TextMeshPro));
                labelObject.transform.SetParent(board, false);
                labelObject.transform.localPosition = new Vector3(.025f, BoardInBoardY, -.052f);
                var label = labelObject.GetComponent<TextMeshPro>();
                label.font = font;
                label.text = "Обучение";
                label.color = sign.LabelColor;
                label.fontSize = LabelFontSize;
                label.enableAutoSizing = true;
                label.fontSizeMin = 2.2f;
                label.fontSizeMax = LabelFontSize;
                label.characterWidthAdjustment = 20f;
                label.textWrappingMode = TextWrappingModes.Normal;
                label.maxVisibleLines = 2;
                label.overflowMode = TextOverflowModes.Ellipsis;
                label.alignment = TextAlignmentOptions.Center;
                label.rectTransform.sizeDelta = new Vector2(BoardWidth - .16f, .60f);
                label.margin = new Vector4(.015f, 0f, .015f, 0f);
                var textRenderer = label.GetComponent<Renderer>();
                textRenderer.shadowCastingMode = ShadowCastingMode.Off;
                textRenderer.receiveShadows = false;
                sign.Label = label;

                var noteObject = new GameObject("Note", typeof(RectTransform), typeof(TextMeshPro));
                noteObject.transform.SetParent(board, false);
                noteObject.transform.localPosition = new Vector3(.025f, BoardInBoardY - .25f, -.052f);
                var note = noteObject.GetComponent<TextMeshPro>();
                note.font = font;
                note.text = "Семь коротких уроков";
                note.color = sign.LabelColor * new Color(1f, 1f, 1f, .75f);
                note.fontSize = 1.3f;
                note.enableAutoSizing = false;
                note.textWrappingMode = TextWrappingModes.NoWrap;
                note.overflowMode = TextOverflowModes.Ellipsis;
                note.maxVisibleLines = 1;
                note.alignment = TextAlignmentOptions.Center;
                note.rectTransform.sizeDelta = new Vector2(BoardWidth - .20f, .20f);
                var noteRenderer = note.GetComponent<Renderer>();
                noteRenderer.shadowCastingMode = ShadowCastingMode.Off;
                noteRenderer.receiveShadows = false;
                sign.Note = note;
                noteObject.SetActive(false);

                var padlock = Node("Lock", board, new Vector3(-BoardWidth * .5f + .15f, BoardInBoardY - .19f, -.075f));
                Primitive("LockBody", PrimitiveType.Cube, padlock, Vector3.zero, new Vector3(.15f, .12f, .045f), brass);
                Primitive("ShackleLeft", PrimitiveType.Cylinder, padlock, new Vector3(-.045f, .09f, .01f), new Vector3(.018f, .035f, .018f), brass);
                Primitive("ShackleRight", PrimitiveType.Cylinder, padlock, new Vector3(.045f, .09f, .01f), new Vector3(.018f, .035f, .018f), brass);
                Primitive("ShackleTop", PrimitiveType.Cube, padlock, new Vector3(0f, .125f, .01f), new Vector3(.105f, .018f, .018f), brass);
                Primitive("Keyhole", PrimitiveType.Sphere, padlock, new Vector3(0f, 0f, -.027f), new Vector3(.025f, .035f, .006f), chain);
                sign.Lock = padlock;
                padlock.gameObject.SetActive(false);

                var sprout = Node("Sprout", board, new Vector3(BoardWidth * .5f - .18f, BoardInBoardY + BoardHeight * .5f + .08f, -.085f));
                const string plantPath = "Assets/Rostok/Art/Models/Plants/01-seedling-two.glb";
                var plant = AssetDatabase.LoadAssetAtPath<GameObject>(plantPath);
                if (!plant) throw new InvalidOperationException("Missing imported sign sprout: " + plantPath);
                var plantObject = (GameObject)PrefabUtility.InstantiatePrefab(plant);
                plantObject.name = "SeedlingModel";
                plantObject.transform.SetParent(sprout, false);
                plantObject.transform.localPosition = Vector3.zero;
                plantObject.transform.localRotation = Quaternion.Euler(0f, 18f, 0f);
                // MenuSign writes Sprout.localScale itself; fit the nested model, not its wrapper.
                FitHeight(plantObject, .29f);
                sign.Sprout = sprout;

                sign.RobotAnchor = Node("RobotAnchor", root.transform, new Vector3(-2.25f, -.15f, -.20f));
                sign.GripPoint = Node("GripPoint", board, new Vector3(-BoardWidth * .5f - .03f, BoardInBoardY, -.055f));

                // Seedling GLB renderers and thin brass/rope details must not flicker in the shadow map.
                sign.DisableDecorativeShadows();
                foreach (var renderer in sprout.GetComponentsInChildren<Renderer>(true))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, outputPath, out bool success);
                if (!success || !prefab) throw new InvalidOperationException("Could not save sign prefab: " + outputPath);
                AssetDatabase.SaveAssets();
                Debug.Log("[Rostok] Built MenuSign: board=" + BoardWidth + "x" + BoardHeight +
                    "m, chains=" + ChainLength + "m; world-space Cyrillic TMP label: " + outputPath);
                // Audit the serialized prefab after import, rather than only the temporary builder object.
                // This is diagnostic: screenshots are the final readability check.
                AssetDatabase.ImportAsset(outputPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                var imported = AssetDatabase.LoadAssetAtPath<GameObject>(outputPath);
                var probe = (GameObject)PrefabUtility.InstantiatePrefab(imported);
                try
                {
                    var probeSign = probe.GetComponent<MenuSign>();
                    foreach (string sample in new[] { "Обучение", "Оранжерея", "Настройки", "Выйти", "Обучение ещё раз", "Мягкий", "Обычный", "Точный" })
                        MeasureLabel(probeSign.Label, sample);
                    MeasureLabel(probeSign.Note, "Семь коротких уроков");
                }
                finally { Object.DestroyImmediate(probe); }
                return imported.GetComponent<MenuSign>();
            }
            finally { Object.DestroyImmediate(root); }
        }

        static void MeasureLabel(TMP_Text text, string sample)
        {
            if (!text) { Debug.LogWarning("ROSTOK_SIGN_TEXT: missing TMP component."); return; }
            text.text = sample;
            text.rectTransform.ForceUpdateRectTransforms();
            text.ComputeMarginSize();
            text.ForceMeshUpdate(true, true);
            var info = text.textInfo;
            int visible = 0;
            float tallestGlyph = 0f;
            if (info != null)
            {
                for (int i = 0; i < info.characterCount && i < info.characterInfo.Length; i++)
                {
                    var character = info.characterInfo[i];
                    if (!character.isVisible) continue;
                    visible++;
                    if (character.textElement != null && character.textElement.glyph != null)
                        tallestGlyph = Mathf.Max(tallestGlyph, character.textElement.glyph.metrics.height * character.scale);
                }
            }
            var bounds = text.textBounds;
            bool valid = visible > 0 && bounds.size.x > 0f && bounds.size.y > 0f &&
                !float.IsNaN(bounds.size.x) && !float.IsNaN(bounds.size.y) &&
                !float.IsInfinity(bounds.size.x) && !float.IsInfinity(bounds.size.y);
            float pixelsPerMetre1080 = 1080f / (18f * Mathf.Tan(17.5f * Mathf.Deg2Rad));
            float capHeight = text.font.faceInfo.capLine / text.font.faceInfo.pointSize * text.fontSize *
                (text.isOrthographic ? 1f : .1f);
            string message = "ROSTOK_SIGN_TEXT: " + text.name + " sample=«" + sample + "»" +
                "; fontSize=" + text.fontSize.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) +
                "; visible=" + visible + "/" + (info == null ? 0 : info.characterCount) +
                "; lines=" + (info == null ? 0 : info.lineCount) + "; truncated=" + text.isTextTruncated +
                "; rect=" + text.rectTransform.rect.size + "; bounds=" + bounds.size +
                "; capPx@1080/d9/FOV35=" + (capHeight * pixelsPerMetre1080).ToString("F1", System.Globalization.CultureInfo.InvariantCulture) +
                "; tallestGlyphPx=" + (tallestGlyph * pixelsPerMetre1080).ToString("F1", System.Globalization.CultureInfo.InvariantCulture) +
                "; geometryValid=" + valid + ".";
            if (valid) Debug.Log(message); else Debug.LogWarning(message);
        }

        static void Loop(string name, Transform parent, Vector3 position, float radius, Mesh mesh, Material brass)
        {
            var loop = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            loop.transform.SetParent(parent, false);
            loop.transform.localPosition = position;
            loop.transform.localScale = Vector3.one * radius;
            loop.GetComponent<MeshFilter>().sharedMesh = mesh;
            loop.GetComponent<MeshRenderer>().sharedMaterial = brass;
        }

        static Mesh BuildLoopMesh(string path)
        {
            const int around = 20, tube = 6;
            var vertices = new Vector3[(around + 1) * (tube + 1)];
            var triangles = new int[around * tube * 6];
            int index = 0;
            for (int i = 0; i <= around; i++)
            {
                float a = i * Mathf.PI * 2f / around;
                for (int j = 0; j <= tube; j++)
                {
                    float b = j * Mathf.PI * 2f / tube;
                    float r = 1f + .18f * Mathf.Cos(b);
                    vertices[i * (tube + 1) + j] = new Vector3(r * Mathf.Cos(a), r * Mathf.Sin(a), .18f * Mathf.Sin(b));
                    if (i == around || j == tube) continue;
                    int v = i * (tube + 1) + j;
                    triangles[index++] = v; triangles[index++] = v + tube + 1; triangles[index++] = v + 1;
                    triangles[index++] = v + 1; triangles[index++] = v + tube + 1; triangles[index++] = v + tube + 2;
                }
            }
            var mesh = new Mesh { name = Path.GetFileNameWithoutExtension(path), vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing)
            {
                EditorUtility.CopySerialized(mesh, existing);
                Object.DestroyImmediate(mesh);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        static Transform Node(string name, Transform parent, Vector3 position)
        {
            var node = new GameObject(name).transform;
            node.SetParent(parent, false);
            node.localPosition = position;
            return node;
        }

        static GameObject Primitive(string name, PrimitiveType type, Transform parent,
            Vector3 position, Vector3 scale, Material material, bool keepCollider = false)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = material;
            if (!keepCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        static Material Lit(string path, Color color, float metallic, float smoothness, bool emissive = false)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader) throw new InvalidOperationException("URP/Lit was not imported.");
            var material = new Material(shader) { name = Path.GetFileNameWithoutExtension(path) };
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            if (emissive)
            {
                // MenuSign changes only the property block: retain the emissive shader variant.
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", Color.black);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing)
            {
                EditorUtility.CopySerialized(material, existing);
                Object.DestroyImmediate(material);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static void FitHeight(GameObject model, float height)
        {
            var renderers = model.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) throw new InvalidOperationException("The sign sprout has no renderers.");
            var bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            if (bounds.size.y <= .0001f) throw new InvalidOperationException("The sign sprout has zero height.");
            model.transform.localScale *= height / bounds.size.y;
            bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            model.transform.position -= new Vector3(bounds.center.x - model.transform.position.x,
                bounds.min.y - model.transform.position.y, bounds.center.z - model.transform.position.z);
        }
    }
}
