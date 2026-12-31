namespace AutomationUnityBuildIOS;

internal sealed partial class BuildConfig
{
    public string SteamOutputDirectory { get; set; } = "";
    public string SteamExecutablePath { get; set; } = "";
    public bool SteamUploadEnabled { get; set; }
    public string SteamCmdPath { get; set; } = "";
    public string SteamAppId { get; set; } = "";
    public string SteamDepotId { get; set; } = "";
    public string SteamUsername { get; set; } = "";
    public string SteamPassword { get; set; } = "";
    public string SteamBuildDescription { get; set; } = "";
    public string SteamBranch { get; set; } = "";
    public bool SteamPreview { get; set; }

    private void ValidateSteam()
    {
        if (string.Equals(UnityBuildMethod, DefaultUnityBuildMethods.Ios, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "buildPlatform=steam 时 unityBuildMethod 不能使用 IOSBuilder。请改为 BuildAutomation.SteamBuilder.Build。");
        }

        if (string.Equals(UnityBuildMethod, DefaultUnityBuildMethods.Android, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "buildPlatform=steam 时 unityBuildMethod 不能使用 AndroidBuilder。请改为 BuildAutomation.SteamBuilder.Build。");
        }

        if (string.Equals(UnityBuildMethod, DefaultUnityBuildMethods.Taptap, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "buildPlatform=steam 时 unityBuildMethod 不能使用 TapTapBuilder。请改为 BuildAutomation.SteamBuilder.Build。");
        }

        if (string.Equals(UnityBuildMethod, DefaultUnityBuildMethods.Tiktok, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "buildPlatform=steam 时 unityBuildMethod 不能使用 TiktokBuilder。请改为 BuildAutomation.SteamBuilder.Build。");
        }

        if (!string.IsNullOrWhiteSpace(SteamExecutablePath) &&
            !SteamExecutablePath.Trim().EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("配置 steamExecutablePath 必须以 .exe 结尾（Steam 版为 Windows 64 位构建）。");
        }

        if (!SteamUploadEnabled)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(SteamAppId) || !SteamAppId.All(char.IsDigit))
        {
            throw new InvalidOperationException("steamUploadEnabled=true 时必须配置 steamAppId，且必须是 Steam 应用数字 ID。");
        }

        if (string.IsNullOrWhiteSpace(SteamDepotId) || !SteamDepotId.All(char.IsDigit))
        {
            throw new InvalidOperationException("steamUploadEnabled=true 时必须配置 steamDepotId，且必须是 Steam Depot 数字 ID。");
        }

        if (string.IsNullOrWhiteSpace(SteamUsername))
        {
            throw new InvalidOperationException("steamUploadEnabled=true 时必须配置 steamUsername（steamcmd 登录账号）。");
        }

        if (string.IsNullOrWhiteSpace(SteamPassword))
        {
            throw new InvalidOperationException("steamUploadEnabled=true 时必须配置 steamPassword（steamcmd 登录密码）。");
        }
    }
}
