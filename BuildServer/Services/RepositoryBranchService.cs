using System.Diagnostics;
using System.Text;
using AutomationUnityBuildIOS;

namespace BuildServer.Services;

public sealed record RepositoryBranchesRequest(string? RepositoryType, string? RepositoryUrl);

public sealed record RepositoryBranchesResult(IReadOnlyList<string> Branches, IReadOnlyList<string> Labels, string Error);

/// <summary>
/// 查询远程仓库可用的分支 / 标签列表，供后台表单下拉选择。复用 BuildServer 运行账号下的 git / cm 登录态。
/// </summary>
public static class RepositoryBranchService
{
    private static readonly TimeSpan QueryTimeout = TimeSpan.FromSeconds(45);

    public static async Task<RepositoryBranchesResult> ListAsync(
        string repositoryType,
        string repositoryUrl,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return RepositoryTypes.IsPlastic(repositoryType)
                ? await ListPlasticRefsAsync(repositoryUrl, cancellationToken)
                : await ListGitBranchesAsync(repositoryUrl, cancellationToken);
        }
        catch (TimeoutException ex)
        {
            return new RepositoryBranchesResult([], [], ex.Message);
        }
        catch (Exception ex)
        {
            return new RepositoryBranchesResult([], [], $"获取分支/标签列表失败: {ex.Message}");
        }
    }

    private static async Task<RepositoryBranchesResult> ListPlasticRefsAsync(string repositoryUrl, CancellationToken cancellationToken)
    {
        if (!PlasticClientLocator.TryLocate(null, out string cmExecutable, out string locateError))
        {
            return new RepositoryBranchesResult([], [], locateError);
        }

        string repositorySpec = PlasticRepositorySpec.Normalize(repositoryUrl);

        (int branchExit, string branchOut, string branchErr) = await RunProcessAsync(
            cmExecutable,
            ["find", "branch", "on", "repository", $"'{repositorySpec}'", "--format={name}", "--nototal"],
            environment: null,
            cancellationToken);
        if (branchExit != 0)
        {
            string detail = DescribeFailure(branchErr, branchOut);
            string message = LooksLikeAuthFailure(detail)
                ? "获取 Plastic 分支失败：cm 未登录或登录已过期，请在运行 BuildServer 的系统用户下登录 Unity VCS / Plastic SCM 客户端后重试。" + Environment.NewLine + detail
                : $"获取 Plastic 分支失败:{Environment.NewLine}{detail}";
            return new RepositoryBranchesResult([], [], message);
        }

        List<string> branches = SplitLines(branchOut)
            .Where(line => line.StartsWith('/'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(line => line, StringComparer.OrdinalIgnoreCase)
            .ToList();

        (int labelExit, string labelOut, string labelErr) = await RunProcessAsync(
            cmExecutable,
            ["find", "label", "on", "repository", $"'{repositorySpec}'", "--format={name}", "--nototal"],
            environment: null,
            cancellationToken);

        List<string> labels = [];
        string error = "";
        if (labelExit != 0)
        {
            error = "获取 Plastic 标签失败:" + Environment.NewLine + DescribeFailure(labelErr, labelOut);
        }
        else
        {
            labels = SplitLines(labelOut)
                .Where(line => !line.StartsWith("总计", StringComparison.OrdinalIgnoreCase) &&
                               !line.StartsWith("Total", StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(line => line, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        if (branches.Count == 0 && labels.Count == 0 && string.IsNullOrEmpty(error))
        {
            error = "仓库没有返回任何 Plastic 分支或标签。";
        }

        return new RepositoryBranchesResult(branches, labels, error);
    }

    private static async Task<RepositoryBranchesResult> ListGitBranchesAsync(string repositoryUrl, CancellationToken cancellationToken)
    {
        List<string> args = ["ls-remote", "--heads", repositoryUrl];
        var environment = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["GIT_TERMINAL_PROMPT"] = "0"
        };

        (int exitCode, string stdout, string stderr) = await RunProcessAsync("git", args, environment, cancellationToken);
        if (exitCode != 0)
        {
            return new RepositoryBranchesResult([], [], $"获取 Git 分支失败:{Environment.NewLine}{DescribeFailure(stderr, stdout)}");
        }

        const string headPrefix = "refs/heads/";
        List<string> branches = [];
        foreach (string line in SplitLines(stdout))
        {
            int tabIndex = line.IndexOf('\t');
            if (tabIndex < 0)
            {
                continue;
            }

            string refName = line[(tabIndex + 1)..].Trim();
            if (refName.StartsWith(headPrefix, StringComparison.Ordinal))
            {
                branches.Add(refName[headPrefix.Length..]);
            }
        }

        branches = branches
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(branch => branch, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return branches.Count > 0
            ? new RepositoryBranchesResult(branches, [], "")
            : new RepositoryBranchesResult([], [], "仓库没有返回任何 Git 分支。");
    }

    private static IEnumerable<string> SplitLines(string? text)
    {
        return (text ?? "").Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static string DescribeFailure(string stderr, string stdout)
    {
        string raw = string.IsNullOrWhiteSpace(stderr) ? stdout : stderr;
        string[] lines = SplitLines(raw).TakeLast(6).ToArray();
        return lines.Length > 0 ? string.Join(" | ", lines) : "（无错误输出）";
    }

    private static bool LooksLikeAuthFailure(string detail)
    {
        return detail.Contains("authentication", StringComparison.OrdinalIgnoreCase) ||
               detail.Contains("not logged", StringComparison.OrdinalIgnoreCase) ||
               detail.Contains("invalid credentials", StringComparison.OrdinalIgnoreCase) ||
               detail.Contains("access denied", StringComparison.OrdinalIgnoreCase) ||
               detail.Contains("permission denied", StringComparison.OrdinalIgnoreCase) ||
               detail.Contains("未登录", StringComparison.OrdinalIgnoreCase) ||
               detail.Contains("认证失败", StringComparison.OrdinalIgnoreCase) ||
               detail.Contains("身份验证失败", StringComparison.OrdinalIgnoreCase) ||
               detail.Contains("没有权限", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<(int ExitCode, string StdOut, string StdErr)> RunProcessAsync(
        string fileName,
        IReadOnlyList<string> args,
        IReadOnlyDictionary<string, string>? environment,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (string arg in args)
        {
            startInfo.ArgumentList.Add(arg);
        }

        if (environment is not null)
        {
            foreach ((string key, string value) in environment)
            {
                startInfo.Environment[key] = value;
            }
        }

        using var process = new Process { StartInfo = startInfo };
        if (!process.Start())
        {
            throw new InvalidOperationException($"无法启动进程: {fileName}");
        }

        Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        Task<string> stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(QueryTimeout);
        try
        {
            await process.WaitForExitAsync(timeoutCts.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            TryKill(process);
            throw new TimeoutException($"查询仓库分支/标签超时（{QueryTimeout.TotalSeconds:0} 秒），请检查网络或仓库访问凭据。");
        }

        string stdout = await stdoutTask;
        string stderr = await stderrTask;
        return (process.ExitCode, stdout, stderr);
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
        }
    }
}
