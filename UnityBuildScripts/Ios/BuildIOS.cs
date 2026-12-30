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
    public static class IOSBuilder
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
            CommandLineArguments args = CommandLineArguments.Parse(Environment.GetCommandLineArgs());
            string outputPath = args.Get("-customBuildPath", "Builds/iOS");
            string buildNumber = args.Get("-customBuildNumber", "");
            string bundleVersion = args.Get("-customBundleVersion", "");
            string bundleIdentifier = args.Get("-customBundleIdentifier", "");
            string productName = args.Get("-customProductName", "");
            string appleTeamId = args.Get("-customAppleTeamId", "");
            string iosDeploymentTarget = args.Get("-customIosDeploymentTarget", "");
            string buildProfile = args.Get("-customBuildProfile", "").Trim();
            string metadataPath = args.Get("-customBuildMetadataPath", "");
            bool useBuildProfile = !string.IsNullOrWhiteSpace(buildProfile);

            Directory.CreateDirectory(outputPath);

            BuildReport report;
            if (useBuildProfile)
            {
#if UNITY_6000_0_OR_NEWER
                UnityBuildProfile profile = ResolveActiveBuildProfile(buildProfile, BuildTarget.iOS);
                ApplyPlayerSettings(bundleIdentifier, productName, bundleVersion, buildNumber, appleTeamId, iosDeploymentTarget);
                report = BuildWithProfile(profile, outputPath);
#else
                throw new InvalidOperationException("配置了 buildProfile，但当前 Unity 版本不支持 Build Profile，请使用 Unity 6000 及以上版本。");
#endif
            }
            else
            {
                if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.iOS, BuildTarget.iOS))
                {
                    throw new InvalidOperationException("切换到 iOS BuildTarget 失败，请确认当前 Unity 安装了 iOS Build Support。");
                }

                ApplyPlayerSettings(bundleIdentifier, productName, bundleVersion, buildNumber, appleTeamId, iosDeploymentTarget);

                string[] scenes = EditorBuildSettings.scenes
                    .Where(scene => scene.enabled)
                    .Select(scene => scene.path)
                    .ToArray();

                if (scenes.Length == 0)
                {
                    throw new InvalidOperationException("Build Settings 里没有启用任何 Scene。");
                }

                BuildPlayerOptions buildPlayerOptions = new BuildPlayerOptions
                {
                    scenes = scenes,
                    locationPathName = outputPath,
                    target = BuildTarget.iOS,
                    options = BuildOptions.None
                };

                report = BuildPipeline.BuildPlayer(buildPlayerOptions);
            }

            BuildSummary summary = report.summary;

            if (summary.result != BuildResult.Succeeded)
            {
                throw new InvalidOperationException($"Unity iOS 导出失败: {summary.result}, errors={summary.totalErrors}, warnings={summary.totalWarnings}");
            }

            string xcodeProjectPath = Path.Combine(outputPath, "Unity-iPhone.xcodeproj");
            if (!Directory.Exists(xcodeProjectPath))
            {
                throw new DirectoryNotFoundException($"BuildPipeline 返回成功，但没有找到 Xcode 工程: {xcodeProjectPath}");
            }

            Debug.Log($"Unity iOS 导出完成: {outputPath}, size={summary.totalSize} bytes");
            WriteBuildMetadata(metadataPath);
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

        private static BuildReport BuildWithProfile(UnityBuildProfile profile, string outputPath)
        {
            var profileScenes = profile.GetScenesForBuild();
            if (profileScenes == null || !profileScenes.Any())
            {
                throw new InvalidOperationException($"Build Profile 中没有可构建的场景: {AssetDatabase.GetAssetPath(profile)}");
            }

            Debug.Log($"Unity iOS 使用 Build Profile 构建: {AssetDatabase.GetAssetPath(profile)}, scenes={profileScenes.Count()}");
            return BuildPipeline.BuildPlayer(new BuildPlayerWithProfileOptions
            {
                buildProfile = profile,
                locationPathName = outputPath,
                options = BuildOptions.None
            });
        }
#endif

        private static void ApplyPlayerSettings(
            string bundleIdentifier,
            string productName,
            string bundleVersion,
            string buildNumber,
            string appleTeamId,
            string iosDeploymentTarget)
        {
            if (!string.IsNullOrWhiteSpace(bundleIdentifier))
            {
                PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.iOS, bundleIdentifier);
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
                PlayerSettings.iOS.buildNumber = buildNumber;
            }

            if (!string.IsNullOrWhiteSpace(appleTeamId))
            {
                PlayerSettings.iOS.appleDeveloperTeamID = appleTeamId;
                PlayerSettings.iOS.appleEnableAutomaticSigning = true;
            }

            if (!string.IsNullOrWhiteSpace(iosDeploymentTarget))
            {
                PlayerSettings.iOS.targetOSVersionString = iosDeploymentTarget;
            }
        }

        private static void WriteBuildMetadata(string metadataPath)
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
                buildNumber = PlayerSettings.iOS.buildNumber,
                bundleIdentifier = PlayerSettings.GetApplicationIdentifier(BuildTargetGroup.iOS),
                productName = PlayerSettings.productName,
                iosDeploymentTarget = PlayerSettings.iOS.targetOSVersionString
            };

            File.WriteAllText(metadataPath, JsonUtility.ToJson(metadata, true));
            Debug.Log($"Unity iOS 构建元数据已写出: {metadataPath}");
        }

        [Serializable]
        private sealed class BuildMetadata
        {
            public string bundleVersion;
            public string buildNumber;
            public string bundleIdentifier;
            public string productName;
            public string iosDeploymentTarget;
        }
    }

    internal sealed class CommandLineArguments
    {
        private readonly Dictionary<string, string> _values;

        private CommandLineArguments(Dictionary<string, string> values)
        {
            _values = values;
        }

        public static CommandLineArguments Parse(string[] args)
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

            return new CommandLineArguments(values);
        }

        public string Get(string key, string fallback)
        {
            return _values.TryGetValue(key, out string value) ? value : fallback;
        }
    }
}
#endif
