using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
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
            FontEngine.InitializeFontEngine();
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
                var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(TMP_Text).Assembly);
                if (package == null)
                    throw new InvalidOperationException("TextMeshPro package not resolved. Add com.unity.ugui 2.0.0.");
                string archive = Path.Combine(package.resolvedPath, "Package Resources/TMP Essential Resources.unitypackage");
                if (!File.Exists(archive))
                    throw new FileNotFoundException("TMP Essential Resources archive was not found.", archive);
                ExtractUnityPackageSynchronously(archive);
            }
            if (TMP_Settings.LoadDefaultSettings() == null)
                throw new InvalidOperationException("TMP Essential Resources import did not produce Resources/TMP Settings.asset.");
            if (Shader.Find("TextMeshPro/Distance Field") == null && Shader.Find("TextMeshPro/Mobile/Distance Field") == null)
                throw new InvalidOperationException("TMP SDF shaders were not imported.");
        }

        sealed class PackageAsset
        {
            public byte[] Pathname;
            public byte[] Asset;
            public byte[] Meta;
        }

        // ImportPackage queues asynchronous work even during -executeMethod. Unity packages
        // are gzip/TAR containers; extracting their original GUID metadata makes the TMP
        // resources available synchronously and preserves the package's asset references.
        static void ExtractUnityPackageSynchronously(string archive)
        {
            var entries = new Dictionary<string, PackageAsset>(StringComparer.Ordinal);
            using (var file = File.OpenRead(archive))
            using (var gzip = new GZipStream(file, CompressionMode.Decompress))
            {
                byte[] header = new byte[512];
                while (ReadTarBlock(gzip, header))
                {
                    if (header.All(value => value == 0)) break;
                    string name = TarString(header, 0, 100);
                    string prefix = TarString(header, 345, 155);
                    if (prefix.Length > 0) name = prefix + "/" + name;
                    while (name.StartsWith("./", StringComparison.Ordinal)) name = name.Substring(2);
                    long size = TarOctal(header, 124, 12);
                    if (size < 0 || size > 128L * 1024 * 1024)
                        throw new InvalidDataException("Unexpected TMP package entry size: " + name);
                    byte[] data = new byte[(int)size];
                    ReadExactly(gzip, data, data.Length);
                    int padding = (int)((512 - size % 512) % 512);
                    if (padding > 0) ReadExactly(gzip, new byte[padding], padding);
                    if (header[156] != 0 && header[156] != (byte)'0') continue;
                    string[] parts = name.Split('/');
                    if (parts.Length != 2 || !Regex.IsMatch(parts[0], "^[0-9a-fA-F]{32}$")) continue;
                    if (parts[1] != "pathname" && parts[1] != "asset" && parts[1] != "asset.meta") continue;
                    if (!entries.TryGetValue(parts[0], out var entry))
                        entries.Add(parts[0], entry = new PackageAsset());
                    if (parts[1] == "pathname") entry.Pathname = data;
                    else if (parts[1] == "asset") entry.Asset = data;
                    else entry.Meta = data;
                }
            }

            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string assetsRoot = Path.GetFullPath(Application.dataPath);
            var writes = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
            var folders = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var pair in entries)
            {
                var entry = pair.Value;
                if (entry.Pathname == null || entry.Meta == null)
                    throw new InvalidDataException("Incomplete TMP package asset: " + pair.Key);
                string assetPath = Encoding.UTF8.GetString(entry.Pathname).TrimEnd('\0', '\r', '\n');
                if (!assetPath.StartsWith("Assets/", StringComparison.Ordinal) || assetPath.Contains("\\") ||
                    assetPath.Contains(":") || assetPath.Split('/').Any(part => part == ".." || part == "."))
                    throw new InvalidDataException("Unsafe TMP package pathname: " + assetPath);
                string target = Path.GetFullPath(Path.Combine(projectRoot, assetPath));
                if (!target.StartsWith(assetsRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                    throw new InvalidDataException("TMP package target escapes Assets: " + assetPath);
                RejectSymbolicLinks(target, assetsRoot);
                bool isFolder = Regex.IsMatch(Encoding.UTF8.GetString(entry.Meta), @"(?m)^folderAsset: yes\r?$");
                if (isFolder) folders.Add(target);
                else if (entry.Asset != null) writes.Add(target, entry.Asset);
                else throw new InvalidDataException("TMP package asset has no payload: " + assetPath);
                writes.Add(target + ".meta", entry.Meta);
            }
            if (writes.Count == 0) throw new InvalidDataException("TMP package contained no assets.");
            // Validate every conflict before writing anything. Existing custom resources
            // must never be silently replaced by the built-in package.
            foreach (var pair in writes)
            {
                RejectSymbolicLinks(pair.Key, assetsRoot);
                if (Directory.Exists(pair.Key) || (File.Exists(pair.Key) && !File.ReadAllBytes(pair.Key).SequenceEqual(pair.Value)))
                    throw new IOException("TMP package conflicts with an existing resource: " + pair.Key);
            }
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (string folder in folders) Directory.CreateDirectory(folder);
                foreach (var pair in writes)
                {
                    if (File.Exists(pair.Key)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(pair.Key));
                    File.WriteAllBytes(pair.Key, pair.Value);
                }
            }
            finally { AssetDatabase.StopAssetEditing(); }
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Debug.Log($"ROSTOK_TMP_ESSENTIALS: Synchronously extracted {entries.Count} assets from the installed Unity package.");
        }

        static void RejectSymbolicLinks(string target, string assetsRoot)
        {
            string current = target;
            while (current != null && current.StartsWith(assetsRoot, StringComparison.Ordinal))
            {
                if ((File.Exists(current) || Directory.Exists(current)) &&
                    (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("TMP package extraction refuses a symbolic link: " + current);
                if (current == assetsRoot) break;
                current = Path.GetDirectoryName(current);
            }
        }

        static string TarString(byte[] header, int offset, int length)
        {
            int count = 0;
            while (count < length && header[offset + count] != 0) count++;
            return Encoding.UTF8.GetString(header, offset, count);
        }

        static long TarOctal(byte[] header, int offset, int length)
        {
            long value = 0;
            foreach (char digit in TarString(header, offset, length).Trim())
            {
                if (digit < '0' || digit > '7') throw new InvalidDataException("Invalid TAR entry size.");
                value = checked(value * 8 + digit - '0');
            }
            return value;
        }

        static bool ReadTarBlock(Stream stream, byte[] buffer)
        {
            int first = stream.Read(buffer, 0, buffer.Length);
            if (first == 0) return false;
            int offset = first;
            while (offset < buffer.Length)
            {
                int read = stream.Read(buffer, offset, buffer.Length - offset);
                if (read == 0) throw new EndOfStreamException("Truncated TAR header.");
                offset += read;
            }
            return true;
        }

        static void ReadExactly(Stream stream, byte[] buffer, int length)
        {
            int offset = 0;
            while (offset < length)
            {
                int read = stream.Read(buffer, offset, length - offset);
                if (read == 0) throw new EndOfStreamException("Truncated TAR entry.");
                offset += read;
            }
        }

        static TMP_FontAsset PrepareFont(string sourceName, uint[] characters)
        {
            string path = Generated + sourceName + " SDF.asset";
            var asset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            bool created = asset == null;
            string sourcePath = FontRoot + sourceName + ".ttf";
            var source = AssetDatabase.LoadAssetAtPath<Font>(sourcePath);
            if (source == null) throw new FileNotFoundException("Required TTF is missing: " + sourceName);
            if (created)
            {
                asset = TMP_FontAsset.CreateFontAsset(source, 64, 8, GlyphRenderMode.SDFAA, 2048, 2048,
                    AtlasPopulationMode.Dynamic, true);
                if (asset == null) throw new InvalidOperationException("Could not create TMP font from " + sourceName);
                asset.name = sourceName + " Rostok Dynamic";
            }
            asset.isMultiAtlasTexturesEnabled = true;
            var serialized = new SerializedObject(asset);
            // TMP's population-mode setter replaces the serialized source Font with an
            // editor-only cache. That cache is null after restarting batchmode, so using
            // the setter again makes LoadFontFace fail before it checks existing glyphs.
            // Restore the durable font reference explicitly on every builder invocation.
            serialized.FindProperty("m_AtlasPopulationMode").intValue = (int)AtlasPopulationMode.Dynamic;
            serialized.FindProperty("m_SourceFontFile").objectReferenceValue = source;
            serialized.FindProperty("m_SourceFontFileGUID").stringValue = AssetDatabase.AssetPathToGUID(sourcePath);
            var sourceFilePath = serialized.FindProperty("m_SourceFontFilePath");
            if (sourceFilePath != null) sourceFilePath.stringValue = sourcePath;
            var clear = serialized.FindProperty("m_ClearDynamicDataOnBuild");
            if (clear != null) clear.boolValue = false;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            var loadResult = FontEngine.LoadFontFace(source, 64, 0);
            Debug.Log($"ROSTOK_FONT_FACE: {sourceName}; directLoad={loadResult}; source={source.name}; assetSource={(asset.sourceFontFile == null ? "null" : asset.sourceFontFile.name)}; pointSize={asset.faceInfo.pointSize}; sourcePath={sourcePath}.");
            var coverage = new HashSet<uint>(asset.characterTable.Select(character => character.unicode));
            uint[] toAdd = characters.Where(character => !coverage.Contains(character)).ToArray();
            if (toAdd.Length > 0)
            {
                bool added = asset.TryAddCharacters(toAdd, out uint[] unableToAdd, false);
                Debug.Log($"ROSTOK_FONT_ADD: {sourceName}; requested={toAdd.Length}; result={added}; returnedMissing={(unableToAdd == null ? 0 : unableToAdd.Length)}.");
            }
            // TryAddCharacters reports every requested codepoint when loading a font
            // face fails, including already-baked characters. Validate the actual
            // persisted character table, which is what the player renders.
            coverage = new HashSet<uint>(asset.characterTable.Select(character => character.unicode));
            uint[] missing = characters.Where(character => !coverage.Contains(character)).ToArray();
            var missingRussian = missing.Where(c => c >= 0x400 && c <= 0x45f).ToArray();
            if (missingRussian.Length > 0)
                throw new InvalidOperationException(sourceName + " lacks required Cyrillic in character table: " + Format(missingRussian));
            if (missing.Length > 0)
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
