using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Rostok.Editor
{
    /// <summary>
    /// Gives regenerated Unity text assets stable local identifiers. Call only after saving
    /// and unloading the asset; reimport prefabs before creating instances of them.
    /// References to other assets (those with a GUID) are deliberately left untouched.
    /// </summary>
    public static class DeterministicUnityYaml
    {
        static readonly Regex Header = new Regex(
            @"^--- !u!(?<type>-?\d+) &(?<id>-?\d+)(?<suffix>[^\n]*)\n",
            RegexOptions.Multiline | RegexOptions.CultureInvariant);
        static readonly Regex Reference = new Regex(
            @"\{\s*fileID:\s*(?<id>-?\d+)(?<tail>[^{}\n]*)\}",
            RegexOptions.CultureInvariant);
        static readonly Regex Guid = new Regex(@"\bguid\s*:", RegexOptions.CultureInvariant);

        sealed class Document
        {
            public string Type, Suffix, Body, Hash;
            public long OldId, StableId;
            public readonly List<Incoming> Incoming = new List<Incoming>();
        }

        sealed class Incoming
        {
            public Document Source;
            public int Ordinal;
        }

        public static void Canonicalize(string assetPath)
        {
            string original = File.ReadAllText(assetPath);
            string yaml = original.Replace("\r\n", "\n").Replace('\r', '\n');
            var headers = Header.Matches(yaml);
            if (headers.Count == 0)
                throw new InvalidDataException("Expected a Unity YAML text asset: " + assetPath);

            var documents = new List<Document>(headers.Count);
            var byId = new Dictionary<long, Document>();
            for (int i = 0; i < headers.Count; i++)
            {
                var match = headers[i];
                int start = match.Index + match.Length;
                int end = i + 1 < headers.Count ? headers[i + 1].Index : yaml.Length;
                var document = new Document
                {
                    Type = match.Groups["type"].Value,
                    OldId = long.Parse(match.Groups["id"].Value, CultureInfo.InvariantCulture),
                    Suffix = match.Groups["suffix"].Value,
                    Body = yaml.Substring(start, end - start).TrimEnd('\n') + "\n"
                };
                if (document.OldId == 0 || byId.ContainsKey(document.OldId))
                    throw new InvalidDataException("Duplicate or zero YAML document ID in " + assetPath);
                documents.Add(document);
                byId.Add(document.OldId, document);
            }

            // Reference ordinal records list/field order, including SceneRoots and m_Children.
            // Incoming edges distinguish otherwise identical siblings without using random IDs.
            foreach (var document in documents)
            {
                int ordinal = 0;
                foreach (Match reference in Reference.Matches(document.Body))
                {
                    if (!TryLocal(reference, byId, out var target)) continue;
                    target.Incoming.Add(new Incoming { Source = document, Ordinal = ordinal++ });
                }
                document.Hash = Digest(document.Type + document.Suffix + "\n" +
                    ReplaceLocal(document.Body, byId, _ => "LOCAL"));
            }

            for (int iteration = 0; iteration < 12 && HasDuplicateHashes(documents); iteration++)
            {
                // Compute all hashes before updating any document, so traversal order is irrelevant.
                var next = documents.Select(document => Digest(
                    document.Type + document.Suffix + "\n" +
                    ReplaceLocal(document.Body, byId, target => "LOCAL:" + target.Hash) +
                    "\nINCOMING\n" + string.Join("\n", document.Incoming
                        .Select(edge => edge.Source.Hash + ":" + edge.Ordinal.ToString(CultureInfo.InvariantCulture))
                        .OrderBy(value => value, StringComparer.Ordinal)))).ToArray();
                for (int i = 0; i < documents.Count; i++) documents[i].Hash = next[i];
            }

            var ambiguous = documents.GroupBy(document => document.Hash)
                .FirstOrDefault(group => group.Count() > 1);
            if (ambiguous != null)
                throw new InvalidDataException("Cannot canonicalize " + assetPath +
                    ": structurally indistinguishable documents remain after 12 refinement rounds: " +
                    string.Join(", ", ambiguous.Select(document =>
                        "class " + document.Type + " (old ID " + document.OldId + ")")) +
                    ". Give generated objects distinct names or hierarchy/list positions; no file was changed.");

            var usedIds = new HashSet<long>();
            foreach (var document in documents)
            {
                // Use an explicit byte order rather than platform-dependent BitConverter behavior.
                ulong value = 0;
                for (int offset = 0; offset < 16; offset += 2)
                    value = (value << 8) | byte.Parse(document.Hash.Substring(offset, 2),
                        NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                document.StableId = (long)(value & 0x7fffffffffffffffUL);
                // Unity writes these scene-wide records with reserved, already stable IDs.
                if ((document.Type == "29" && document.OldId == 1) ||
                    (document.Type == "104" && document.OldId == 2) ||
                    (document.Type == "157" && document.OldId == 3) ||
                    (document.Type == "196" && document.OldId == 4) ||
                    (document.Type == "1660057539" && document.OldId == long.MaxValue))
                    document.StableId = document.OldId;
                if (document.StableId == 0 || !usedIds.Add(document.StableId))
                    throw new InvalidDataException("Stable YAML identifier collision in " + assetPath +
                        "; no file was changed.");
            }

            var result = new StringBuilder(yaml.Substring(0, headers[0].Index));
            foreach (var document in documents.OrderBy(document => document.StableId))
            {
                result.Append("--- !u!").Append(document.Type).Append(" &")
                    .Append(document.StableId.ToString(CultureInfo.InvariantCulture))
                    .Append(document.Suffix).Append('\n');
                result.Append(ReplaceLocal(document.Body, byId, target =>
                    target.StableId.ToString(CultureInfo.InvariantCulture)));
            }
            string canonical = result.ToString();
            if (!string.Equals(original, canonical, StringComparison.Ordinal))
                File.WriteAllText(assetPath, canonical, new UTF8Encoding(false));
            Debug.Log("[Rostok] Canonicalized " + documents.Count + " YAML documents: " + assetPath);
        }

        static bool HasDuplicateHashes(IEnumerable<Document> documents)
            => documents.GroupBy(document => document.Hash).Any(group => group.Count() > 1);

        static bool TryLocal(Match reference, Dictionary<long, Document> byId, out Document target)
        {
            target = null;
            return !Guid.IsMatch(reference.Groups["tail"].Value) &&
                long.TryParse(reference.Groups["id"].Value, NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out long id) && byId.TryGetValue(id, out target);
        }

        static string ReplaceLocal(string body, Dictionary<long, Document> byId, Func<Document, string> replacement)
            => Reference.Replace(body, match =>
            {
                if (!TryLocal(match, byId, out var target)) return match.Value;
                var id = match.Groups["id"];
                int offset = id.Index - match.Index;
                return match.Value.Substring(0, offset) + replacement(target) +
                    match.Value.Substring(offset + id.Length);
            });

        static string Digest(string value)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value)))
                    .Replace("-", "").ToLowerInvariant();
        }
    }
}
