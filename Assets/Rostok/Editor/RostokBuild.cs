using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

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
            "Assets/Rostok/Scenes/Tutorial.unity",
            "Assets/Rostok/Scenes/Level.unity"
        };

        [MenuItem("Rostok/Configure Project")]
        public static void ConfigureProject()
        {
            PlayerSettings.companyName = "Goida";
            PlayerSettings.productName = "Росток";
            PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.goida.rostok");
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, "com.goida.rostok");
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
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel37; // Highest installed stable SDK, verified by APK manifest.
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.bundleVersionCode = 1;
            PlayerSettings.Android.forceInternetPermission = false;
            PlayerSettings.Android.buildApkPerCpuArchitecture = false;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            ConfigureMobile();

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
            RostokQualityBuild.Configure();

            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(ArtRoot + "UI/AppIcon.png");
            if (icon != null)
                PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);

            ConfigureImporters();
            AssetDatabase.SaveAssets();
            Debug.Log("ROSTOK_CONFIGURED: Unity 6.3; Linear; new Input System; Android API26+/ARM64/IL2CPP; landscape only.");
        }

        /// <summary>Shared, repeatable Android/iOS policy; does not recreate scenes or reimport art.</summary>
        [MenuItem("Rostok/Configure Mobile")]
        public static void ConfigureMobile()
        {
            ConfigureSplash();
            PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;

            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.goida.rostok");
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel37;
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.bundleVersionCode = 1;
            PlayerSettings.Android.optimizedFramePacing = true;
            PlayerSettings.Android.forceInternetPermission = false;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android,
                new[] { GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLES3 });

            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, "com.goida.rostok");
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.iOS, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetArchitecture(NamedBuildTarget.iOS, (int)AppleMobileArchitecture.ARM64);
            PlayerSettings.iOS.applicationDisplayName = "Росток";
            PlayerSettings.iOS.buildNumber = "1";
            PlayerSettings.iOS.sdkVersion = iOSSdkVersion.DeviceSDK;
            PlayerSettings.iOS.targetDevice = iOSTargetDevice.iPhoneAndiPad;
            // Unity 6.3's documented and installed-player minimum is iOS 15.0.
            PlayerSettings.iOS.targetOSVersionString = "15.0";
            PlayerSettings.iOS.cameraUsageDescription = "";
            PlayerSettings.iOS.microphoneUsageDescription = "";
            PlayerSettings.iOS.locationUsageDescription = "";
            PlayerSettings.iOS.requiresPersistentWiFi = false;
            PlayerSettings.iOS.requiresFullScreen = true; // Landscape-only iPad app.
            PlayerSettings.statusBarHidden = true;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.iOS, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.iOS, new[] { GraphicsDeviceType.Metal });

            // Unity 6.3 exposes this checkbox only through serialized PlayerSettings.
            var settings = new SerializedObject(Unsupported.GetSerializedAssetInterfaceSingleton("PlayerSettings"));
            var extraFrame = settings.FindProperty("iOSRenderExtraFrameOnPause");
            if (extraFrame == null) throw new InvalidOperationException("iOSRenderExtraFrameOnPause is unavailable.");
            extraFrame.boolValue = false;
            settings.ApplyModifiedPropertiesWithoutUndo();

            // Global icon and SplashScreen settings are shared by both mobile targets.
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(ArtRoot + "UI/AppIcon.png");
            if (icon != null) PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            AssetDatabase.SaveAssets();
            WriteMobileSettings();
        }

        // Shared PlayerSettings persist for Android, iOS and Standalone/Linux.
        static void ConfigureSplash()
        {
            PlayerSettings.SplashScreen.showUnityLogo = false;
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.SplashScreen.backgroundColor = new Color(238f / 255f, 242f / 255f, 226f / 255f);
        }

        [MenuItem("Rostok/Write Mobile Settings")]
        public static void WriteMobileSettings()
        {
            var settings = new SerializedObject(Unsupported.GetSerializedAssetInterfaceSingleton("PlayerSettings"));
            var snapshot = new MobileSettings
            {
                unity = Application.unityVersion,
                bundleVersion = PlayerSettings.bundleVersion,
                orientation = PlayerSettings.defaultInterfaceOrientation.ToString(),
                portrait = PlayerSettings.allowedAutorotateToPortrait,
                portraitUpsideDown = PlayerSettings.allowedAutorotateToPortraitUpsideDown,
                landscapeLeft = PlayerSettings.allowedAutorotateToLandscapeLeft,
                landscapeRight = PlayerSettings.allowedAutorotateToLandscapeRight,
                androidBundle = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android),
                androidBackend = PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android).ToString(),
                androidArchitecture = PlayerSettings.Android.targetArchitectures.ToString(),
                androidMinApi = (int)PlayerSettings.Android.minSdkVersion,
                androidTargetApi = (int)PlayerSettings.Android.targetSdkVersion,
                androidBuild = PlayerSettings.Android.bundleVersionCode,
                androidOptimizedFramePacing = PlayerSettings.Android.optimizedFramePacing,
                androidGraphics = Array.ConvertAll(PlayerSettings.GetGraphicsAPIs(BuildTarget.Android), api => api.ToString()),
                androidForceInternet = PlayerSettings.Android.forceInternetPermission,
                iosBundle = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.iOS),
                iosBackend = PlayerSettings.GetScriptingBackend(NamedBuildTarget.iOS).ToString(),
                iosArchitecture = PlayerSettings.GetArchitecture(NamedBuildTarget.iOS),
                iosBuild = PlayerSettings.iOS.buildNumber,
                iosTargetDevice = PlayerSettings.iOS.targetDevice.ToString(),
                iosMinimumVersion = PlayerSettings.iOS.targetOSVersionString,
                iosGraphics = Array.ConvertAll(PlayerSettings.GetGraphicsAPIs(BuildTarget.iOS), api => api.ToString()),
                iosCameraUsage = PlayerSettings.iOS.cameraUsageDescription,
                iosMicrophoneUsage = PlayerSettings.iOS.microphoneUsageDescription,
                iosLocationUsage = PlayerSettings.iOS.locationUsageDescription,
                iosPersistentWiFi = PlayerSettings.iOS.requiresPersistentWiFi,
                iosStatusBarHidden = PlayerSettings.statusBarHidden,
                iosRenderExtraFrameOnPause = settings.FindProperty("iOSRenderExtraFrameOnPause").boolValue,
                sharedIcon = AssetDatabase.GetAssetPath(PlayerSettings.GetIcons(NamedBuildTarget.Unknown, IconKind.Any)[0]),
                sharedUnitySplash = PlayerSettings.SplashScreen.show,
                sharedSplashBackground = PlayerSettings.SplashScreen.backgroundColor.ToString()
            };
            Directory.CreateDirectory("Builds");
            File.WriteAllText("Builds/mobile-settings.json", JsonUtility.ToJson(snapshot, true) + "\n");
            Debug.Log("ROSTOK_MOBILE_SETTINGS: " + JsonUtility.ToJson(snapshot));
        }

        [Serializable]
        sealed class MobileSettings
        {
            public string unity, bundleVersion, orientation;
            public bool portrait, portraitUpsideDown, landscapeLeft, landscapeRight;
            public string androidBundle, androidBackend, androidArchitecture;
            public int androidMinApi, androidTargetApi, androidBuild;
            public bool androidOptimizedFramePacing, androidForceInternet;
            public string[] androidGraphics;
            public string iosBundle, iosBackend, iosBuild, iosTargetDevice, iosMinimumVersion;
            public int iosArchitecture;
            public string[] iosGraphics;
            public string iosCameraUsage, iosMicrophoneUsage, iosLocationUsage;
            public bool iosPersistentWiFi, iosStatusBarHidden, iosRenderExtraFrameOnPause;
            public string sharedIcon, sharedSplashBackground;
            public bool sharedUnitySplash;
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
            ConfigureSplash();
            Build(BuildTarget.StandaloneLinux64, BuildTargetGroup.Standalone,
                "Builds/Linux/Rostok.x86_64", "Builds/Linux/build-report.json");
        }

        [MenuItem("Rostok/Build Linux Development Capture")]
        public static void BuildLinuxDevelopment()
        {
            Build(BuildTarget.StandaloneLinux64, BuildTargetGroup.Standalone,
                "Builds/LinuxDevelopment/Rostok.x86_64", "Builds/LinuxDevelopment/build-report.json",
                BuildOptions.Development);
        }

        [MenuItem("Rostok/Build Android")]
        public static void BuildAndroid()
        {
            ConfigureMobile();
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
            // Signing settings are scoped to this build; secrets never become project configuration.
            using (new AndroidSigning())
                Build(BuildTarget.Android, BuildTargetGroup.Android,
                    "Builds/Android/Rostok-0.1.0.apk", reportPath);
        }

        [MenuItem("Rostok/Build Android Development Performance")]
        public static void BuildAndroidDevelopment()
        {
            ConfigureMobile();
            RostokQualityBuild.Configure();
            PlayerSettings.enableFrameTimingStats = true;
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
            string identifier = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
            try
            {
                // A parallel release install must not replace the measured diagnostic app.
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.goida.rostok.perf");
                Build(BuildTarget.Android, BuildTargetGroup.Android,
                    "Builds/AndroidDevelopment/Rostok-perf.apk", "Builds/AndroidDevelopment/build-report.json",
                    BuildOptions.Development);
            }
            finally
            {
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, identifier);
                AssetDatabase.SaveAssets();
            }
        }

        [MenuItem("Rostok/Export iOS Xcode Project")]
        public static void BuildIOS()
        {
            ConfigureMobile();
            // On Linux this exports sources and Xcode metadata; Xcode performs native compilation on macOS.
            Build(BuildTarget.iOS, BuildTargetGroup.iOS, "Builds/iOS", "Builds/iOS/build-report.json");
        }

        sealed class AndroidSigning : IDisposable
        {
            readonly bool _custom = PlayerSettings.Android.useCustomKeystore;
            readonly string _path = PlayerSettings.Android.keystoreName;
            readonly string _storePassword = PlayerSettings.Android.keystorePass;
            readonly string _alias = PlayerSettings.Android.keyaliasName;
            readonly string _keyPassword = PlayerSettings.Android.keyaliasPass;

            public AndroidSigning()
            {
                string path = Environment.GetEnvironmentVariable("ROSTOK_ANDROID_KEYSTORE");
                string password = Environment.GetEnvironmentVariable("ROSTOK_ANDROID_STORE_PASSWORD");
                string alias = Environment.GetEnvironmentVariable("ROSTOK_ANDROID_KEY_ALIAS");
                string keyPassword = Environment.GetEnvironmentVariable("ROSTOK_ANDROID_KEY_PASSWORD");
                bool configured = !string.IsNullOrEmpty(path) || !string.IsNullOrEmpty(password)
                    || !string.IsNullOrEmpty(alias) || !string.IsNullOrEmpty(keyPassword);
                if (configured && (string.IsNullOrWhiteSpace(path) || string.IsNullOrEmpty(password)))
                    throw new BuildFailedException("Release signing requires ROSTOK_ANDROID_KEYSTORE and ROSTOK_ANDROID_STORE_PASSWORD.");
                if (configured && !File.Exists(path))
                    throw new BuildFailedException("Release signing keystore does not exist (ROSTOK_ANDROID_KEYSTORE).");
                PlayerSettings.Android.useCustomKeystore = configured;
                PlayerSettings.Android.keystoreName = configured ? Path.GetFullPath(path) : "";
                PlayerSettings.Android.keystorePass = configured ? password : "";
                PlayerSettings.Android.keyaliasName = configured ? (string.IsNullOrEmpty(alias) ? "rostok" : alias) : "";
                PlayerSettings.Android.keyaliasPass = configured ? (string.IsNullOrEmpty(keyPassword) ? password : keyPassword) : "";
                Debug.Log("ROSTOK_ANDROID_SIGNING: " + (configured ? "release" : "debug"));
            }

            public void Dispose()
            {
                PlayerSettings.Android.useCustomKeystore = _custom;
                PlayerSettings.Android.keystoreName = _path;
                PlayerSettings.Android.keystorePass = _storePassword;
                PlayerSettings.Android.keyaliasName = _alias;
                PlayerSettings.Android.keyaliasPass = _keyPassword;
                AssetDatabase.SaveAssets();
            }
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

        static void Build(BuildTarget target, BuildTargetGroup group, string destination, string reportPath,
            BuildOptions options = BuildOptions.None)
        {
            foreach (string scene in Scenes)
                if (!File.Exists(scene))
                    throw new BuildFailedException("Required generated scene is missing: " + scene);
            if (!BuildPipeline.IsBuildTargetSupported(group, target))
                throw new BuildFailedException("Build support module is missing for " + target);

            RostokBuildData.Prepare();
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            EditorUserBuildSettings.development = (options & BuildOptions.Development) != 0;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = Scenes,
                locationPathName = destination,
                target = target,
                targetGroup = group,
                options = options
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
            public int totalErrors;
            public int totalWarnings;
            public string totalBytes;
            public double durationSeconds;
            public string[] messages;
        }
    }
}
