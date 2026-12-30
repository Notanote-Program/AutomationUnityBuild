using System.Text.RegularExpressions;
using AutomationUnityBuildIOS;

namespace BuildServer.Services;

public sealed record DetectWorkspaceRequest(string? WorkspacePath);

public sealed record DetectedWorkspaceInfo(
    string RepositoryType,
    string RepositoryUrl,
    string DefaultBranch,
    IReadOnlyList<string> AllowedBranches,
    string CurrentBranch,
    string WorkspaceRoot,
    string RepositoryDirectoryName,
    IReadOnlyList<string> Warnings);

/// <summary>
/// 从打包机上已有的 Git / Plastic SCM 工作区目录识别仓库类型、仓库地址/规格与分支，
/// 供项目管理表单「选择服务器上的 SCM 工作区」自动配置。
/// </summary>
public static class WorkspaceDetectionService
{
    public static DetectedWorkspaceInfo Detect(string workspacePath)
    {
        string fullPath = BuildServerPathSafety.NormalizePath(workspacePath);
        if (!Directory.Exists(fullPath))
        {
            throw new InvalidOperationException($"目录不存在：{fullPath}");
        }

        bool hasPlastic = Directory.Exists(Path.Combine(fullPath, ".plastic"));
        bool hasGit = Directory.Exists(Path.Combine(fullPath, ".git")) || File.Exists(Path.Combine(fullPath, ".git"));
        if (hasPlastic)
        {
            return DetectPlasticWorkspace(fullPath);
        }

        if (hasGit)
        {
            return DetectGitWorkspace(fullPath);
        }

        throw new InvalidOperationException("所选目录不是 Git 或 Plastic SCM 工作区（未找到 .git 或 .plastic），请选择工作区根目录。");
    }

    private static DetectedWorkspaceInfo DetectPlasticWorkspace(string workspacePath)
    {
        var warnings = new List<string>();
        string selectorPath = Path.Combine(workspacePath, ".plastic", "plastic.selector");
        string selectorText = File.Exists(selectorPath) ? File.ReadAllText(selectorPath) : "";
        string repositorySpec = PlasticRepositorySpec.Normalize(PlasticRepositorySpec.ParseSelectorRepository(selectorText));
        if (string.IsNullOrWhiteSpace(repositorySpec))
        {
            throw new InvalidOperationException("找到 .plastic 目录，但未能从 plastic.selector 读取关联的 Plastic 仓库规格。");
        }

        string currentBranch = PlasticRepositorySpec.NormalizeBranchPath(PlasticRepositorySpec.ParseSelectorBranch(selectorText));
        if (string.IsNullOrWhiteSpace(currentBranch))
        {
            currentBranch = "/main";
            warnings.Add("未能从 plastic.selector 读取当前分支，默认填入 /main");
        }

        return new DetectedWorkspaceInfo(
            "plastic",
            repositorySpec,
            currentBranch,
            [BuildPlasticAllowedPattern(currentBranch)],
            currentBranch,
            GetWorkspaceRoot(workspacePath),
            Path.GetFileName(workspacePath),
            warnings);
    }

    private static DetectedWorkspaceInfo DetectGitWorkspace(string workspacePath)
    {
        var warnings = new List<string>();
        string gitDir = ResolveGitDirectory(workspacePath);
        string configPath = Path.Combine(gitDir, "config");
        string repositoryUrl = ReadGitRemoteUrl(configPath);
        if (string.IsNullOrWhiteSpace(repositoryUrl))
        {
            throw new InvalidOperationException($"Git 工作区未配置远程仓库地址（{configPath} 中缺少 remote url）。");
        }

        string currentBranch = ReadGitCurrentBranch(gitDir);
        if (string.IsNullOrWhiteSpace(currentBranch))
        {
            currentBranch = "main";
            warnings.Add("Git 工作区当前未处于分支上（可能处于 detached HEAD），默认填入 main");
        }

        return new DetectedWorkspaceInfo(
            "git",
            repositoryUrl,
            currentBranch,
            [BuildGitAllowedPattern(currentBranch)],
            currentBranch,
            GetWorkspaceRoot(workspacePath),
            Path.GetFileName(workspacePath),
            warnings);
    }

    private static string ResolveGitDirectory(string workspacePath)
    {
        string dotGitPath = Path.Combine(workspacePath, ".git");
        if (Directory.Exists(dotGitPath))
        {
            return dotGitPath;
        }

        foreach (string line in File.ReadLines(dotGitPath))
        {
            if (!line.StartsWith("gitdir:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string raw = line["gitdir:".Length..].Trim();
            if (raw.Length == 0)
            {
                break;
            }

            return Path.GetFullPath(Path.IsPathRooted(raw) ? raw : Path.Combine(workspacePath, raw));
        }

        throw new InvalidOperationException("发现 .git 文件，但无法解析其指向的 git 目录。");
    }

    private static string ReadGitRemoteUrl(string configPath)
    {
        if (!File.Exists(configPath))
        {
            return "";
        }

        var remoteUrls = new List<(string Name, string Url)>();
        string currentRemote = "";
        foreach (string raw in File.ReadLines(configPath))
        {
            string line = raw.Trim();
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                string section = line[1..^1].Trim();
                Match match = Regex.Match(section, "^remote\\s+\"(.+)\"$", RegexOptions.IgnoreCase);
                currentRemote = match.Success ? match.Groups[1].Value : "";
                continue;
            }

            if (currentRemote.Length == 0 || !line.StartsWith("url", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            int equalsIndex = line.IndexOf('=');
            if (equalsIndex > 0 && line[..equalsIndex].Trim().Equals("url", StringComparison.OrdinalIgnoreCase))
            {
                string url = line[(equalsIndex + 1)..].Trim().Trim('"');
                if (url.Length > 0)
                {
                    remoteUrls.Add((currentRemote, url));
                }
            }
        }

        var origin = remoteUrls.FirstOrDefault(item => item.Name.Equals("origin", StringComparison.OrdinalIgnoreCase));
        return origin.Url ?? remoteUrls.FirstOrDefault().Url ?? "";
    }

    private static string ReadGitCurrentBranch(string gitDir)
    {
        string headPath = Path.Combine(gitDir, "HEAD");
        if (!File.Exists(headPath))
        {
            return "";
        }

        string head = File.ReadAllText(headPath).Trim();
        const string prefix = "ref: refs/heads/";
        return head.StartsWith(prefix, StringComparison.Ordinal) ? head[prefix.Length..].Trim() : "";
    }

    private static string GetWorkspaceRoot(string workspacePath)
    {
        return Path.GetDirectoryName(workspacePath) ?? "";
    }

    private static string BuildPlasticAllowedPattern(string branch)
    {
        string normalized = PlasticRepositorySpec.NormalizeBranchPath(branch);
        string[] segments = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments.Length == 0 ? "/main*" : $"/{segments[0]}*";
    }

    private static string BuildGitAllowedPattern(string branch)
    {
        string value = (branch ?? "").Trim();
        if (value.Length == 0)
        {
            return "main";
        }

        if (value.Equals("main", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("master", StringComparison.OrdinalIgnoreCase))
        {
            return value;
        }

        int slashIndex = value.IndexOf('/');
        return slashIndex > 0 ? value[..slashIndex] + "/*" : value;
    }
}
