namespace AutomationUnityBuildIOS;

internal sealed class SteamBuildPipeline : IPlatformBuildPipeline
{
    private readonly BuildRunContext _context;
    private readonly WorkflowStepRunner _stepRunner;
    private readonly UnityProjectValidator _unityProjectValidator;
    private readonly SteamBuildService _steamBuildService;
    private readonly SteamUploadService _steamUploadService;

    private BuildConfig _config => _context.Config;
    private CliOptions _options => _context.Options;
    private BuildPaths _paths => _context.Paths;
    private BuildLogger _logger => _context.Logger;

    public SteamBuildPipeline(BuildRunContext context, WorkflowStepRunner stepRunner)
    {
        _context = context;
        _stepRunner = stepRunner;
        _unityProjectValidator = new UnityProjectValidator(context);
        _steamBuildService = new SteamBuildService(context);
        _steamUploadService = new SteamUploadService(context);
    }

    public string ResultPathLabel => "Steam 可执行文件";
    public string ResultPath => _paths.SteamExecutablePath;

    public void PrintSummary()
    {
        _logger.Info($"Steam 输出目录: {_paths.SteamOutputDirectory}");
        _logger.Info($"Steam 可执行文件: {_paths.SteamExecutablePath}");
        _logger.Info($"Steam 上传: {(_config.SteamUploadEnabled ? $"启用 appId={_config.SteamAppId}, depotId={_config.SteamDepotId}" : "关闭")}");
    }

    public async Task RunAsync()
    {
        if (_options.SkipXcode)
        {
            _logger.Info("Steam 打包不需要 Xcode，已忽略 --skip-xcode。");
        }

        if (!_options.SkipUnity)
        {
            if (!_options.DryRun)
            {
                _stepRunner.Run("校验 Unity 工程目录", _unityProjectValidator.Validate);
            }

            await _stepRunner.RunAsync("Unity 构建 Steam（Windows 64）", _steamBuildService.BuildAsync);
        }
        else
        {
            _logger.Warn("跳过 Unity Steam 构建。");
        }

        if (_config.SteamUploadEnabled)
        {
            await _stepRunner.RunAsync("Steam 上传（steamcmd）", _steamUploadService.UploadAsync);
        }
        else
        {
            _logger.Info("Steam 上传: 关闭");
        }
    }
}
