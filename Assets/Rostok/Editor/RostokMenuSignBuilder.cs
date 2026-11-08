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
        public const float BoardWidth = 2.0f;
        public const float BoardHeight = .45f;
        public const float BoardDepth = .06f;
        public const float BoardCenterY = -.25f;
        public const float ChainLength = .5f;
        public const float LabelFontSize = 44f;
        const float SwingHeight = BoardCenterY + BoardHeight * .5f + ChainLength;
        const float BoardInSwingY = BoardCenterY - SwingHeight;

        /// <summary>
        /// The origin is the menu slot. The board is 2.0 x 0.45 metres, centred 0.25m below it;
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
            var chain = Lit(directory + "/" + stem + "Chains.mat", new Color(.40f, .34f, .22f), .72f, .38f);

            var root = new GameObject("MenuSign");
            try
            {
                var sign = root.AddComponent<MenuSign>();
                var swing = Node("SwingPivot", root.transform, new Vector3(0f, SwingHeight, 0f));
                sign.SwingPivot = swing;

                // Cylinders use a native height of two metres and diameter of one metre.
                Primitive("ChainLeft", PrimitiveType.Cylinder, swing,
                    new Vector3(-.68f, -.25f, .012f), new Vector3(.018f, .25f, .018f), chain);
                Primitive("ChainRight", PrimitiveType.Cylinder, swing,
                    new Vector3(.68f, -.25f, .012f), new Vector3(.018f, .25f, .018f), chain);
                Primitive("ChainEyeletLeft", PrimitiveType.Sphere, swing,
                    new Vector3(-.68f, -.50f, .012f), Vector3.one * .055f, brass);
                Primitive("ChainEyeletRight", PrimitiveType.Sphere, swing,
                    new Vector3(.68f, -.50f, .012f), Vector3.one * .055f, brass);

                // The slightly larger rear plate presents a single continuous emissive rim.
                // The cream face covers its centre from the camera at negative Z.
                var rim = Primitive("BrassRim", PrimitiveType.Cube, swing,
                    new Vector3(0f, BoardInSwingY, .018f), new Vector3(BoardWidth + .07f, BoardHeight + .07f, .045f), brass);
                sign.Rim = rim.GetComponent<Renderer>();
                Primitive("CreamBoard", PrimitiveType.Cube, swing,
                    new Vector3(0f, BoardInSwingY, 0f), new Vector3(BoardWidth, BoardHeight, BoardDepth), cream, true);

                var labelObject = new GameObject("Label", typeof(RectTransform), typeof(TextMeshPro));
                labelObject.transform.SetParent(swing, false);
                labelObject.transform.localPosition = new Vector3(.025f, BoardInSwingY + .05f, -.052f);
                var label = labelObject.GetComponent<TextMeshPro>();
                label.font = font;
                label.text = "Обучение ещё раз";
                label.color = sign.LabelColor;
                label.fontSize = LabelFontSize;
                label.enableAutoSizing = true;
                label.fontSizeMin = 18f;
                label.fontSizeMax = LabelFontSize;
                label.enableWordWrapping = false;
                label.overflowMode = TextOverflowModes.Ellipsis;
                label.alignment = TextAlignmentOptions.Center;
                label.rectTransform.sizeDelta = new Vector2(BoardWidth - .16f, .30f);
                label.margin = new Vector4(.015f, 0f, .015f, 0f);
                var textRenderer = label.GetComponent<Renderer>();
                textRenderer.shadowCastingMode = ShadowCastingMode.Off;
                textRenderer.receiveShadows = false;
                sign.Label = label;

                var noteObject = new GameObject("Note", typeof(RectTransform), typeof(TextMeshPro));
                noteObject.transform.SetParent(swing, false);
                noteObject.transform.localPosition = new Vector3(.025f, BoardInSwingY - .155f, -.052f);
                var note = noteObject.GetComponent<TextMeshPro>();
                note.font = font;
                note.text = "Семь коротких шагов";
                note.color = sign.LabelColor * new Color(1f, 1f, 1f, .75f);
                note.fontSize = 18f;
                note.enableAutoSizing = false;
                note.enableWordWrapping = false;
                note.overflowMode = TextOverflowModes.Ellipsis;
                note.maxVisibleLines = 1;
                note.alignment = TextAlignmentOptions.Center;
                note.rectTransform.sizeDelta = new Vector2(BoardWidth - .20f, .09f);
                var noteRenderer = note.GetComponent<Renderer>();
                noteRenderer.shadowCastingMode = ShadowCastingMode.Off;
                noteRenderer.receiveShadows = false;
                sign.Note = note;

                var sprout = Node("Sprout", swing, new Vector3(.82f, BoardInSwingY + .225f, -.085f));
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

                sign.RobotAnchor = Node("RobotAnchor", root.transform, new Vector3(-1.35f, -.15f, -.20f));
                sign.GripPoint = Node("GripPoint", swing, new Vector3(-BoardWidth * .5f - .03f, BoardInSwingY, -.055f));

                label.ForceMeshUpdate(true, true);
                var labelBounds = label.textBounds;
                Debug.Log("[Rostok] MenuSign label metric: longest label bounds=" + labelBounds.size +
                    "m, chosen fontSize=" + label.fontSize + "; at camera distance9/FOV35, 1080px viewport, " +
                    "estimated glyph height=" + (labelBounds.size.y * 1080f / (18f * Mathf.Tan(17.5f * Mathf.Deg2Rad))) + "px.");

                var prefab = PrefabUtility.SaveAsPrefabAsset(root, outputPath, out bool success);
                if (!success || !prefab) throw new InvalidOperationException("Could not save sign prefab: " + outputPath);
                AssetDatabase.SaveAssets();
                Debug.Log("[Rostok] Built MenuSign: board=" + BoardWidth + "x" + BoardHeight +
                    "m, chains=" + ChainLength + "m; world-space Cyrillic TMP label: " + outputPath);
                return prefab.GetComponent<MenuSign>();
            }
            finally { Object.DestroyImmediate(root); }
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
