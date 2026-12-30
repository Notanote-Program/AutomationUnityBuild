namespace AutomationUnityBuildIOS;

internal sealed partial class BuildConfig
{
    public string TaptapOutputDirectory { get; set; } = "";
    public string TaptapApkPath { get; set; } = "";
    public string TaptapAppId { get; set; } = "";
    public string TaptapClientId { get; set; } = "";
    public string TaptapServerSecret { get; set; } = "";
    public bool TaptapUploadEnabled { get; set; }
    public string TaptapApiEndpoint { get; set; } = TaptapDefaults.ApiEndpoint;

    private void ValidateTaptap()
    {
        if (string.Equals(UnityBuildMethod, DefaultUnityBuildMethods.Ios, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "buildPlatform=taptap 时 unityBuildMethod 不能使用 IOSBuilder。请改为 BuildAutomation.TapTapBuilder.Build。");
        }

        if (string.Equals(UnityBuildMethod, DefaultUnityBuildMethods.Android, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "buildPlatform=taptap 时 unityBuildMethod 不能使用 AndroidBuilder。请改为 BuildAutomation.TapTapBuilder.Build。");
        }

        if (string.Equals(UnityBuildMethod, DefaultUnityBuildMethods.Tiktok, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "buildPlatform=taptap 时 unityBuildMethod 不能使用 TiktokBuilder。请改为 BuildAutomation.TapTapBuilder.Build。");
        }

        ValidateAndroidVersionAndSdk();

        if (!string.IsNullOrWhiteSpace(TaptapApkPath) &&
            !TaptapApkPath.Trim().EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("配置 taptapApkPath 必须以 .apk 结尾。");
        }

        string apiEndpoint = (TaptapApiEndpoint ?? "").Trim();
        if (!Uri.TryCreate(apiEndpoint, UriKind.Absolute, out Uri? endpointUri) ||
            (endpointUri.Scheme != Uri.UriSchemeHttps && endpointUri.Scheme != Uri.UriSchemeHttp))
        {
            throw new InvalidOperationException(
                $"配置 taptapApiEndpoint 必须是 http/https 绝对地址，默认 {TaptapDefaults.ApiEndpoint}。");
        }

        if (!TaptapUploadEnabled)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(TaptapAppId))
        {
            throw new InvalidOperationException("taptapUploadEnabled=true 时必须配置 taptapAppId。");
        }

        if (!TaptapAppId.Trim().All(char.IsDigit))
        {
            throw new InvalidOperationException(
                "taptapAppId 必须是 TapTap 商店游戏的数字 ID（例如商店链接 https://www.taptap.cn/app/187168 里的 187168）。");
        }

        if (string.IsNullOrWhiteSpace(TaptapClientId))
        {
            throw new InvalidOperationException("taptapUploadEnabled=true 时必须配置 taptapClientId。");
        }

        if (string.IsNullOrWhiteSpace(TaptapServerSecret))
        {
            throw new InvalidOperationException("taptapUploadEnabled=true 时必须配置 taptapServerSecret。");
        }
    }
}

internal static class TaptapDefaults
{
    public const string ApiEndpoint = "https://cloud.tapapis.cn";
}
