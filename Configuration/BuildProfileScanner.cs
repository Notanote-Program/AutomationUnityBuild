namespace AutomationUnityBuildIOS;

internal sealed record BuildProfileAsset(
    string AssetPath,
    string Name,
    int BuildTarget,
    string BuildTargetName,
    string Platform);

/// <summary>
/// 扫描 Unity 工程 Assets/**/*.asset，识别 Unity 6 BuildProfile 资产并校验其目标平台。
/// 同时被 BuildServer 通过 csproj Link 方式复用，只依赖 BCL。
/// </summary>
internal static class BuildProfileScanner
{
    public const int BuildTargetStandaloneOsx = 2;
    public const int BuildTargetStandaloneWindows = 5;
    public const int BuildTargetIos = 9;
    public const int BuildTargetAndroid = 13;
    public const int BuildTargetStandaloneWindows64 = 19;
    public const int BuildTargetWebGL = 20;
    public const int BuildTargetStandaloneLinux64 = 24;

    public const string PlatformIos = "ios";
    public const string PlatformAndroid = "android";
    public const string PlatformTaptap = "taptap";
    public const string PlatformTiktok = "tiktok";
    public const string PlatformSteam = "steam";

    public static IReadOnlyList<BuildProfileAsset> Scan(string unityProjectRoot)
    {
        var results = new List<BuildProfileAsset>();
        if (string.IsNullOrWhiteSpace(unityProjectRoot))
        {
            return results;
        }

        string assetsRoot = Path.Combine(unityProjectRoot, "Assets");
        if (!Directory.Exists(assetsRoot))
        {
            return results;
        }

        IEnumerable<string> files;
        try
        {
            files = Directory.EnumerateFiles(assetsRoot, "*.asset", SearchOption.AllDirectories)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or DirectoryNotFoundException)
        {
            return results;
        }

        foreach (string file in files)
        {
            if (!TryParseProfileFile(file, out int buildTarget, out string name))
            {
                continue;
            }

            string relative = Path.GetRelativePath(unityProjectRoot, file).Replace('\\', '/');
            results.Add(new BuildProfileAsset(
                relative,
                name,
                buildTarget,
                TargetName(buildTarget),
                PlatformForTarget(buildTarget)));
        }

        return results;
    }

