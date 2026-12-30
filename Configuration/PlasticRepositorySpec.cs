using System.Text;
using System.Text.RegularExpressions;

namespace AutomationUnityBuildIOS;

/// <summary>
/// Unity VCS / Plastic SCM（含团结 DevOps 云端 Plastic 仓库）的仓库规格、分支引用与工作区选择器解析。
/// 仓库规格格式：仓库名@服务器，例如 Notanote@tj_6c98aeac_9a28_4a5c_88f5_90db1804437e@cloud.cn 或 repo@server:8084。
/// 同时被 BuildServer 通过 csproj Link 方式复用，保持独立、不依赖其它类型。
/// </summary>
internal static class PlasticRepositorySpec
{
    private static readonly Regex RepositoryNamePattern = new(@"^[A-Za-z0-9._-]+$", RegexOptions.Compiled);
    private static readonly Regex ServerPattern = new(@"^[A-Za-z0-9._-]+(@[A-Za-z0-9._-]+)*(:[0-9]{1,5})?$", RegexOptions.Compiled);
    private static readonly Regex SelectorRepositoryRegex = new(@"\brep\s+""?([^""\r\n]+)""?", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex SelectorSmartBranchRegex = new(@"\bsmartbranch\s+""?([^""\r\n]+)""?", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static string Normalize(string? value)
    {
        string normalized = (value ?? "").Trim();
        int openIndex = normalized.LastIndexOf('(');
        int closeIndex = normalized.LastIndexOf(')');
        if (openIndex > 0 && closeIndex > openIndex)
        {
            string candidate = normalized[(openIndex + 1)..closeIndex].Trim();
            if (candidate.Length > 0)
            {
                normalized = candidate;
            }
        }

        normalized = TrimQuotes(normalized);
        if (normalized.StartsWith("rep:", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized[4..].Trim();
        }

        normalized = TrimQuotes(normalized).TrimEnd('/');
        return TrimQuotes(normalized);
    }

    /// <summary>解析 Plastic 存储库规格，仓库名与服务器（含云端组织，例如 org@cloud.cn 或 host:8084）。</summary>
    public static bool TryParse(string? value, out string repository, out string server)
    {
        repository = "";
        server = "";
        string normalized = Normalize(value);
        if (normalized.Length == 0 ||
            normalized.Any(char.IsWhiteSpace) ||
            normalized.Contains('[') ||
            normalized.Contains(']'))
        {
            return false;
        }

        int atIndex = normalized.IndexOf('@');
        if (atIndex <= 0 || atIndex >= normalized.Length - 1)
        {
            return false;
        }

        string repositoryPart = normalized[..atIndex];
        string serverPart = normalized[(atIndex + 1)..];
        if (!RepositoryNamePattern.IsMatch(repositoryPart) ||
            serverPart.IndexOfAny(['/', '\\']) >= 0 ||
            !ServerPattern.IsMatch(serverPart))
        {
            return false;
        }

        string host = HostFromServerPart(serverPart);
        if (string.IsNullOrWhiteSpace(host) || host.StartsWith('.') || host.EndsWith('.'))
        {
            return false;
        }

        repository = repositoryPart;
        server = serverPart;
        return true;
    }

    public static string CanonicalKey(string? value)
    {
        return Normalize(value).ToLowerInvariant();
    }

    /// <summary>服务器 Host（去掉组织层与端口），用于 BuildServer 仓库白名单校验。</summary>
    public static string ServerHost(string? value)
    {
        return TryParse(value, out _, out string server) ? HostFromServerPart(server) : "";
    }

    /// <summary>从仓库规格推断工作区目录名，例如 Notanote@tj_xxx@cloud.cn → Notanote。</summary>
    public static string DeriveDirectoryName(string? value)
    {
        string normalized = Normalize(value);
        int atIndex = normalized.IndexOf('@');
        string repositoryName = atIndex > 0 ? normalized[..atIndex] : normalized;
        if (atIndex <= 0)
        {
            int slashIndex = Math.Max(
                repositoryName.LastIndexOf('/'),
                Math.Max(repositoryName.LastIndexOf('\\'), repositoryName.LastIndexOf(':')));
            if (slashIndex >= 0)
            {
                repositoryName = repositoryName[(slashIndex + 1)..];
            }

            if (repositoryName.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
            {
                repositoryName = repositoryName[..^4];
            }
        }

        string sanitized = new(repositoryName
            .Select(ch => char.IsLetterOrDigit(ch) || ch is '.' or '_' or '-' ? ch : '_')
            .ToArray());
        return sanitized.Trim('.', '_', '-', ' ');
    }

    /// <summary>分支引用是否指向分支（而不是变更集/标签/搁置集）。</summary>
    public static bool IsBranchRef(string? branch)
    {
        string value = (branch ?? "").Trim();
        if (value.Length == 0)
        {
            return false;
        }

        return !value.StartsWith("cs:", StringComparison.OrdinalIgnoreCase) &&
               !value.StartsWith("lb:", StringComparison.OrdinalIgnoreCase) &&
               !value.StartsWith("sh:", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>把配置里的分支写法转换为 cm switch 可用的对象规格，例如 /main/Release 3.X/Patch → br:/main/Release 3.X/Patch。</summary>
    public static string ToBranchSpec(string? branch)
    {
        string value = (branch ?? "").Trim();
        if (value.Length == 0)
        {
            return "";
        }

        if (value.StartsWith("br:", StringComparison.OrdinalIgnoreCase))
        {
            return "br:" + NormalizeBranchPath(value[3..]);
        }

        if (value.StartsWith("cs:", StringComparison.OrdinalIgnoreCase))
        {
            return "cs:" + value[3..].Trim();
        }

        if (value.StartsWith("lb:", StringComparison.OrdinalIgnoreCase))
        {
            return "lb:" + value[3..].Trim();
        }

        if (value.StartsWith("sh:", StringComparison.OrdinalIgnoreCase))
        {
            return "sh:" + value[3..].Trim();
        }

        return "br:" + NormalizeBranchPath(value);
    }

    /// <summary>分支路径标准化：去掉 br: 前缀并保证以 / 开头（Plastic 分支路径形如 /main/Release 3.X/Patch）。</summary>
    public static string NormalizeBranchPath(string? branch)
    {
        string value = (branch ?? "").Trim();
        if (value.StartsWith("br:", StringComparison.OrdinalIgnoreCase))
        {
            value = value[3..].Trim();
        }

        if (value.Length == 0)
        {
            return "";
        }

        return value.StartsWith('/') ? value : "/" + value;
    }

    /// <summary>生成与 Plastic 客户端一致的 .plastic/plastic.selector 内容。</summary>
    public static string BuildSelector(string repositorySpec, string branch)
    {
        string spec = Normalize(repositorySpec);
        string branchPath = NormalizeBranchPath(branch);
        var builder = new StringBuilder();
        builder.Append("rep \"").Append(spec).AppendLine("\"");
        builder.AppendLine("  path \"/\"");
        builder.Append("    smartbranch \"").Append(branchPath).AppendLine("\"");
        return builder.ToString();
    }

    /// <summary>从 plastic.selector 内容或 cm showselector 输出中提取仓库规格。</summary>
    public static string ParseSelectorRepository(string? selectorText)
    {
        if (string.IsNullOrWhiteSpace(selectorText))
        {
            return "";
        }

        Match match = SelectorRepositoryRegex.Match(selectorText);
        return match.Success ? match.Groups[1].Value.Trim() : "";
    }

    /// <summary>从 plastic.selector 内容或 cm showselector 输出中提取 smartbranch 分支路径。</summary>
    public static string ParseSelectorBranch(string? selectorText)
    {
        if (string.IsNullOrWhiteSpace(selectorText))
        {
            return "";
        }

        Match match = SelectorSmartBranchRegex.Match(selectorText);
        return match.Success ? NormalizeBranchPath(match.Groups[1].Value) : "";
    }

    private static string HostFromServerPart(string serverPart)
    {
        string withoutPort = serverPart;
        int colonIndex = withoutPort.LastIndexOf(':');
        if (colonIndex > 0 && withoutPort[(colonIndex + 1)..].All(char.IsDigit))
        {
            withoutPort = withoutPort[..colonIndex];
        }

        int atIndex = withoutPort.LastIndexOf('@');
        string host = atIndex >= 0 ? withoutPort[(atIndex + 1)..] : withoutPort;
        return host.Trim().ToLowerInvariant();
    }

    private static string TrimQuotes(string value)
    {
        string trimmed = value.Trim();
        while (trimmed.Length >= 2 &&
               ((trimmed[0] == '"' && trimmed[^1] == '"') || (trimmed[0] == '\'' && trimmed[^1] == '\'')))
        {
            trimmed = trimmed[1..^1].Trim();
        }

        return trimmed;
    }
}
