using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace Rostok.Editor
{
    /// <summary>Creates persistent Dynamic SDF fonts with authored Russian text prewarmed.</summary>
    public static class RostokFontSetup
    {
        const string FontRoot = "Assets/Rostok/Fonts/";
        const string Generated = FontRoot;

        public static TMP_FontAsset ConfigureFonts()
        {
            ImportEssentials();
            Directory.CreateDirectory(Generated);
            AssetDatabase.Refresh();
            uint[] characters = GatherCharacters();
            var body = PrepareFont("Nunito-Regular", characters);
            var signs = PrepareFont("Lora-SemiBold", characters);
            signs.fallbackFontAssetTable = new List<TMP_FontAsset> { body };

            var settings = TMP_Settings.instance;
            var serialized = new SerializedObject(settings);
            serialized.FindProperty("m_defaultFontAsset").objectReferenceValue = signs;
            var fallbacks = serialized.FindProperty("m_fallbackFontAssets");
            fallbacks.arraySize = 1;
            fallbacks.GetArrayElementAtIndex(0).objectReferenceValue = body;
            var clearOnBuild = serialized.FindProperty("m_ClearDynamicDataOnBuild");
            if (clearOnBuild != null) clearOnBuild.boolValue = false;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(signs);
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            Debug.Log($"ROSTOK_FONTS: Dynamic Lora SemiBold + Nunito Regular; {characters.Length} requested codepoints; Cyrillic verified; prewarmed atlases saved.");
            return signs;
        }

        static void ImportEssentials()
        {
            // Read Resources directly first, avoiding TMP's missing-settings importer window.
            if (Resources.Load<TMP_Settings>("TMP Settings") == null)
            {
                var package = PackageInfo.FindForAssembly(typeof(TMP_Text).Assembly);
                if (package == null)
                    throw new InvalidOperationException("TextMeshPro package not resolved. Add com.unity.ugui 2.0.0.");
                string archive = Path.Combine(package.resolvedPath, "Package Resources/TMP Essential Resources.unitypackage");
                if (!File.Exists(archive))
                    throw new FileNotFoundException("TMP Essential Resources archive was not found.", archive);
                AssetDatabase.ImportPackage(archive, false);
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            }
            if (TMP_Settings.LoadDefaultSettings() == null)
                throw new InvalidOperationException("TMP Essential Resources import did not produce Resources/TMP Settings.asset.");
            if (Shader.Find("TextMeshPro/Distance Field") == null && Shader.Find("TextMeshPro/Mobile/Distance Field") == null)
                throw new InvalidOperationException("TMP SDF shaders were not imported.");
        }

        static TMP_FontAsset PrepareFont(string sourceName, uint[] characters)
        {
            string path = Generated + sourceName + " SDF.asset";
            var asset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            bool created = asset == null;
            if (created)
            {
                var source = AssetDatabase.LoadAssetAtPath<Font>(FontRoot + sourceName + ".ttf");
                if (source == null) throw new FileNotFoundException("Required TTF is missing: " + sourceName);
                asset = TMP_FontAsset.CreateFontAsset(source, 64, 8, GlyphRenderMode.SDFAA, 2048, 2048,
                    AtlasPopulationMode.Dynamic, true);
                if (asset == null) throw new InvalidOperationException("Could not create TMP font from " + sourceName);
                asset.name = sourceName + " Rostok Dynamic";
            }
            asset.atlasPopulationMode = AtlasPopulationMode.Dynamic;
            asset.isMultiAtlasTexturesEnabled = true;
            var serialized = new SerializedObject(asset);
            var clear = serialized.FindProperty("m_ClearDynamicDataOnBuild");
            if (clear != null) clear.boolValue = false;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            asset.TryAddCharacters(characters, out uint[] missing, false);
            var missingRussian = (missing ?? Array.Empty<uint>()).Where(c => c >= 0x400 && c <= 0x45f).ToArray();
            if (missingRussian.Length > 0)
                throw new InvalidOperationException(sourceName + " lacks required Cyrillic: " + Format(missingRussian));
            if (missing != null && missing.Length > 0)
                Debug.Log("ROSTOK_FONT_OPTIONAL_MISSING: " + sourceName + " " + Format(missing));

            if (created) AssetDatabase.CreateAsset(asset, path);
            if (!AssetDatabase.Contains(asset.material)) AssetDatabase.AddObjectToAsset(asset.material, asset);
            foreach (var atlas in asset.atlasTextures)
            {
                if (atlas == null) continue;
                if (!AssetDatabase.Contains(atlas)) AssetDatabase.AddObjectToAsset(atlas, asset);
                EditorUtility.SetDirty(atlas);
            }
            EditorUtility.SetDirty(asset.material);
            EditorUtility.SetDirty(asset);
            Debug.Log($"ROSTOK_FONT: {sourceName}; glyphs={asset.glyphTable.Count}; atlases={asset.atlasTextureCount}; mode={asset.atlasPopulationMode}.");
            return asset;
        }

        static string Format(IEnumerable<uint> values) => string.Join(",", values.Select(c => "U+" + c.ToString("X4")));

        static uint[] GatherCharacters()
        {
            var chars = new SortedSet<uint>();
            for (uint c = 0x20; c <= 0x7e; c++) chars.Add(c);
            // Modern Russian plus the entire supported Cyrillic basic block, including Ё/ё.
            for (uint c = 0x400; c <= 0x45f; c++) chars.Add(c);
            Add(chars, " «»–—‘’“”•…№−×≈%°");
            foreach (string file in Directory.GetFiles("Assets/Rostok/Scripts", "*.cs", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.Ordinal))
            {
                string source = File.ReadAllText(file, Encoding.UTF8);
                foreach (Match match in Regex.Matches(source, "@?\\\"(?:\\\"\\\"|\\\\.|[^\\\"\\\\])*\\\""))
                {
                    string value = match.Value;
                    if (value.StartsWith("@\"", StringComparison.Ordinal))
                        value = value.Substring(2, value.Length - 3).Replace("\"\"", "\"");
                    else
                    {
                        value = value.Substring(1, value.Length - 2);
                        try { value = Regex.Unescape(value); } catch (ArgumentException) { }
                    }
                    Add(chars, value);
                }
            }
            return chars.ToArray();
        }

        static void Add(SortedSet<uint> chars, string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                if (char.IsControl(text, i)) continue;
                uint value = (uint)char.ConvertToUtf32(text, i);
                if (char.IsHighSurrogate(text[i])) i++;
                chars.Add(value);
            }
        }
    }
}
