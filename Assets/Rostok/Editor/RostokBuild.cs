using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Rostok.Editor
{
    /// <summary>Project settings, importer policy and reproducible release builds.</summary>
    public static class RostokBuild
    {
        const string ArtRoot = "Assets/Rostok/Art/";
        const string AudioRoot = "Assets/Rostok/Resources/Audio/";
        static readonly string[] Scenes =
        {
            "Assets/Rostok/Scenes/MainMenu.unity",
            "Assets/Rostok/Scenes/Tutorial.unity"
        };

        [MenuItem("Rostok/Configure Project")]
        public static void ConfigureProject()
        {
            PlayerSettings.companyName = "Goida";
            PlayerSettings.productName = "Росток";
            PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.goida.rostok");
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, "com.goida.rostok");
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;

            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.bundleVersionCode = 1;
            PlayerSettings.Android.forceInternetPermission = false;
            PlayerSettings.Android.buildApkPerCpuArchitecture = false;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);

            // Unity has no public PlayerSettings API for Active Input Handling.
            var serializedPlayer = new SerializedObject(
                Unsupported.GetSerializedAssetInterfaceSingleton("PlayerSettings"));
            var inputHandling = serializedPlayer.FindProperty("activeInputHandler");
            if (inputHandling == null)
                throw new InvalidOperationException("PlayerSettings.activeInputHandler was not found.");
            inputHandling.intValue = 1; // Input System Package (New).
            serializedPlayer.ApplyModifiedPropertiesWithoutUndo();

            int selectedQuality = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.antiAliasing = 4;
                QualitySettings.pixelLightCount = 2;
                QualitySettings.shadowDistance = 25f;
                QualitySettings.shadowResolution = ShadowResolution.Medium;
                QualitySettings.shadows = ShadowQuality.All;
                QualitySettings.shadowCascades = 2;
                QualitySettings.vSyncCount = 0;
                QualitySettings.anisotropicFiltering = AnisotropicFiltering.Disable;
            }
            QualitySettings.SetQualityLevel(selectedQuality, false);

            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(ArtRoot + "UI/AppIcon.png");
            if (icon != null)
                PlayerSettings.SetIconsForTargetGroup(BuildTargetGroup.Unknown, new[] { icon });

            ConfigureImporters();
            AssetDatabase.SaveAssets();
            Debug.Log("ROSTOK_CONFIGURED: Unity 6.3; Linear; new Input System; Android API26+/ARM64/IL2CPP; landscape only.");
        }

        static void ConfigureImporters()
        {
            int audioCount = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { AudioRoot.TrimEnd('/') }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null) continue;
                bool music = path.StartsWith(AudioRoot + "Music/", StringComparison.Ordinal);
                var settings = importer.defaultSampleSettings;
                settings.loadType = music ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.quality = music ? 0.75f : 0.85f;
                settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
                settings.preloadAudioData = !music;
                importer.defaultSampleSettings = settings;
                importer.loadInBackground = music;
                importer.SaveAndReimport();
                audioCount++;
            }

            int textureCount = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { ArtRoot.TrimEnd('/') }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) continue;
                bool background = path.StartsWith(ArtRoot + "Backgrounds/", StringComparison.Ordinal);
                bool ui = path.StartsWith(ArtRoot + "UI/", StringComparison.Ordinal)
                    || path.StartsWith(ArtRoot + "Pickups/", StringComparison.Ordinal);
                if (!background && !ui) continue;
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
                importer.maxTextureSize = 2048;
                importer.mipmapEnabled = false;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.alphaSource = background ? TextureImporterAlphaSource.None : TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = !background;
                importer.textureCompression = background ? TextureImporterCompression.CompressedHQ : TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
                textureCount++;
            }
            Debug.Log($"ROSTOK_IMPORTERS: {audioCount} audio clips, {textureCount} standalone art textures configured.");
        }

        [MenuItem("Rostok/Build Linux")]
        public static void BuildLinux()
        {
            Build(BuildTarget.StandaloneLinux64, BuildTargetGroup.Standalone,
                "Builds/Linux/Rostok.x86_64", "Builds/Linux/build-report.json");
        }

        [MenuItem("Rostok/Build Android")]
        public static void BuildAndroid()
        {
            const string reportPath = "Builds/Android/build-report.json";
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
            {
                Unavailable(reportPath, "Android build support module is not installed.");
                return;
            }
            string sdk = FindAndroidSdk();
            if (string.IsNullOrEmpty(sdk))
            {
                Unavailable(reportPath, "Android SDK with an installed platform was not found in editor tools, EditorPrefs or ANDROID_SDK_ROOT/ANDROID_HOME.");
                return;
            }
            Debug.Log("ROSTOK_ANDROID_SDK: " + sdk);
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
            Build(BuildTarget.Android, BuildTargetGroup.Android,
                "Builds/Android/Rostok-0.1.0.apk", reportPath);
        }

        static string FindAndroidSdk()
        {
            string[] candidates =
            {
                EditorPrefs.GetString("AndroidSdkRoot", ""),
                Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT"),
                Environment.GetEnvironmentVariable("ANDROID_HOME"),
                Path.Combine(EditorApplication.applicationContentsPath, "PlaybackEngines/AndroidPlayer/SDK")
            };
            foreach (string candidate in candidates)
            {
                if (string.IsNullOrWhiteSpace(candidate)) continue;
                string platforms = Path.Combine(candidate, "platforms");
                if (Directory.Exists(platforms) && Directory.GetDirectories(platforms, "android-*").Length > 0)
                    return candidate;
            }
            return null;
        }

        static void Build(BuildTarget target, BuildTargetGroup group, string destination, string reportPath)
        {
            foreach (string scene in Scenes)
                if (!File.Exists(scene))
                    throw new BuildFailedException("Required generated scene is missing: " + scene);
            if (!BuildPipeline.IsBuildTargetSupported(group, target))
                throw new BuildFailedException("Build support module is missing for " + target);

            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            EditorUserBuildSettings.development = false;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = Scenes,
                locationPathName = destination,
                target = target,
                targetGroup = group,
                options = BuildOptions.None
            });
            var messages = new List<string>();
            foreach (var step in report.steps)
                foreach (var message in step.messages)
                    if (message.type == LogType.Error || message.type == LogType.Exception || message.type == LogType.Warning)
                        messages.Add(message.type + ": " + message.content);
            var summary = report.summary;
            WriteReport(reportPath, new BuildOutcome
            {
                result = summary.result.ToString(),
                platform = target.ToString(),
                output = summary.outputPath,
                totalErrors = summary.totalErrors,
                totalWarnings = summary.totalWarnings,
                totalBytes = summary.totalSize.ToString(),
                durationSeconds = summary.totalTime.TotalSeconds,
                messages = messages.ToArray()
            });
            Debug.Log($"ROSTOK_BUILD: {target} {summary.result}; errors={summary.totalErrors}; warnings={summary.totalWarnings}; bytes={summary.totalSize}; time={summary.totalTime}.");
            if (summary.result != BuildResult.Succeeded)
                throw new BuildFailedException("Rostok " + target + " build failed; see " + reportPath);
        }

        static void Unavailable(string reportPath, string reason)
        {
            WriteReport(reportPath, new BuildOutcome
            {
                result = "Unavailable",
                platform = BuildTarget.Android.ToString(),
                messages = new[] { reason }
            });
            Debug.LogWarning("ROSTOK_ANDROID_UNAVAILABLE: " + reason);
        }

        static void WriteReport(string path, BuildOutcome outcome)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonUtility.ToJson(outcome, true) + "\n");
        }

        [Serializable]
        sealed class BuildOutcome
        {
            public string result;
            public string platform;
            public string output;
            public uint totalErrors;
            public uint totalWarnings;
            public string totalBytes;
            public double durationSeconds;
            public string[] messages;
        }
    }
}
