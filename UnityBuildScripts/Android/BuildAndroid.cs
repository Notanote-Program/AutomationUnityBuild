#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
#if UNITY_6000_0_OR_NEWER
using UnityBuildProfile = UnityEditor.Build.Profile.BuildProfile;
#endif

namespace BuildAutomation
{
    public static class AndroidBuilder
    {
        public static void Build()
        {
            try
            {
                BuildInternal();
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                EditorApplication.Exit(1);
            }
        }

        private static void BuildInternal()
        {
            AndroidCommandLineArguments args = AndroidCommandLineArguments.Parse(Environment.GetCommandLineArgs());
            string buildFormat = args.Get("-customAndroidBuildFormat", "aab").Trim().ToLowerInvariant();
            string apkPath = args.Get("-customApkPath", "Builds/Android/game.apk");
            string aabPath = args.Get("-customAabPath", "Builds/Android/game.aab");
            string buildNumber = args.Get("-customBuildNumber", "");
            string bundleVersion = args.Get("-customBundleVersion", "");
            string bundleIdentifier = args.Get("-customBundleIdentifier", "");
            string productName = args.Get("-customProductName", "");
            string minSdkVersion = args.Get("-customAndroidMinSdkVersion", "");
            string targetSdkVersion = args.Get("-customAndroidTargetSdkVersion", "");
            string keystoreName = args.Get("-customAndroidKeystoreName", "");
            string keystorePass = args.Get("-customAndroidKeystorePass", "");
            string keyaliasName = args.Get("-customAndroidKeyaliasName", "");
            string keyaliasPass = args.Get("-customAndroidKeyaliasPass", "");
            string buildProfile = args.Get("-customBuildProfile", "").Trim();
            string metadataPath = args.Get("-customBuildMetadataPath", "");
            bool useBuildProfile = !string.IsNullOrWhiteSpace(buildProfile);

            if (!useBuildProfile)
            {
                if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
                {
                    throw new InvalidOperationException("切换到 Android BuildTarget 失败，请确认当前 Unity 安装了 Android Build Support。");
                }
            }

#if UNITY_6000_0_OR_NEWER
            if (useBuildProfile)
            {
                ResolveActiveBuildProfile(buildProfile, BuildTarget.Android);
            }
#else
            if (useBuildProfile)
            {
                throw new InvalidOperationException("配置了 buildProfile，但当前 Unity 版本不支持 Build Profile，请使用 Unity 6000 及以上版本。");
            }
#endif

            ApplyPlayerSettings(
                bundleIdentifier,
                productName,
                bundleVersion,
                buildNumber,
                minSdkVersion,
                targetSdkVersion,
                keystoreName,
                keystorePass,
                keyaliasName,
                keyaliasPass);

            string[] scenes = Array.Empty<string>();
            if (!useBuildProfile)
            {
                scenes = EditorBuildSettings.scenes
                    .Where(scene => scene.enabled)
                    .Select(scene => scene.path)
                    .ToArray();

                if (scenes.Length == 0)
                {
                    throw new InvalidOperationException("Build Settings 里没有启用任何 Scene。");
                }
            }

            string builtApkPath = "";
            string builtAabPath = "";
            if (buildFormat == "apk" || buildFormat == "both")
            {
                builtApkPath = BuildArtifact(scenes, apkPath, buildAppBundle: false, buildProfile);
            }

            if (buildFormat == "aab" || buildFormat == "both")
            {
                builtAabPath = BuildArtifact(scenes, aabPath, buildAppBundle: true, buildProfile);
            }

            if (string.IsNullOrWhiteSpace(builtApkPath) && string.IsNullOrWhiteSpace(builtAabPath))
            {
                throw new InvalidOperationException("customAndroidBuildFormat 必须是 apk、aab 或 both。");
            }

            WriteBuildMetadata(metadataPath, builtApkPath, builtAabPath);
        }

#if UNITY_6000_0_OR_NEWER
        private static UnityBuildProfile ResolveActiveBuildProfile(string buildProfilePath, BuildTarget expectedTarget)
        {
            string normalizedPath = NormalizeAssetPath(buildProfilePath);
            UnityBuildProfile profile = UnityBuildProfile.GetActiveBuildProfile();
            if (profile == null)
            {
                throw new InvalidOperationException(
                    $"-customBuildProfile 指定了 {normalizedPath}，但当前没有激活任何 Build Profile。" +
                    $"请确认启动 Unity 时传入了 -activeBuildProfile \"{normalizedPath}\"，且构建目标为 {expectedTarget}。");
            }

            string activePath = NormalizeAssetPath(AssetDatabase.GetAssetPath(profile));
            if (!string.Equals(activePath, normalizedPath, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"当前激活的 Build Profile 是 {activePath}，与 -customBuildProfile 指定的 {normalizedPath} 不一致。");
            }

            if (EditorUserBuildSettings.activeBuildTarget != expectedTarget)
            {
                throw new InvalidOperationException(
                    $"Build Profile {activePath} 的目标平台是 {EditorUserBuildSettings.activeBuildTarget}，不是期望的 {expectedTarget}。");
            }

            return profile;
        }

