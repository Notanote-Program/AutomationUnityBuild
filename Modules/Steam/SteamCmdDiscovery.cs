namespace AutomationUnityBuildIOS;

internal sealed record SteamCmdInstallation(string Path, string Source);

internal static class SteamCmdDiscovery
{
    public const string SourceConfigured = "configured";
    public const string SourceCache = "cache";
    public const string SourcePath = "path";
    public const string SourceDefault = "windows-default";

    public static string PlaceholderExecutableName =>
        OperatingSystem.IsWindows() ? "steamcmd.exe" : "steamcmd";

    public static string ExecutableFileNameForCurrentPlatform =>
        OperatingSystem.IsWindows() ? "steamcmd.exe" : "steamcmd.sh";

    public static string DefaultCacheDirectory()
    {
        string localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localData))
        {
            localData = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".local",
                "share");
        }

        return Path.GetFullPath(Path.Combine(localData, "AutomationUnityBuildIOS", "tools", "steamcmd"));
    }

    public static SteamCmdInstallation? FindExisting(string? configuredPath = null)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath) && File.Exists(configuredPath))
        {
            return new SteamCmdInstallation(configuredPath, SourceConfigured);
        }

        string cachedPath = Path.Combine(DefaultCacheDirectory(), ExecutableFileNameForCurrentPlatform);
        if (File.Exists(cachedPath))
        {
            return new SteamCmdInstallation(cachedPath, SourceCache);
        }

        bool isWindows = OperatingSystem.IsWindows();
        string[] candidateNames = isWindows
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
                        return new SteamCmdInstallation(candidate, SourcePath);
                    }
                }
            }
        }

        if (isWindows)
        {
            string[] defaults = [@"C:\steamcmd\steamcmd.exe", @"C:\Program Files (x86)\Steam\steamcmd.exe"];
            string? found = defaults.FirstOrDefault(File.Exists);
            if (found is not null)
            {
                return new SteamCmdInstallation(found, SourceDefault);
            }
        }

        return null;
    }
}
