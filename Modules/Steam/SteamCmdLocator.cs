namespace AutomationUnityBuildIOS;

internal sealed class SteamCmdLocator(
    BuildLogger logger,
    ProcessRunner processRunner,
    bool dryRun,
    string logsDirectory)
{
    public static string PlaceholderExecutableName =>
        OperatingSystem.IsWindows() ? "steamcmd.exe" : "steamcmd";

    public async Task<string> ResolveAsync(string configuredSteamCmdPath)
    {
        if (!string.IsNullOrWhiteSpace(configuredSteamCmdPath))
        {
            if (File.Exists(configuredSteamCmdPath))
            {
                return configuredSteamCmdPath;
            }

            if (dryRun)
            {
                logger.Warn($"[dry-run] configured steamCmdPath 不存在: {configuredSteamCmdPath}");
                return configuredSteamCmdPath;
            }

            throw new FileNotFoundException($"steamCmdPath 指定的 steamcmd 不存在: {configuredSteamCmdPath}");
        }

        string? discovered = FindExisting();
        if (discovered is not null)
        {
            logger.Info($"SteamCMD: {discovered}");
            return discovered;
        }

        string cacheDirectory = SteamCmdDownloads.DefaultCacheDirectory();
        if (dryRun)
        {
            logger.Warn($"[dry-run] 未找到 steamcmd，正式运行时会自动从 Valve 官方 CDN 下载到: {cacheDirectory}");
            return PlaceholderExecutableName;
        }

        using var httpClient = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        var provisioner = new SteamCmdProvisioner(logger, cacheDirectory, httpClient);
        string steamCmdPath = await provisioner.EnsureAsync();
        await InitializeAsync(steamCmdPath);
        return steamCmdPath;
    }

    public static string? FindExisting()
    {
        bool isWindows = OperatingSystem.IsWindows();
        string cachedPath = Path.Combine(
            SteamCmdDownloads.DefaultCacheDirectory(),
            isWindows ? "steamcmd.exe" : "steamcmd.sh");
        if (File.Exists(cachedPath))
        {
            return cachedPath;
        }

        string[] candidateNames = isWindows
            ? ["steamcmd.exe", "steamcmd"]
            : ["steamcmd", "steamcmd.sh"];
        string? pathVariable = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrWhiteSpace(pathVariable))
        {
            foreach (string directory in pathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                foreach (string name in candidateNames)
                {
                    string candidate = Path.Combine(directory.Trim().Trim('"'), name);
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
            }
        }

        if (isWindows)
        {
            string[] defaults = [@"C:\steamcmd\steamcmd.exe", @"C:\Program Files (x86)\Steam\steamcmd.exe"];
            return defaults.FirstOrDefault(File.Exists);
        }

        return null;
    }

    private async Task InitializeAsync(string steamCmdPath)
    {
        logger.Info("首次使用 steamcmd，执行自更新初始化...");
        string workingDirectory = Path.GetDirectoryName(steamCmdPath) ?? "";
        await processRunner.RunAsync(
            steamCmdPath,
            ["+quit"],
            string.IsNullOrWhiteSpace(workingDirectory) ? null : workingDirectory,
            Path.Combine(logsDirectory, "steamcmd-bootstrap.log"));
        logger.Info($"steamcmd 初始化完成: {steamCmdPath}");
    }
}
