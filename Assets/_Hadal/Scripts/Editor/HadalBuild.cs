#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Hadal.EditorTools
{
    /// <summary>Batchmode player builds (server/unity/unity.sh android).</summary>
    public static class HadalBuild
    {
        private const string IconFolder = "Assets/_Hadal/Art/Branding/";

        /// <summary>
        /// The launcher icon from art/logo/make_icon.py: the full square for legacy and round icons, background and
        /// foreground layers for Android's adaptive icon (the launcher crops and masks those itself).
        /// </summary>
        private static void ApplyIcons()
        {
            var full = AssetDatabase.LoadAssetAtPath<Texture2D>(IconFolder + "icon.png");
            var fg = AssetDatabase.LoadAssetAtPath<Texture2D>(IconFolder + "icon_fg.png");
            var bg = AssetDatabase.LoadAssetAtPath<Texture2D>(IconFolder + "icon_bg.png");
            if (full == null)
            {
                Debug.LogWarning("[HadalBuild] No icon at " + IconFolder + "icon.png; keeping the default.");
                return;
            }

            PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { full }, IconKind.Application);
            var android = UnityEditor.Build.NamedBuildTarget.Android;
            foreach (var kind in PlayerSettings.GetSupportedIconKinds(android))
            {
                var icons = PlayerSettings.GetPlatformIcons(android, kind);
                var adaptive = kind.ToString().IndexOf("Adaptive", StringComparison.OrdinalIgnoreCase) >= 0;
                foreach (var icon in icons)
                    icon.SetTextures(adaptive && fg != null && bg != null ? new[] { bg, fg } : new[] { full });
                PlayerSettings.SetPlatformIcons(android, kind, icons);
            }

            AssetDatabase.SaveAssets();
        }

        private const string ApplicationId = "com.cicibyte.hadal";
        private const string OutputDirectory = "artifacts/build";

        /// <summary>
        /// Development APK (ARM64, IL2CPP) signed with Unity's debug key: sideload-only, connects to the
        /// production gateway URL from GameConfig (wss://hadal-api.cicibyte.com/gateway).
        /// </summary>
        [MenuItem("Hadal/Build/Android (Development APK)")]
        public static void BuildAndroidDev()
        {
            PlayStoreBuild = false;
            Build(Path.Combine(OutputDirectory, "hadal-dev.apk"), appBundle: false, extraDefines: Array.Empty<string>());
        }

        /// <summary>True while <see cref="BuildAndroidPlay"/> runs: HadalAndroidManifest leaves the OTA updater out.</summary>
        public static bool PlayStoreBuild { get; private set; }

        /// <summary>
        /// Google Play build: an Android App Bundle signed with the upload key (Play App Signing re-signs it for
        /// devices), compiled with HADAL_PLAY_STORE so updates go through the store, and without the sideload OTA
        /// updater or the REQUEST_INSTALL_PACKAGES permission (Play policy). The key never sits in the repo:
        /// HADAL_KEYSTORE (path), HADAL_KEYSTORE_PASS, HADAL_KEY_ALIAS and HADAL_KEY_PASS come from unity.sh play.
        /// </summary>
        [MenuItem("Hadal/Build/Android (Google Play AAB)")]
        public static void BuildAndroidPlay()
        {
            var keystore = Environment.GetEnvironmentVariable("HADAL_KEYSTORE");
            if (string.IsNullOrWhiteSpace(keystore) || !File.Exists(keystore))
                throw new InvalidOperationException("HADAL_KEYSTORE must point at the upload keystore.");

            PlayerSettings.Android.useCustomKeystore = true;
            PlayerSettings.Android.keystoreName = keystore;
            PlayerSettings.Android.keystorePass = Environment.GetEnvironmentVariable("HADAL_KEYSTORE_PASS") ?? string.Empty;
            PlayerSettings.Android.keyaliasName = Environment.GetEnvironmentVariable("HADAL_KEY_ALIAS") ?? "upload";
            PlayerSettings.Android.keyaliasPass = Environment.GetEnvironmentVariable("HADAL_KEY_PASS") ?? PlayerSettings.Android.keystorePass;

            PlayStoreBuild = true;
            try
            {
                Build(Path.Combine(OutputDirectory, "hadal-play.aab"), appBundle: true, extraDefines: new[] { "HADAL_PLAY_STORE" });
            }
            finally
            {
                PlayStoreBuild = false;
                // Keep the passwords out of ProjectSettings.asset and the next sideload build on its own key.
                PlayerSettings.Android.useCustomKeystore = false;
                PlayerSettings.Android.keystorePass = PlayerSettings.Android.keyaliasPass = string.Empty;
                PlayerSettings.Android.keystoreName = PlayerSettings.Android.keyaliasName = string.Empty;
            }
        }

        /// <summary>
        /// Desktop players for playtesting (Mono, development build, windowed 540x1200 like a phone): Linux for the
        /// headless test box (Xvfb on DL380, unity.sh playtest), Windows for a PC. Development builds honour
        /// HADAL_GATEWAY_URL, HADAL_AUTH_PROFILE and HADAL_FRESH_ACCOUNT, so they can point at a test server.
        /// Not for distribution.
        /// </summary>
        [MenuItem("Hadal/Build/Linux (Playtest)")]
        public static void BuildLinuxPlaytest() =>
            BuildPlaytest(BuildTarget.StandaloneLinux64, Path.Combine(OutputDirectory, "linux", "hadal.x86_64"));

        [MenuItem("Hadal/Build/Windows (Playtest)")]
        public static void BuildWindowsPlaytest() =>
            BuildPlaytest(BuildTarget.StandaloneWindows64, Path.Combine(OutputDirectory, "win", "HADAL.exe"));

        private static void BuildPlaytest(BuildTarget target, string output)
        {
            var standalone = UnityEditor.Build.NamedBuildTarget.Standalone;
            // These are shared player settings: put them back afterwards so a later Android build (and the
            // committed ProjectSettings.asset) never inherits a windowed, run-in-background desktop setup.
            var saved = (PlayerSettings.GetScriptingBackend(standalone), PlayerSettings.fullScreenMode, PlayerSettings.defaultScreenWidth,
                PlayerSettings.defaultScreenHeight, PlayerSettings.resizableWindow, PlayerSettings.runInBackground);
            try
            {
                BuildPlaytestWith(target, output, standalone);
            }
            finally
            {
                PlayerSettings.SetScriptingBackend(standalone, saved.Item1);
                (PlayerSettings.fullScreenMode, PlayerSettings.defaultScreenWidth, PlayerSettings.defaultScreenHeight) = (saved.Item2, saved.Item3, saved.Item4);
                (PlayerSettings.resizableWindow, PlayerSettings.runInBackground) = (saved.Item5, saved.Item6);
                AssetDatabase.SaveAssets();
            }
        }

        private static void BuildPlaytestWith(BuildTarget target, string output, UnityEditor.Build.NamedBuildTarget standalone)
        {
            PlayerSettings.SetScriptingBackend(standalone, ScriptingImplementation.Mono2x);
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 540;
            PlayerSettings.defaultScreenHeight = 1200;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            PlayerSettings.productName = "HADAL";

            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = output,
                target = target,
                options = BuildOptions.Development
            });
            var summary = report.summary;
            Debug.Log($"[Hadal] {target} build {summary.result}: {output} ({summary.totalErrors} errors, {summary.totalTime:mm\\:ss})");
            if (summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException($"{target} build {summary.result}");
        }

        private static void Build(string output, bool appBundle, string[] extraDefines)
        {
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, ApplicationId);
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            // Google Play requires API 36 (Android 16) for new apps and updates since 31 Aug 2026. Set it explicitly:
            // "automatic" means the highest SDK the editor image ships, which silently changes with the image.
            PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)36;
            // IL2CPP + ARM64: current phones (e.g. Dimensity 8400 / Poco X7 Pro, Pixel 7+) have dropped
            // 32-bit support, Mono cannot target ARM64, and Google Play requires 64-bit anyway.
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            EditorUserBuildSettings.buildAppBundle = appBundle;

            // HADAL_VERSION=0.8.9 stamps the build; the in-app updater compares it with the manifest,
            // and Android only installs over an older versionCode. Builds before the move back to 0.x
            // (pre-release) were 1.8.x with codes up to 10808, so codes start at 1,000,000.
            var version = Environment.GetEnvironmentVariable("HADAL_VERSION");
            if (!string.IsNullOrWhiteSpace(version))
            {
                if (!Version.TryParse(version, out var parsed))
                    throw new InvalidOperationException($"HADAL_VERSION '{version}' is not a version like 1.2.0");
                PlayerSettings.bundleVersion = version;
                PlayerSettings.Android.bundleVersionCode = 1_000_000 + parsed.Major * 10000 + parsed.Minor * 100 + Math.Max(0, parsed.Build);
            }

            ApplyIcons();
            PlayerSettings.productName = "HADAL";

            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0)
                throw new InvalidOperationException("No scenes in build settings — run Hadal > Setup > Create Bootstrap Scene.");

            Directory.CreateDirectory(OutputDirectory);

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = output,
                target = BuildTarget.Android,
                extraScriptingDefines = extraDefines,
                // Player builds carry no "Development Build" stamp and run faster; HADAL_DEV=1 brings the
                // profiler/debug build back for investigation.
                options = Environment.GetEnvironmentVariable("HADAL_DEV") == "1" ? BuildOptions.Development : BuildOptions.None
            });

            var summary = report.summary;
            Debug.Log($"[Hadal] Android build {summary.result}: {output} ({summary.totalSize / (1024 * 1024)} MB, {summary.totalErrors} errors, {summary.totalTime:mm\\:ss})");

            // Non-zero exit for unity.sh when the build failed.
            if (summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException($"Android build {summary.result}");
        }
    }
}
#endif
