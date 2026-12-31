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
    /// <summary>
    /// Steam 版（Windows Standalone 64 位）构建脚本。
    /// 输出到 -customSteamExecutablePath 指定的 .exe 路径（Steam 内容目录 = 该 exe 所在目录）。
    /// </summary>
    public static class SteamBuilder
    {
        private const BuildTarget Target = BuildTarget.StandaloneWindows64;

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
            SteamCommandLineArguments args = SteamCommandLineArguments.Parse(Environment.GetCommandLineArgs());
            string executablePath = args.Get("-customSteamExecutablePath", "Builds/Steam/Game.exe");
            string buildNumber = args.Get("-customBuildNumber", "");
            string bundleVersion = args.Get("-customBundleVersion", "");
            string bundleIdentifier = args.Get("-customBundleIdentifier", "");
            string productName = args.Get("-customProductName", "");
            string buildProfile = args.Get("-customBuildProfile", "").Trim();
            string metadataPath = args.Get("-customBuildMetadataPath", "");
            bool useBuildProfile = !string.IsNullOrWhiteSpace(buildProfile);

            if (string.IsNullOrWhiteSpace(executablePath))
            {
                throw new InvalidOperationException("-customSteamExecutablePath 不能为空。");
            }

            string outputDirectory = Path.GetDirectoryName(Path.GetFullPath(executablePath)) ?? "";
            if (!string.IsNullOrWhiteSpace(outputDirectory))
            {
                Directory.CreateDirectory(outputDirectory);
            }

            BuildReport report;
            if (useBuildProfile)
            {
#if UNITY_6000_0_OR_NEWER
                UnityBuildProfile profile = ResolveActiveBuildProfile(buildProfile, Target);
                ApplyPlayerSettings(bundleIdentifier, productName, bundleVersion, buildNumber);
                deleteExistingOutput(outputDirectory, executablePath);
                report = BuildWithProfile(profile, executablePath);
#else
                throw new InvalidOperationException("配置了 buildProfile，但当前 Unity 版本不支持 Build Profile，请使用 Unity 6000 及以上版本。");
#endif
            }
            else
            {
                if (EditorUserBuildSettings.activeBuildTarget != Target)
                {
                    if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, Target))
                    {
                        throw new InvalidOperationException(
                            "切换到 StandaloneWindows64 BuildTarget 失败，请确认当前 Unity 安装了 Windows Build Support 模块。");
                    }
                }

                ApplyPlayerSettings(bundleIdentifier, productName, bundleVersion, buildNumber);

                string[] scenes = EditorBuildSettings.scenes
                    .Where(scene => scene.enabled)
                    .Select(scene => scene.path)
                    .ToArray();

                if (scenes.Length == 0)
                {
                    throw new InvalidOperationException("Build Settings 里没有启用任何 Scene。");
                }

                deleteExistingOutput(outputDirectory, executablePath);

                BuildPlayerOptions buildPlayerOptions = new BuildPlayerOptions
                {
                    scenes = scenes,
                    locationPathName = executablePath,
                    target = Target,
                    options = BuildOptions.None
                };

                report = BuildPipeline.BuildPlayer(buildPlayerOptions);
            }

            BuildSummary summary = report.summary;
            if (summary.result != BuildResult.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Unity Steam 构建失败: {summary.result}, errors={summary.totalErrors}, warnings={summary.totalWarnings}");
            }

            if (!File.Exists(executablePath))
            {
                throw new FileNotFoundException($"BuildPipeline 返回成功，但没有找到 Steam 可执行文件: {executablePath}");
            }

            Debug.Log($"Unity Steam 构建完成: {executablePath}, size={summary.totalSize} bytes");
            WriteBuildMetadata(metadataPath, executablePath);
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

        private static BuildReport BuildWithProfile(UnityBuildProfile profile, string executablePath)
        {
            var profileScenes = profile.GetScenesForBuild();
            if (profileScenes == null || !profileScenes.Any())
            {
                throw new InvalidOperationException($"Build Profile 中没有可构建的场景: {AssetDatabase.GetAssetPath(profile)}");
            }

            Debug.Log($"Unity Steam 使用 Build Profile 构建: {AssetDatabase.GetAssetPath(profile)}, scenes={profileScenes.Count()}");
            return BuildPipeline.BuildPlayer(new BuildPlayerWithProfileOptions
            {
                buildProfile = profile,
                locationPathName = executablePath,
                options = BuildOptions.None
            });
        }
#endif

        private static void deleteExistingOutput(string outputDirectory, string executablePath)
        {
            if (string.IsNullOrWhiteSpace(outputDirectory) || !Directory.Exists(outputDirectory))
            {
                return;
            }

            // 只清理上一次 Steam 构建留下的已知产物，避免误删其他内容。
            string fileName = Path.GetFileNameWithoutExtension(executablePath);
            string[] knownDirectories = [$"{fileName}_Data", "MonoBleedingEdge"];
            foreach (string name in knownDirectories)
            {
                string path = Path.Combine(outputDirectory, name);
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, recursive: true);
                }
            }

            string[] knownFiles = [Path.GetFileName(executablePath), "UnityPlayer.dll", "UnityCrashHandler64.exe", "steam_appid.txt"];
            foreach (string name in knownFiles)
            {
                string path = Path.Combine(outputDirectory, name);
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }

        private static void ApplyPlayerSettings(
            string bundleIdentifier,
            string productName,
            string bundleVersion,
            string buildNumber)
        {
            if (!string.IsNullOrWhiteSpace(bundleIdentifier))
            {
                PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Standalone, bundleIdentifier);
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
                    throw new InvalidOperationException("Steam 版本号（buildNumber）必须是大于 0 的整数。");
                }
            }
        }

        private static void WriteBuildMetadata(string metadataPath, string executablePath)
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
                bundleIdentifier = PlayerSettings.GetApplicationIdentifier(BuildTargetGroup.Standalone),
                productName = PlayerSettings.productName,
                steamExecutablePath = executablePath
            };

            File.WriteAllText(metadataPath, JsonUtility.ToJson(metadata, true));
            Debug.Log($"Unity Steam 构建元数据已写出: {metadataPath}");
        }

        [Serializable]
        private sealed class BuildMetadata
        {
            public string bundleVersion;
            public string bundleIdentifier;
            public string productName;
            public string steamExecutablePath;
        }
    }

    internal sealed class SteamCommandLineArguments
    {
        private readonly Dictionary<string, string> _values;

        private SteamCommandLineArguments(Dictionary<string, string> values)
        {
            _values = values;
        }

        public static SteamCommandLineArguments Parse(string[] args)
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

            return new SteamCommandLineArguments(values);
        }

        public string Get(string key, string fallback)
        {
            return _values.TryGetValue(key, out string value) ? value : fallback;
        }
    }
}
#endif