        private static string NormalizeAssetPath(string path)
        {
            return (path ?? "").Trim().Replace('\\', '/');
        }
#endif

        private static string BuildArtifact(string[] scenes, string outputPath, bool buildAppBundle, string buildProfile)
        {
            string directory = Path.GetDirectoryName(outputPath) ?? "";
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            EditorUserBuildSettings.buildAppBundle = buildAppBundle;

            BuildReport report;
            if (!string.IsNullOrWhiteSpace(buildProfile))
            {
#if UNITY_6000_0_OR_NEWER
                UnityBuildProfile profile = ResolveActiveBuildProfile(buildProfile, BuildTarget.Android);
                var profileScenes = profile.GetScenesForBuild();
                if (profileScenes == null || !profileScenes.Any())
                {
                    throw new InvalidOperationException($"Build Profile 中没有可构建的场景: {AssetDatabase.GetAssetPath(profile)}");
                }

                Debug.Log($"Unity Android 使用 Build Profile 构建: {AssetDatabase.GetAssetPath(profile)}, appBundle={buildAppBundle}, scenes={profileScenes.Count()}");
                report = BuildPipeline.BuildPlayer(new BuildPlayerWithProfileOptions
                {
                    buildProfile = profile,
                    locationPathName = outputPath,
                    options = BuildOptions.None
                });
#else
                throw new InvalidOperationException("配置了 buildProfile，但当前 Unity 版本不支持 Build Profile，请使用 Unity 6000 及以上版本。");
#endif
            }
            else
            {
                BuildPlayerOptions buildPlayerOptions = new BuildPlayerOptions
                {
                    scenes = scenes,
                    locationPathName = outputPath,
                    target = BuildTarget.Android,
                    options = BuildOptions.None
                };

                report = BuildPipeline.BuildPlayer(buildPlayerOptions);
            }

            BuildSummary summary = report.summary;
            if (summary.result != BuildResult.Succeeded)
            {
                throw new InvalidOperationException($"Unity Android 构建失败: {summary.result}, errors={summary.totalErrors}, warnings={summary.totalWarnings}");
            }

            if (!File.Exists(outputPath))
            {
                throw new FileNotFoundException($"BuildPipeline 返回成功，但没有找到 Android 产物: {outputPath}");
            }

            Debug.Log($"Unity Android 构建完成: {outputPath}, size={summary.totalSize} bytes");
            return outputPath;
        }

        private static void ApplyPlayerSettings(
            string bundleIdentifier,
            string productName,
            string bundleVersion,
            string buildNumber,
            string minSdkVersion,
            string targetSdkVersion,
            string keystoreName,
            string keystorePass,
            string keyaliasName,
            string keyaliasPass)
        {
            if (!string.IsNullOrWhiteSpace(bundleIdentifier))
            {
                PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, bundleIdentifier);
            }

            if (!string.IsNullOrWhiteSpace(productName))
            {
                PlayerSettings.productName = productName;
            }

            if (!string.IsNullOrWhiteSpace(bundleVersion))
            {
                PlayerSettings.bundleVersion = bundleVersion;
            }

            if (!string.IsNullOrWhiteSpace(buildNumber))
            {
                if (!int.TryParse(buildNumber, out int versionCode) || versionCode <= 0)
                {
                    throw new InvalidOperationException("Android Version Code 必须是大于 0 的整数。");
                }

                PlayerSettings.Android.bundleVersionCode = versionCode;
            }

            if (int.TryParse(minSdkVersion, out int minSdk))
            {
                PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)minSdk;
            }

