namespace AutomationUnityBuildIOS;

/// <summary>
/// 定位 Unity VCS / Plastic SCM 命令行客户端（cm）。顺序：配置 plasticExecutablePath → 环境变量 PLASTIC_CM_PATH → PATH → 各平台默认安装目录。
/// </summary>
internal static class PlasticClientLocator
{
    /// <summary>按候选顺序定位 cm：显式配置路径（需先解析为绝对路径）→ PLASTIC_CM_PATH → PATH → 各平台默认安装目录。</summary>
    public static bool TryLocate(string? configuredExecutablePath, out string executablePath, out string error)
    {
        executablePath = "";
        error = "";

        if (!string.IsNullOrWhiteSpace(configuredExecutablePath))
        {
            string configuredPath = Path.GetFullPath(configuredExecutablePath);
            if (File.Exists(configuredPath))
            {
                executablePath = configuredPath;
                return true;
            }

            error = $"配置的 plasticExecutablePath 不存在: {configuredPath}";
            return false;
        }

        string? fromEnvironment = Environment.GetEnvironmentVariable("PLASTIC_CM_PATH");
        if (!string.IsNullOrWhiteSpace(fromEnvironment))
        {
            string expanded = Environment.ExpandEnvironmentVariables(fromEnvironment.Trim().Trim('"'));
            if (File.Exists(expanded))
            {
                executablePath = Path.GetFullPath(expanded);
                return true;
            }
        }

        foreach (string candidate in PathCandidates())
        {
            if (File.Exists(candidate))
            {
                executablePath = candidate;
                return true;
            }
        }

        error =
            "找不到 Unity VCS / Plastic SCM 客户端 (cm)。" + Environment.NewLine +
            "请在构建机器上安装 Plastic SCM / Unity Version Control 客户端并登录，然后重新运行。" + Environment.NewLine +
            "也可以通过配置项 plasticExecutablePath 或环境变量 PLASTIC_CM_PATH 指定 cm 的完整路径。" + Environment.NewLine +
            "常见默认路径:" + Environment.NewLine +
            "  Windows: C:\\Program Files\\PlasticSCM5\\client\\cm.exe" + Environment.NewLine +
            "  macOS:   /opt/plasticscm5/client/cm 或 /Applications/PlasticSCM.app/Contents/MonoBundle/cm" + Environment.NewLine +
            "  Linux:   /opt/plasticscm5/client/cm";
        return false;
    }

    private static IEnumerable<string> PathCandidates()
    {
        string executableName = OperatingSystem.IsWindows() ? "cm.exe" : "cm";

        string? pathValue = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrWhiteSpace(pathValue))
        {
            foreach (string directory in pathValue.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string candidate = Path.Combine(directory.Trim('"'), executableName);
                if (File.Exists(candidate))
                {
                    yield return Path.GetFullPath(candidate);
                }
            }
        }

        foreach (string candidate in StandardInstallCandidates(executableName))
        {
            yield return candidate;
        }
    }

    private static IEnumerable<string> StandardInstallCandidates(string executableName)
    {
        if (OperatingSystem.IsWindows())
        {
            string[] roots =
            [
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetEnvironmentVariable("ProgramW6432") ?? "",
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            ];

            foreach (string root in roots.Where(root => !string.IsNullOrWhiteSpace(root)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                yield return Path.Combine(root, "PlasticSCM5", "client", executableName);
                yield return Path.Combine(root, "Plastic SCM", "client", executableName);
            }

            yield break;
        }

        if (OperatingSystem.IsMacOS())
        {
            yield return "/opt/plasticscm5/client/" + executableName;
            yield return "/Applications/PlasticSCM5/client/" + executableName;
            yield return "/Applications/PlasticSCM.app/Contents/MonoBundle/" + executableName;
            yield return "/Applications/PlasticSCM.app/Contents/MacOS/" + executableName;
            yield return "/Applications/PlasticSCM.app/Contents/APPLICATION_PATH/cm.app/Contents/MacOS/" + executableName;
            yield return "/Applications/Unity Version Control.app/Contents/MacOS/" + executableName;
            yield return "/Applications/Unity Version Control.app/Contents/MonoBundle/" + executableName;
            yield return "/usr/local/bin/" + executableName;

            foreach (string appDirectory in EnumerateApplicationBundles())
            {
                yield return Path.Combine(appDirectory, "Contents", "MonoBundle", executableName);
                yield return Path.Combine(appDirectory, "Contents", "MacOS", executableName);
                yield return Path.Combine(appDirectory, "Contents", "APPLICATION_PATH", "cm.app", "Contents", "MacOS", executableName);
            }

            yield break;
        }

        yield return "/opt/plasticscm5/client/" + executableName;
        yield return "/usr/local/bin/" + executableName;
        yield return "/usr/bin/" + executableName;
    }

    private static IEnumerable<string> EnumerateApplicationBundles()
    {
        const string applicationsRoot = "/Applications";
        if (!Directory.Exists(applicationsRoot))
        {
            return [];
        }

        try
        {
            return Directory.EnumerateDirectories(applicationsRoot, "PlasticSCM*.app").ToArray();
        }
        catch
        {
            return [];
        }
    }
}
