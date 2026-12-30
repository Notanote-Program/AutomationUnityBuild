namespace AutomationUnityBuildIOS;

internal static class UnityCommandBuilder
{
    public static List<string> CreateBatchModeArgs(BuildConfig config, BuildPaths paths, string buildTarget)
    {
        List<string> args =
        [
            "-batchmode",
            "-quit",
            "-nographics",
            "-accept-apiupdate",
            "-projectPath",
            paths.UnityProjectRoot
        ];

        if (string.IsNullOrWhiteSpace(config.BuildProfile))
        {
            args.Add("-buildTarget");
            args.Add(buildTarget);
        }
        else
        {
            // Unity 6 在 batchmode 下必须通过 -activeBuildProfile 指定 Build Profile；
            // 它与 -buildTarget 二选一，不能同时传。
            args.Add("-activeBuildProfile");
            args.Add(config.BuildProfile);
        }

        args.Add("-executeMethod");
        args.Add(config.UnityBuildMethod);
        args.Add("-logFile");
        args.Add(paths.UnityLogPath);
        return args;
    }

    public static void AddBuildProfileArgs(List<string> args, BuildConfig config, BuildLogger logger)
    {
        if (string.IsNullOrWhiteSpace(config.BuildProfile))
        {
            return;
        }

        AddPair(args, "-customBuildProfile", config.BuildProfile);
        logger.Info($"Build Profile: {config.BuildProfile}");
    }

    public static void AddBundleVersionArgs(List<string> args, BuildConfig config, BuildLogger logger)
    {
        AddPair(args, "-customBuildNumber", config.BuildNumber);
        if (config.SyncBundleVersionFromUnity)
        {
            logger.Info("Bundle Version 同步 Unity 项目设置，本次不会用配置文件强制覆盖。");
            return;
        }

        AddPair(args, "-customBundleVersion", config.BundleVersion);
        logger.Info($"Bundle Version 使用配置文件固定值: {config.BundleVersion}");
    }

    public static void AddCommonPlayerArgs(List<string> args, BuildConfig config)
    {
        AddPair(args, "-customBundleIdentifier", config.BundleIdentifier);
        AddPair(args, "-customProductName", config.ProductName);
    }

    public static void AddMetadataPath(List<string> args, BuildPaths paths)
    {
        AddPair(args, "-customBuildMetadataPath", paths.UnityBuildMetadataPath);
    }

    public static void AddPair(List<string> args, string key, string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        args.Add(key);
        args.Add(value);
    }
}
