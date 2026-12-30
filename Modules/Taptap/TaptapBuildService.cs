namespace AutomationUnityBuildIOS;

internal sealed class TaptapBuildService(BuildRunContext context)
{
    private readonly UnityLogDiagnostics _logDiagnostics = new(context.Logger);
    private readonly UnityBuildMetadataReader _metadataReader = new(context, "BuildTapTap.cs");
    private BuildConfig _config => context.Config;
    private CliOptions _options => context.Options;
    private BuildPaths _paths => context.Paths;
    private ProcessRunner _processRunner => context.ProcessRunner;
    private BuildLogger _logger => context.Logger;

    public async Task BuildAsync()
    {
        _logger.Info($"Unity 编辑器日志: {_paths.UnityLogPath}");
        _logger.Info($"Unity 进程输出日志: {_paths.UnityProcessLogPath}");
        _logger.Info($"TapTap 输出目录: {_paths.TaptapOutputDirectory}");
        _logger.Info($"TapTap APK 输出: {_paths.TaptapApkPath}");

        List<string> args = UnityCommandBuilder.CreateBatchModeArgs(_config, _paths, "Android");
        UnityCommandBuilder.AddPair(args, "-customApkPath", _paths.TaptapApkPath);
        UnityCommandBuilder.AddBundleVersionArgs(args, _config, _logger);
        UnityCommandBuilder.AddCommonPlayerArgs(args, _config);
        UnityCommandBuilder.AddBuildProfileArgs(args, _config, _logger);
        UnityCommandBuilder.AddPair(args, "-customAndroidMinSdkVersion", _config.AndroidMinSdkVersion);
        UnityCommandBuilder.AddPair(args, "-customAndroidTargetSdkVersion", _config.AndroidTargetSdkVersion);
        UnityCommandBuilder.AddPair(args, "-customAndroidKeystoreName", ResolveOptionalPath(_config.AndroidKeystoreName));
        UnityCommandBuilder.AddPair(args, "-customAndroidKeystorePass", _config.AndroidKeystorePass);
        UnityCommandBuilder.AddPair(args, "-customAndroidKeyaliasName", _config.AndroidKeyaliasName);
        UnityCommandBuilder.AddPair(args, "-customAndroidKeyaliasPass", _config.AndroidKeyaliasPass);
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

            ValidateTaptapArtifacts();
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

    private void ValidateTaptapArtifacts()
    {
        if (!File.Exists(_paths.TaptapApkPath))
        {
            _logDiagnostics.LogDirectorySnapshot(_paths.TaptapOutputDirectory, "TapTap 输出目录");
            throw new FileNotFoundException($"Unity TapTap 构建完成，但没有找到 APK: {_paths.TaptapApkPath}");
        }

        _logger.Info("Unity TapTap APK 产物校验通过。");
    }

    private void LogUnityFailureDetails()
    {
        _logDiagnostics.LogFailureDetails(
            _paths,
            "Unity TapTap 进程失败。下面是 Unity 日志里的关键错误线索。",
            ["error", "exception", "executeMethod", "BuildAutomation", "TapTapBuilder", "Android", "Gradle", "SDK", "JDK", "license"]);
    }

    private string ResolveOptionalPath(string path)
    {
        return string.IsNullOrWhiteSpace(path) ? "" : _config.ResolveConfiguredPath(path);
    }
}
