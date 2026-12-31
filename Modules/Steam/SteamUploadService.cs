using System.Text;

namespace AutomationUnityBuildIOS;

internal sealed class SteamUploadService(BuildRunContext context)
{
    private BuildConfig _config => context.Config;
    private CliOptions _options => context.Options;
    private BuildPaths _paths => context.Paths;
    private ProcessRunner _processRunner => context.ProcessRunner;
    private BuildLogger _logger => context.Logger;

    public async Task UploadAsync()
    {
        if (!_config.SteamUploadEnabled)
        {
            _logger.Info("Steam 上传: 关闭");
            return;
        }

        string executablePath = _paths.SteamExecutablePath;
        string contentRoot = string.IsNullOrWhiteSpace(_paths.SteamOutputDirectory)
            ? (Path.GetDirectoryName(executablePath) ?? "")
            : _paths.SteamOutputDirectory;

        _logger.Info($"Steam 上传: AppID={_config.SteamAppId}, DepotID={_config.SteamDepotId}, 用户={_config.SteamUsername}");
        _logger.Info($"Steam 内容目录: {contentRoot}");

        if (!_options.DryRun && !File.Exists(executablePath))
        {
            throw new FileNotFoundException($"Steam 上传前找不到可执行文件: {executablePath}");
        }

        string steamCmd = await ResolveSteamCmdAsync();

        string buildOutputDirectory = Path.Combine(_paths.ArtifactsRunRoot, "SteamBuildOutput");
        string appBuildVdfPath = Path.Combine(_paths.LogsDirectory, "steam-app-build.vdf");
        string depotBuildVdfPath = Path.Combine(_paths.LogsDirectory, "steam-depot-build.vdf");

        Directory.CreateDirectory(_paths.LogsDirectory);
        Directory.CreateDirectory(buildOutputDirectory);

        var vdfEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        File.WriteAllText(
            depotBuildVdfPath,
            BuildDepotBuildVdf(contentRoot),
            vdfEncoding);
        File.WriteAllText(
            appBuildVdfPath,
            BuildAppBuildVdf(buildOutputDirectory, contentRoot, depotBuildVdfPath),
            vdfEncoding);

        _logger.Info($"Steam app build VDF: {appBuildVdfPath}");
        _logger.Info($"Steam depot build VDF: {depotBuildVdfPath}");

        string workingDirectory = Path.GetDirectoryName(steamCmd) ?? "";
        // 登录令牌由首次 steam-login 保存在 steamcmd/config/config.vdf；上传只带账号复用令牌，
        // 否则每次带密码登录会重新签发 Steam Guard 令牌并再次要求验证码。
        List<string> args = ["+@NoPromptForPassword", "1", "+@ShutdownOnFailedCommand", "1", "+login", _config.SteamUsername, "+run_app_build", appBuildVdfPath, "+quit"];

        try
        {
            await _processRunner.RunAsync(
                steamCmd,
                args,
                string.IsNullOrWhiteSpace(workingDirectory) ? null : workingDirectory,
                Path.Combine(_paths.LogsDirectory, "steamcmd.log"));
        }
        catch (InvalidOperationException ex)
        {
            throw new InvalidOperationException(
                $"{ex.Message}{Environment.NewLine}如果本机尚未完成 Steam 首次登录（没有缓存的登录令牌），请先执行 `steam-login --config <配置文件>`，或在 WebUI 的 Steam 上传区块点击“发送验证码”完成一次 Steam Guard 登录。",
                ex);
        }

        _logger.Info("Steam 上传命令执行完成。请到 Steamworks 后台确认构建版本。");
    }

    private string BuildAppBuildVdf(string buildOutputDirectory, string contentRoot, string depotBuildVdfPath)
    {
        var builder = new StringBuilder();
        builder.AppendLine("\"AppBuild\"");
        builder.AppendLine("{");
        builder.AppendLine($"\t\"AppID\"\t\t\"{Escape(_config.SteamAppId)}\"");
        builder.AppendLine($"\t\"Desc\"\t\t\"{Escape(EffectiveDescription())}\"");
        builder.AppendLine($"\t\"BuildOutput\"\t\"{Escape(buildOutputDirectory)}\"");
        builder.AppendLine($"\t\"ContentRoot\"\t\"{Escape(contentRoot)}\"");
        if (!string.IsNullOrWhiteSpace(_config.SteamBranch))
        {
            builder.AppendLine($"\t\"SetLive\"\t\"{Escape(_config.SteamBranch)}\"");
        }

        builder.AppendLine($"\t\"Preview\"\t\"{(_config.SteamPreview ? "1" : "0")}\"");
        builder.AppendLine("\t\"Depots\"");
        builder.AppendLine("\t{");
        builder.AppendLine($"\t\t\"{Escape(_config.SteamDepotId)}\"\t\"{Escape(depotBuildVdfPath)}\"");
        builder.AppendLine("\t}");
        builder.AppendLine("}");
        return builder.ToString();
    }

    private string BuildDepotBuildVdf(string contentRoot)
    {
        var builder = new StringBuilder();
        builder.AppendLine("\"DepotBuildConfig\"");
        builder.AppendLine("{");
        builder.AppendLine($"\t\"DepotID\"\t\t\"{Escape(_config.SteamDepotId)}\"");
        builder.AppendLine($"\t\"ContentRoot\"\t\"{Escape(contentRoot)}\"");
        builder.AppendLine("\t\"FileMapping\"");
        builder.AppendLine("\t{");
        builder.AppendLine("\t\t\"LocalPath\"\t\"*\"");
        builder.AppendLine("\t\t\"DepotPath\"\t\".\"");
        builder.AppendLine("\t\t\"recursive\"\t\"1\"");
        builder.AppendLine("\t}");
        builder.AppendLine("\t\"FileExclusion\"\t\"*.pdb\"");
        builder.AppendLine("\t\"FileExclusion\"\t\"*.debug\"");
        builder.AppendLine("}");
        return builder.ToString();
    }

    private string EffectiveDescription()
    {
        if (!string.IsNullOrWhiteSpace(_config.SteamBuildDescription))
        {
            return _config.SteamBuildDescription;
        }

        string product = string.IsNullOrWhiteSpace(_config.ProductName) ? "UnityGame" : _config.ProductName;
        return $"{product} {_config.BundleVersion} (build {_config.BuildNumber})";
    }

    private async Task<string> ResolveSteamCmdAsync()
    {
        string configured = string.IsNullOrWhiteSpace(_config.SteamCmdPath)
            ? ""
            : _config.ResolveConfiguredPath(_config.SteamCmdPath);
        var locator = new SteamCmdLocator(_logger, _processRunner, _options.DryRun, _paths.LogsDirectory);
        return await locator.ResolveAsync(configured);
    }

    private static string Escape(string value)
    {
        return (value ?? "").Replace("\"", "\\\"");
    }
}
