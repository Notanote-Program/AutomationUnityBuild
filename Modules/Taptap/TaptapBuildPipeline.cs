namespace AutomationUnityBuildIOS;

internal sealed class TaptapBuildPipeline : IPlatformBuildPipeline
{
    private readonly BuildRunContext _context;
    private readonly WorkflowStepRunner _stepRunner;
    private readonly UnityProjectValidator _unityProjectValidator;
    private readonly TaptapBuildService _taptapBuildService;
    private readonly TaptapUploadService _taptapUploadService;

    private BuildConfig _config => _context.Config;
    private CliOptions _options => _context.Options;
    private BuildPaths _paths => _context.Paths;
    private BuildLogger _logger => _context.Logger;

    public TaptapBuildPipeline(BuildRunContext context, WorkflowStepRunner stepRunner)
    {
        _context = context;
        _stepRunner = stepRunner;
        _unityProjectValidator = new UnityProjectValidator(context);
        _taptapBuildService = new TaptapBuildService(context);
        _taptapUploadService = new TaptapUploadService(context);
    }

    public string ResultPathLabel => "TapTap APK";
    public string ResultPath => _paths.TaptapApkPath;

    public void PrintSummary()
    {
        _logger.Info($"TapTap 输出目录: {_paths.TaptapOutputDirectory}");
        _logger.Info($"TapTap APK: {_paths.TaptapApkPath}");
        _logger.Info($"TapTap 上传: {(_config.TaptapUploadEnabled ? $"启用 appId={_config.TaptapAppId}" : "关闭")}");
    }

    public async Task RunAsync()
    {
        if (_options.SkipXcode)
        {
            _logger.Info("TapTap 打包不需要 Xcode，已忽略 --skip-xcode。");
        }

        if (!_options.SkipUnity)
        {
            if (!_options.DryRun)
            {
                _stepRunner.Run("校验 Unity 工程目录", _unityProjectValidator.Validate);
            }

            await _stepRunner.RunAsync("Unity 构建 TapTap APK", _taptapBuildService.BuildAsync);
        }
        else
        {
            _logger.Warn("跳过 Unity TapTap 构建。");
        }

        if (_config.TaptapUploadEnabled)
        {
            await _stepRunner.RunAsync("TapTap APK 上传", _taptapUploadService.UploadAsync);
        }
        else
        {
            _logger.Info("TapTap 上传: 关闭");
        }
    }
}