            if (int.TryParse(targetSdkVersion, out int targetSdk))
            {
                PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)targetSdk;
            }

            bool hasSigningArgument =
                !string.IsNullOrWhiteSpace(keystoreName) ||
                !string.IsNullOrWhiteSpace(keystorePass) ||
                !string.IsNullOrWhiteSpace(keyaliasName) ||
                !string.IsNullOrWhiteSpace(keyaliasPass);

            if (!string.IsNullOrWhiteSpace(keystoreName))
            {
                PlayerSettings.Android.useCustomKeystore = true;
                PlayerSettings.Android.keystoreName = keystoreName;
            }

            if (!string.IsNullOrWhiteSpace(keyaliasName))
            {
                PlayerSettings.Android.keyaliasName = keyaliasName;
            }

            if (!string.IsNullOrWhiteSpace(keystorePass))
            {
                PlayerSettings.Android.keystorePass = keystorePass;
            }

            if (!string.IsNullOrWhiteSpace(keyaliasPass))
            {
                PlayerSettings.Android.keyaliasPass = keyaliasPass;
            }
            else if (!string.IsNullOrWhiteSpace(keystorePass))
            {
                PlayerSettings.Android.keyaliasPass = keystorePass;
            }

            if (hasSigningArgument)
            {
                ValidateAndroidSigningSettings();
            }
        }

        private static void ValidateAndroidSigningSettings()
        {
            if (!PlayerSettings.Android.useCustomKeystore)
            {
                throw new InvalidOperationException("检测到 Android 签名参数，但 Unity 项目未启用 Custom Keystore。请填写 androidKeystoreName，或先在 Unity Player Settings 中配置自定义 keystore。");
            }

            if (string.IsNullOrWhiteSpace(PlayerSettings.Android.keystoreName))
            {
                throw new InvalidOperationException("Android 签名缺少 keystore 路径。请填写 androidKeystoreName，或确认 Unity Player Settings 已保存 keystore。");
            }

            if (string.IsNullOrWhiteSpace(PlayerSettings.Android.keystorePass))
            {
                throw new InvalidOperationException("Android 签名缺少 keystore 密码。请填写 androidKeystorePass。");
            }

            if (string.IsNullOrWhiteSpace(PlayerSettings.Android.keyaliasName))
            {
                throw new InvalidOperationException("Android 签名缺少 Key Alias。请填写 androidKeyaliasName，或确认 Unity Player Settings 已保存 alias。");
            }

            if (string.IsNullOrWhiteSpace(PlayerSettings.Android.keyaliasPass))
            {
                throw new InvalidOperationException("Android 签名缺少 Key Alias 密码。请填写 androidKeyaliasPass；如果和 keystore 密码一致，可以和 androidKeystorePass 填同一个值。");
            }
        }

        private static void WriteBuildMetadata(string metadataPath, string apkPath, string aabPath)
        {
            if (string.IsNullOrWhiteSpace(metadataPath))
            {
                return;
            }

            string directory = Path.GetDirectoryName(metadataPath) ?? "";
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var metadata = new BuildMetadata
            {
                bundleVersion = PlayerSettings.bundleVersion,
                buildNumber = PlayerSettings.Android.bundleVersionCode.ToString(),
                bundleIdentifier = PlayerSettings.GetApplicationIdentifier(BuildTargetGroup.Android),
                productName = PlayerSettings.productName,
                androidMinSdkVersion = ((int)PlayerSettings.Android.minSdkVersion).ToString(),
                androidTargetSdkVersion = ((int)PlayerSettings.Android.targetSdkVersion).ToString(),
                apkPath = apkPath,
                aabPath = aabPath
            };

            File.WriteAllText(metadataPath, JsonUtility.ToJson(metadata, true));
            Debug.Log($"Unity Android 构建元数据已写出: {metadataPath}");
        }

        [Serializable]
        private sealed class BuildMetadata
        {
            public string bundleVersion;
            public string buildNumber;
            public string bundleIdentifier;
            public string productName;
            public string androidMinSdkVersion;
            public string androidTargetSdkVersion;
            public string apkPath;
            public string aabPath;
        }
    }

    internal sealed class AndroidCommandLineArguments
    {
        private readonly Dictionary<string, string> _values;

        private AndroidCommandLineArguments(Dictionary<string, string> values)
        {
            _values = values;
        }

        public static AndroidCommandLineArguments Parse(string[] args)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < args.Length; i++)
            {
                string key = args[i];
                if (!key.StartsWith("-", StringComparison.Ordinal))
                {
                    continue;
                }

                if (i + 1 < args.Length && !args[i + 1].StartsWith("-", StringComparison.Ordinal))
                {
                    values[key] = args[i + 1];
                    i++;
                }
                else
                {
                    values[key] = "true";
                }
            }

            return new AndroidCommandLineArguments(values);
        }

        public string Get(string key, string fallback)
        {
            return _values.TryGetValue(key, out string value) ? value : fallback;
        }
    }
}
#endif
