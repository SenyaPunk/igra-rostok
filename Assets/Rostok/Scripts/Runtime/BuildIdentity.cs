using System;
using UnityEngine;

namespace Rostok.Runtime
{
    /// <summary>Build provenance is stamped by the editor before packaging each player.</summary>
    public static class BuildIdentity
    {
        [Serializable] sealed class Data { public string commit; }
        public static string VersionLabel
        {
            get
            {
                var asset = Resources.Load<TextAsset>("BuildInfo");
                var commit = asset ? JsonUtility.FromJson<Data>(asset.text)?.commit : null;
                return Application.version + " · " + (string.IsNullOrEmpty(commit) ? "editor" : commit);
            }
        }
    }
}
