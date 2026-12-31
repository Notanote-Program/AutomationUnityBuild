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

        string steamCmd = ResolveSteamCmd();
        if (_options.DryRun && string.IsNullOrWhiteSpace(steamCmd))
        {
            _logger.Warn("[dry-run] 未找到 steamcmd，可用 steamCmdPath 指定，或在 PATH 中提供 steamcmd / steamcmd.exe。");
            steamCmd = OperatingSystem.IsWindows() ? "steamcmd.exe" : "steamcmd";
        }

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
        List<string> args = ["+login", _config.SteamUsername, _config.SteamPassword, "+run_app_build", appBuildVdfPath, "+quit"];

        await _processRunner.RunAsync(
            steamCmd,
            args,
            string.IsNullOrWhiteSpace(workingDirectory) ? null : workingDirectory,
            Path.Combine(_paths.LogsDirectory, "steamcmd.log"));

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

    private string ResolveSteamCmd()
    {
        if (!string.IsNullOrWhiteSpace(_config.SteamCmdPath))
        {
            string configured = _config.ResolveConfiguredPath(_config.SteamCmdPath);
            if (File.Exists(configured))
            {
                return configured;
            }

            if (_options.DryRun)
            {
                _logger.Warn($"[dry-run] configured steamCmdPath 不存在: {configured}");
                return configured;
            }

            throw new FileNotFoundException($"steamCmdPath 指定的 steamcmd 不存在: {configured}");
        }

        string[] candidateNames = OperatingSystem.IsWindows()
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

        if (OperatingSystem.IsWindows())
        {
            string[] defaults = [@"C:\steamcmd\steamcmd.exe", @"C:\Program Files (x86)\Steam\steamcmd.exe"];
            string? found = defaults.FirstOrDefault(File.Exists);
            if (found is not null)
            {
                return found;
            }
        }

        if (_options.DryRun)
        {
            return "";
        }

        throw new FileNotFoundException(
            "找不到 steamcmd。请在配置里填写 steamCmdPath，或把 steamcmd 加入 PATH（Windows 例如 C:\\steamcmd\\steamcmd.exe）。");
    }

    private static string Escape(string value)
    {
        return (value ?? "").Replace("\"", "\\\"");
    }
}
