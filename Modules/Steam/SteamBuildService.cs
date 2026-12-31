namespace AutomationUnityBuildIOS;

internal sealed class SteamBuildService(BuildRunContext context)
{
    private readonly UnityLogDiagnostics _logDiagnostics = new(context.Logger);
    private readonly UnityBuildMetadataReader _metadataReader = new(context, "BuildSteam.cs");
    private BuildConfig _config => context.Config;
    private CliOptions _options => context.Options;
    private BuildPaths _paths => context.Paths;
    private ProcessRunner _processRunner => context.ProcessRunner;
    private BuildLogger _logger => context.Logger;

    public async Task BuildAsync()
    {
        _logger.Info($"Unity 编辑器日志: {_paths.UnityLogPath}");
        _logger.Info($"Unity 进程输出日志: {_paths.UnityProcessLogPath}");
        _logger.Info($"Steam 输出目录: {_paths.SteamOutputDirectory}");
        _logger.Info($"Steam 可执行文件: {_paths.SteamExecutablePath}");

        List<string> args = UnityCommandBuilder.CreateBatchModeArgs(_config, _paths, "StandaloneWindows64");
        UnityCommandBuilder.AddPair(args, "-customSteamExecutablePath", _paths.SteamExecutablePath);
        UnityCommandBuilder.AddBundleVersionArgs(args, _config, _logger);
        UnityCommandBuilder.AddCommonPlayerArgs(args, _config);
        UnityCommandBuilder.AddBuildProfileArgs(args, _config, _logger);
        UnityCommandBuilder.AddMetadataPath(args, _paths);

        try
        {
            await _processRunner.RunAsync(
                _paths.UnityExecutable,
                args,
                _paths.UnityProjectRoot,
                _paths.UnityProcessLogPath,
                _config.Environment);

            if (_options.DryRun)
            {
                return;
            }

            ValidateSteamArtifacts();
            _metadataReader.SyncBundleVersionFromUnityMetadata();
        }
        catch (Exception ex)
        {
            LogUnityFailureDetails();
            if (_logDiagnostics.TryGetKnownFailureMessage(_paths) is { } knownFailureMessage)
            {
                throw new InvalidOperationException(knownFailureMessage, ex);
            }

            throw;
        }
    }

    private void ValidateSteamArtifacts()
    {
        if (!File.Exists(_paths.SteamExecutablePath))
        {
            _logDiagnostics.LogDirectorySnapshot(_paths.SteamOutputDirectory, "Steam 输出目录");
            throw new FileNotFoundException($"Unity Steam（Windows 64）构建完成，但没有找到可执行文件: {_paths.SteamExecutablePath}");
        }

        _logger.Info("Unity Steam 可执行文件校验通过。");
    }

    private void LogUnityFailureDetails()
    {
        _logDiagnostics.LogFailureDetails(
            _paths,
            "Unity Steam 进程失败。下面是 Unity 日志里的关键错误线索。",
            ["error", "exception", "executeMethod", "BuildAutomation", "SteamBuilder", "StandaloneWindows64", "BuildProfile", "license"]);
    }
}
