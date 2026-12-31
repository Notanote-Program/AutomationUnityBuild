namespace AutomationUnityBuildIOS;

/// <summary>
/// steam-login 进程与 BuildServer 之间的行协议；仅在 AUB_STEAM_LOGIN_PROTOCOL=1 时输出到 stdout。
/// </summary>
internal static class SteamLoginProtocol
{
    public const string Prefix = "[AUB_STEAM] ";
    public const string EventAwaitingCode = "AWAITING_CODE";
    public const string EventAwaitingConfirm = "AWAITING_CONFIRM";
    public const string EventSuccess = "SUCCESS";
    public const string EventFailed = "FAILED";

    public const string UsernameEnvironmentVariable = "AUB_STEAM_USERNAME";
    public const string PasswordEnvironmentVariable = "AUB_STEAM_PASSWORD";
    public const string SteamCmdPathEnvironmentVariable = "AUB_STEAM_CMD_PATH";
    public const string ProtocolEnvironmentVariable = "AUB_STEAM_LOGIN_PROTOCOL";

    public static string FormatLine(string eventName, string? detail = null)
    {
        return string.IsNullOrWhiteSpace(detail)
            ? Prefix + eventName
            : $"{Prefix}{eventName} {detail}";
    }

    public static bool TryParseLine(string? line, out string eventName, out string detail)
    {
        eventName = "";
        detail = "";
        if (string.IsNullOrWhiteSpace(line))
        {
            return false;
        }

        string trimmed = line.Trim();
        if (!trimmed.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        string rest = trimmed[Prefix.Length..].Trim();
        int splitIndex = rest.IndexOf(' ');
        if (splitIndex < 0)
        {
            eventName = rest;
            return rest.Length > 0;
        }

        eventName = rest[..splitIndex];
        detail = rest[(splitIndex + 1)..].Trim();
        return eventName.Length > 0;
    }
}
