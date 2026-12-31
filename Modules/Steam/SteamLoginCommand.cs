namespace AutomationUnityBuildIOS;

internal static class SteamLoginCommand
{
    public static async Task<int> RunAsync(CliOptions options)
    {
        (string username, string password, string configuredSteamCmdPath) = ResolveLoginInputs(options);
        if (string.IsNullOrWhiteSpace(username))
        {
            throw new InvalidOperationException("缺少 Steam 登录账号。请配置 steamUsername 或设置 AUB_STEAM_USERNAME。");
        }

        using BuildLogger logger = BuildLogger.CreateForConsoleOnly(options.Verbose);
        var processRunner = new ProcessRunner(false, options.Verbose, logger);
        string logsDirectory = Path.Combine(Path.GetTempPath(), "AutomationUnityBuildIOS");
        var locator = new SteamCmdLocator(logger, processRunner, dryRun: false, logsDirectory);
        string steamCmd = await locator.ResolveAsync(configuredSteamCmdPath);
        bool protocolMode = string.Equals(
            Environment.GetEnvironmentVariable(SteamLoginProtocol.ProtocolEnvironmentVariable),
            "1",
            StringComparison.Ordinal);

        if (string.IsNullOrWhiteSpace(password))
        {
            logger.Info("未提供 Steam 密码，steamcmd 将提示输入密码。");
        }

        logger.Info($"开始 Steam 登录（账号: {username}）...");
        SteamLoginRunResult result = await SteamLoginRunner.RunAsync(
            steamCmd,
            username,
            password,
            protocolMode,
            logger);
        return result.Success ? 0 : 1;
    }

    private static (string Username, string Password, string ConfiguredSteamCmdPath) ResolveLoginInputs(CliOptions options)
    {
        string? envUsername = Environment.GetEnvironmentVariable(SteamLoginProtocol.UsernameEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(envUsername))
        {
            string envPassword = Environment.GetEnvironmentVariable(SteamLoginProtocol.PasswordEnvironmentVariable) ?? "";
            string envSteamCmdPath = Environment.GetEnvironmentVariable(SteamLoginProtocol.SteamCmdPathEnvironmentVariable) ?? "";
            return (envUsername.Trim(), envPassword, ResolveLoosePath(envSteamCmdPath));
        }

        string configPath = Cli.ResolveConfigPath(options, "Steam 登录");
        BuildConfig config = BuildConfig.Load(configPath);
        string configuredSteamCmdPath = string.IsNullOrWhiteSpace(config.SteamCmdPath)
            ? ""
            : config.ResolveConfiguredPath(config.SteamCmdPath);
        return (config.SteamUsername ?? "", config.SteamPassword ?? "", configuredSteamCmdPath);
    }

    private static string ResolveLoosePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "";
        }

        string expanded = PathTools.ExpandHome(path.Trim());
        return Path.IsPathFullyQualified(expanded)
            ? Path.GetFullPath(expanded)
            : Path.GetFullPath(expanded, Environment.CurrentDirectory);
    }
}
