using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Rostok.Editor
{
    /// <summary>Stamp provenance and package the canonical, offline asset credits.</summary>
    public sealed class RostokBuildData : IPreprocessBuildWithReport
    {
        public int callbackOrder => -1000;
        public void OnPreprocessBuild(BuildReport report) => Prepare();

        [Serializable] sealed class Identity { public string commit; }
        [Serializable] sealed class Credit { public string title, text; }
        [Serializable] sealed class Credits { public Credit[] documents; }

        public static void Prepare()
        {
            string project = Directory.GetParent(Application.dataPath).FullName;
            string commit;
            using (var git = Process.Start(new ProcessStartInfo("git", "rev-parse --short=8 HEAD")
            {
                WorkingDirectory = project,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            }))
            {
                commit = git.StandardOutput.ReadToEnd().Trim();
                if (!git.WaitForExit(5000) || git.ExitCode != 0 || commit.Length < 7)
                    throw new BuildFailedException("Cannot read the source commit for the build version.");
            }
            Directory.CreateDirectory("Assets/Rostok/Resources");
            const string info = "Assets/Rostok/Resources/BuildInfo.json";
            File.WriteAllText(info, JsonUtility.ToJson(new Identity { commit = commit }, true) + "\n");
            AssetDatabase.ImportAsset(info, ImportAssetOptions.ForceSynchronousImport);
            string[] files = { "README.md", "Audio-CREDITS.md", "Kenney-Interface-Sounds-LICENSE.txt", "Lora-OFL.txt", "Nunito-OFL.txt" };
            string[] titles = { "Модели, растения и графика", "Музыка и звуки • CC0", "Kenney • лицензия CC0", "Lora • SIL OFL 1.1", "Nunito • SIL OFL 1.1" };
            var documents = new Credit[files.Length];
            for (int i = 0; i < files.Length; i++)
                documents[i] = new Credit { title = titles[i], text = File.ReadAllText("Assets/Rostok/Credits/" + files[i]) };
            const string credits = "Assets/Rostok/Resources/BuildCredits.json";
            File.WriteAllText(credits, JsonUtility.ToJson(new Credits { documents = documents }, true) + "\n");
            AssetDatabase.ImportAsset(credits, ImportAssetOptions.ForceSynchronousImport);
            Debug.Log("ROSTOK_BUILD_VERSION: " + PlayerSettings.bundleVersion + " · " + commit);
        }
    }
}