    public static bool TryParseProfileFile(string filePath, out int buildTarget, out string name)
    {
        buildTarget = 0;
        name = "";
        bool isProfileScript = false;
        bool hasPlatformBlock = false;

        try
        {
            using var reader = new StreamReader(filePath);
            for (int i = 0; i < 256; i++)
            {
                string? line = reader.ReadLine();
                if (line is null)
                {
                    break;
                }

                string trimmed = line.TrimStart();
                if (trimmed.StartsWith("m_Script:", StringComparison.Ordinal))
                {
                    // Unity 内置 BuildProfile 脚本：fileID 15003 + 固定内置 guid
                    if (trimmed.Contains("fileID: 15003", StringComparison.Ordinal) &&
                        trimmed.Contains("guid: 0000000000000000e000000000000000", StringComparison.Ordinal))
                    {
                        isProfileScript = true;
                    }
                }
                else if (trimmed.StartsWith("m_BuildTarget:", StringComparison.Ordinal))
                {
                    int.TryParse(trimmed["m_BuildTarget:".Length..].Trim(), out buildTarget);
                }
                else if (trimmed.StartsWith("m_Name:", StringComparison.Ordinal))
                {
                    name = trimmed["m_Name:".Length..].Trim().Trim('"', '\'');
                }
                else if (trimmed.StartsWith("m_PlatformBuildProfile:", StringComparison.Ordinal))
                {
                    hasPlatformBlock = true;
                    break;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DirectoryNotFoundException)
        {
            return false;
        }

        if (!isProfileScript || !hasPlatformBlock || buildTarget <= 0)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            name = Path.GetFileNameWithoutExtension(filePath);
        }

        return true;
    }

    public static string TargetName(int buildTarget)
    {
        return buildTarget switch
        {
            BuildTargetStandaloneOsx => "StandaloneOSX",
            BuildTargetStandaloneWindows => "StandaloneWindows",
            BuildTargetIos => "iOS",
            BuildTargetAndroid => "Android",
            BuildTargetStandaloneWindows64 => "StandaloneWindows64",
            BuildTargetWebGL => "WebGL",
            BuildTargetStandaloneLinux64 => "StandaloneLinux64",
            _ => $"BuildTarget({buildTarget})"
        };
    }

    public static string PlatformForTarget(int buildTarget)
    {
        return buildTarget switch
        {
            BuildTargetIos => PlatformIos,
            BuildTargetAndroid => PlatformAndroid,
            BuildTargetStandaloneWindows or BuildTargetStandaloneWindows64 => PlatformSteam,
            BuildTargetWebGL => PlatformTiktok,
            BuildTargetStandaloneOsx => "standaloneosx",
            BuildTargetStandaloneLinux64 => "standalonelinux64",
            _ => "unknown"
        };
    }

    public static IReadOnlyList<int> ExpectedTargets(string buildPlatform)
    {
        return (buildPlatform ?? "").Trim().ToLowerInvariant() switch
        {
            PlatformIos => [BuildTargetIos],
            PlatformAndroid or PlatformTaptap => [BuildTargetAndroid],
            PlatformTiktok => [BuildTargetWebGL],
            PlatformSteam => [BuildTargetStandaloneWindows64, BuildTargetStandaloneWindows],
            _ => []
        };
    }

    public static bool IsTargetCompatible(string buildPlatform, int buildTarget)
    {
        IReadOnlyList<int> expected = ExpectedTargets(buildPlatform);
        return expected.Count == 0 || expected.Contains(buildTarget);
    }

    public static string ExpectedTargetDescription(string buildPlatform)
    {
        IReadOnlyList<int> expected = ExpectedTargets(buildPlatform);
        return expected.Count == 0
            ? "任意平台"
            : string.Join(" / ", expected.Select(TargetName));
    }

    /// <summary>
    /// 校验 buildProfile 资产在 Unity 工程里存在、是合法 BuildProfile、且目标平台与 buildPlatform 匹配。
    /// 返回 null 表示通过，否则返回可直接展示的错误信息。
    /// </summary>
    public static string? ValidateProfileForPlatform(string unityProjectRoot, string assetPath, string buildPlatform)
    {
        string normalized = (assetPath ?? "").Trim().Replace('\\', '/');
        if (normalized.Length == 0)
        {
            return null;
        }

        if (!normalized.StartsWith("Assets/", StringComparison.Ordinal) ||
            !normalized.EndsWith(".asset", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains("..", StringComparison.Ordinal))
        {
            return $"Build Profile 必须是 Unity 项目内以 Assets/ 开头、.asset 结尾的相对路径，当前值是 {normalized}。";
        }

        string fullPath = Path.GetFullPath(Path.Combine(unityProjectRoot, normalized));
        string rootWithSeparator = Path.GetFullPath(unityProjectRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(rootWithSeparator, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        {
            return $"Build Profile 路径超出 Unity 工程目录: {normalized}。";
        }

        if (!File.Exists(fullPath))
        {
            return $"Build Profile 文件不存在: {normalized}（Unity 工程: {unityProjectRoot}）。";
        }

        if (!TryParseProfileFile(fullPath, out int buildTarget, out string name))
        {
            return $"文件不是有效的 Unity Build Profile 资产: {normalized}。";
        }

        if (!IsTargetCompatible(buildPlatform, buildTarget))
        {
            return $"Build Profile {normalized}（{name}）的目标平台是 {TargetName(buildTarget)}，与配置的打包平台 {buildPlatform} 不匹配，需要 {ExpectedTargetDescription(buildPlatform)}。";
        }

        return null;
    }
}
