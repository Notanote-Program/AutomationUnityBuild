namespace AutomationUnityBuildIOS;

internal sealed class TaptapUploadService(BuildRunContext context)
{
    private BuildConfig _config => context.Config;
    private CliOptions _options => context.Options;
    private BuildPaths _paths => context.Paths;
    private BuildLogger _logger => context.Logger;

    public async Task UploadAsync()
    {
        if (!_config.TaptapUploadEnabled)
        {
            _logger.Info("TapTap 上传: 关闭");
            return;
        }

        string apkPath = _paths.TaptapApkPath;
        string uploadFileName = TaptapFileNames.ToUploadFileName(apkPath);
        if (_options.DryRun)
        {
            _logger.Info($"[dry-run] TapTap: GET {_config.TaptapApiEndpoint.TrimEnd('/')}/apk/v1/upload-params?app_id={_config.TaptapAppId}&file_name={uploadFileName}&client_id={_config.TaptapClientId}");
            _logger.Info($"[dry-run] TapTap: 上传 APK {apkPath} (file_name={uploadFileName})");
            return;
        }

        if (!File.Exists(apkPath))
        {
            throw new FileNotFoundException($"TapTap 上传的 APK 不存在: {apkPath}");
        }

        using var httpClient = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        var apiClient = new TaptapApiClient(httpClient, _config, _logger);
        _logger.Info($"TapTap 上传: appId={_config.TaptapAppId}, apk={apkPath}, size={new FileInfo(apkPath).Length / 1024 / 1024} MB");

        TaptapUploadRequest uploadRequest = await apiClient.RequestUploadParamsAsync(uploadFileName);
        _logger.Info($"TapTap 上传参数获取成功: method={uploadRequest.Method}");
        string responseBody = await apiClient.UploadApkAsync(uploadRequest, apkPath);
        _logger.Info(string.IsNullOrWhiteSpace(responseBody)
            ? $"TapTap APK 上传成功: {uploadFileName}"
            : $"TapTap APK 上传成功: {uploadFileName}, response={responseBody}");
    }
}
