using System.Text;

namespace AutomationUnityBuildIOS;

/// <summary>
/// 通过 Unity VCS / Plastic SCM 命令行客户端（cm）同步仓库，替代 Git 同步链路。
/// 复用构建机器上 cm 客户端已有的登录态（SSO 或用户名密码配置），不在配置中保存 Plastic 凭据。
/// </summary>
internal sealed class PlasticRepositoryService(BuildRunContext context)
{
    private BuildConfig _config => context.Config;
    private CliOptions _options => context.Options;
    private BuildPaths _paths => context.Paths;
    private ProcessRunner _processRunner => context.ProcessRunner;
    private BuildLogger _logger => context.Logger;

    public async Task SyncAsync()
    {
        GitRepositoryPolicy.Validate(_config, _logger);
        string cmExecutable = LocateCmForRun();
        string repositorySpec = PlasticRepositorySpec.Normalize(_config.RepositoryUrl);
        string branchSpec = PlasticRepositorySpec.ToBranchSpec(_config.Branch);
        _logger.Info($"Plastic SCM 仓库: {repositorySpec} [{_config.Branch}]");

        if (!IsPlasticWorkspace(_paths.RepositoryRoot))
        {
            EnsureTargetDirectoryCanBeCloned();
            _logger.Info($"Plastic SCM 工作区不存在，准备创建工作区并签出: {_paths.RepositoryRoot}");
            Directory.CreateDirectory(_paths.WorkspaceRoot);
            Directory.CreateDirectory(_paths.RepositoryRoot);
            await CreateWorkspaceAsync(cmExecutable, repositorySpec, branchSpec);
            return;
        }

        _logger.Info($"Plastic SCM 工作区已存在，准备更新: {_paths.RepositoryRoot}");
        string selectorText = await ValidateExistingWorkspaceRepositoryAsync(cmExecutable, repositorySpec);
        await HandleLocalChangesAsync(cmExecutable);

        await UpdateOrSwitchAsync(cmExecutable, branchSpec, selectorText);
    }

    private async Task HandleLocalChangesAsync(string cmExecutable)
    {
        string policy = NormalizeLocalChangesPolicy(_config.LocalChangesPolicy);

        if (_options.DryRun)
        {
            await _processRunner.RunCaptureStdoutAsync(cmExecutable, ["status", "--short", "--noheader"], _paths.RepositoryRoot);
            if (policy == "shelve")
            {
                _logger.Warn("[dry-run] localChangesPolicy=shelve：正式运行检测到本地改动时会先执行 cm shelveset create . --all 搁置，再更新。");
            }
            else if (policy == "prompt")
            {
                _logger.Warn("[dry-run] localChangesPolicy=prompt：正式运行检测到本地改动时会停止打包并提示手动处理。");
            }
            else if (policy == "undo" || (policy.Length == 0 && _config.ResetRepository))
            {
                _logger.Warn("[dry-run] 正式运行检测到本地改动时会执行 cm undo . -r 撤销后再更新（不会删除未受版本控制的文件，例如 Unity Library）。");
                await RunCmAsync(cmExecutable, ["undo", ".", "-r"], _paths.RepositoryRoot);
            }

            return;
        }

        string statusOutput = await _processRunner.RunCaptureStdoutAsync(cmExecutable, ["status", "--short", "--noheader"], _paths.RepositoryRoot);
        List<string> localChanges = ParseStatusOutput(statusOutput);
        if (localChanges.Count == 0)
        {
            _logger.Info("Plastic SCM 工作区没有本地改动。");
            return;
        }

        string sample = FormatChangeSample(localChanges);

        if (policy == "shelve")
        {
            await ShelveLocalChangesAsync(cmExecutable, localChanges, sample);
            return;
        }

        if (policy == "prompt")
        {
            throw new InvalidOperationException(
                $"cm status 检测到 Plastic SCM 工作区存在 {localChanges.Count} 个本地改动；手动任务不会自动撤销或搁置，已停止打包以免丢失打包机上的本地修改。{Environment.NewLine}" +
                $"工作区: {_paths.RepositoryRoot}{Environment.NewLine}" +
                $"本地改动:{Environment.NewLine}{sample}{Environment.NewLine}" +
                $"请在打包机上处理后再重新发起任务:{Environment.NewLine}" +
                $"  1. 需要保留改动：cd 到工作区执行 cm shelveset create . --all（搁置为 shelveset，之后可在 Plastic 客户端恢复）；{Environment.NewLine}" +
                $"  2. 确认可以丢弃：cd 到工作区执行 cm undo . -r（只撤销受控文件的本地改动，不会删除 Unity Library 等未跟踪文件）；{Environment.NewLine}" +
                $"  3. 自动化任务（MCP / Gateway 发起）会自动搁置本地改动后继续。");
        }

        if (policy == "undo" || (policy.Length == 0 && _config.ResetRepository))
        {
            _logger.Warn(
                $"cm status 检测到 {localChanges.Count} 个 Plastic SCM 本地改动，将执行 cm undo . -r 撤销后再更新（不会删除未受版本控制的文件，例如 Unity Library）：{Environment.NewLine}{sample}");
            await RunCmAsync(cmExecutable, ["undo", ".", "-r"], _paths.RepositoryRoot);
            return;
        }

        // localChangesPolicy 留空且 resetRepository=false（保留原有保守行为）
        throw new InvalidOperationException(
            $"cm status 检测到 Plastic SCM 工作区存在 {localChanges.Count} 个本地改动，且 resetRepository=false，已停止打包，避免带着本地改动构建或更新失败。{Environment.NewLine}" +
            $"工作区: {_paths.RepositoryRoot}{Environment.NewLine}" +
            $"本地改动:{Environment.NewLine}{sample}{Environment.NewLine}" +
            $"处理方式:{Environment.NewLine}" +
            $"  1. 推荐把配置里的 resetRepository 改为 true（构建前会自动执行 cm undo . -r 撤销受控文件的本地改动）；{Environment.NewLine}" +
            $"  2. 或在打包机上进入该工作区手动执行 cm undo . -r 清理后重试；{Environment.NewLine}" +
            $"  3. 未受版本控制的私有文件（例如 Unity Library）不会被 cm undo 处理，也不会导致此检查失败。");
    }

    private async Task ShelveLocalChangesAsync(string cmExecutable, IReadOnlyList<string> localChanges, string changeSample)
    {
        string comment = $"AUB auto shelve before build {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss}";
        _logger.Warn(
            $"cm status 检测到 {localChanges.Count} 个 Plastic SCM 本地改动，localChangesPolicy=shelve，先搁置为 shelveset 再更新：{Environment.NewLine}{changeSample}");
        string shelvesetOutput = await _processRunner.RunCaptureStdoutAsync(
            cmExecutable,
            ["shelveset", "create", ".", "--all", $"-c={comment}"],
            _paths.RepositoryRoot);
        if (!string.IsNullOrWhiteSpace(shelvesetOutput))
        {
            _logger.Info("已创建搁置集 (shelveset):" + Environment.NewLine + shelvesetOutput.Trim());
        }

        string afterOutput = await _processRunner.RunCaptureStdoutAsync(cmExecutable, ["status", "--short", "--noheader"], _paths.RepositoryRoot);
        List<string> remaining = ParseStatusOutput(afterOutput);
        if (remaining.Count > 0)
        {
            throw new InvalidOperationException(
                $"Plastic SCM 本地改动搁置后仍检测到 {remaining.Count} 个本地改动，已停止打包。{Environment.NewLine}" +
                $"工作区: {_paths.RepositoryRoot}{Environment.NewLine}" +
                $"剩余改动:{Environment.NewLine}{FormatChangeSample(remaining)}");
        }

        _logger.Info("本地改动已搁置为 shelveset，工作区已恢复干净。");
    }

    private static string NormalizeLocalChangesPolicy(string? value)
    {
        return (value ?? "").Trim().ToLowerInvariant();
    }

    private static List<string> ParseStatusOutput(string output)
    {
        return (output ?? "")
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string FormatChangeSample(IReadOnlyList<string> changes, int maxLines = 10)
    {
        List<string> lines = changes.Take(maxLines).Select(change => $"  - {change}").ToList();
        if (changes.Count > maxLines)
        {
            lines.Add($"  ... 仅显示前 {maxLines} 个，共 {changes.Count} 个本地改动");
        }

        return string.Join(Environment.NewLine, lines);
    }

    private string LocateCmForRun()
    {
        string? configuredCmPath = string.IsNullOrWhiteSpace(_config.PlasticExecutablePath)
            ? null
            : _config.ResolveConfiguredPath(_config.PlasticExecutablePath);
        if (PlasticClientLocator.TryLocate(configuredCmPath, out string executablePath, out string error))
        {
            _logger.Info($"Plastic SCM 客户端: {executablePath}");
            return executablePath;
        }

        if (_options.DryRun)
        {
            _logger.Warn($"[dry-run] {error}");
            return "cm";
        }

        throw new FileNotFoundException(error);
    }

    private static bool IsPlasticWorkspace(string repositoryRoot)
    {
        return Directory.Exists(Path.Combine(repositoryRoot, ".plastic")) ||
               File.Exists(Path.Combine(repositoryRoot, ".plastic", "plastic.selector"));
    }

    private void EnsureTargetDirectoryCanBeCloned()
    {
        if (!Directory.Exists(_paths.RepositoryRoot) ||
            !Directory.EnumerateFileSystemEntries(_paths.RepositoryRoot).Any())
        {
            return;
        }

        _logger.Warn($"目标目录已存在且非空，但没有 .plastic，可能是上次创建工作区中途失败: {_paths.RepositoryRoot}");
        throw new InvalidOperationException(
            $"Plastic SCM 仓库目录已存在但不是有效的工作区（缺少 .plastic），可能是上次同步中途失败。{Environment.NewLine}" +
            $"目录: {_paths.RepositoryRoot}{Environment.NewLine}" +
            "处理方式：删除该目录后重新运行，或手动确认目录内容后删除。");
    }

    private async Task CreateWorkspaceAsync(string cmExecutable, string repositorySpec, string branchSpec)
    {
        string workspaceName = PlasticRepositorySpec.DeriveDirectoryName(repositorySpec);
        if (string.IsNullOrWhiteSpace(workspaceName))
        {
            workspaceName = "UnityPlasticWorkspace";
        }

        if (PlasticRepositorySpec.IsBranchRef(_config.Branch))
        {
            string selectorPath = Path.Combine(
                Path.GetTempPath(),
                $"aub-plastic-selector-{Environment.ProcessId}-{Guid.NewGuid():N}.txt");
            try
            {
                File.WriteAllText(
                    selectorPath,
                    PlasticRepositorySpec.BuildSelector(repositorySpec, branchSpec),
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

                await RunCmAsync(
                    cmExecutable,
                    ["workspace", "create", workspaceName, _paths.RepositoryRoot, repositorySpec, $"--selector={selectorPath}"],
                    _paths.WorkspaceRoot);
            }
            finally
            {
                TryDeleteFile(selectorPath);
            }

            await RunCmAsync(cmExecutable, ["update"], _paths.RepositoryRoot);
            return;
        }

        await RunCmAsync(
            cmExecutable,
            ["workspace", "create", workspaceName, _paths.RepositoryRoot, repositorySpec],
            _paths.WorkspaceRoot);
        await RunCmAsync(cmExecutable, ["switch", branchSpec], _paths.RepositoryRoot);
    }

    private async Task<string> ValidateExistingWorkspaceRepositoryAsync(string cmExecutable, string repositorySpec)
    {
        string selectorText = ReadSelectorText(_paths.RepositoryRoot);
        string actualSpec = PlasticRepositorySpec.ParseSelectorRepository(selectorText);

        if (string.IsNullOrWhiteSpace(actualSpec) && !_options.DryRun)
        {
            string output = await _processRunner.RunCaptureStdoutAsync(cmExecutable, ["showselector"], _paths.RepositoryRoot);
            actualSpec = PlasticRepositorySpec.ParseSelectorRepository(output);
        }

        if (string.IsNullOrWhiteSpace(actualSpec))
        {
            _logger.Warn("未能从 .plastic/plastic.selector 读取工作区关联的仓库，跳过仓库一致性校验。");
            return selectorText;
        }

        string configuredKey = PlasticRepositorySpec.CanonicalKey(repositorySpec);
        string actualKey = PlasticRepositorySpec.CanonicalKey(actualSpec);
        if (string.Equals(configuredKey, actualKey, StringComparison.OrdinalIgnoreCase))
        {
            _logger.Info("Plastic SCM 工作区关联的仓库与配置一致。");
            return selectorText;
        }

        throw new InvalidOperationException(
            $"已有工作区目录关联的 Plastic SCM 仓库与配置不一致，已停止打包，避免打错项目。{Environment.NewLine}" +
            $"仓库目录: {_paths.RepositoryRoot}{Environment.NewLine}" +
            $"配置仓库: {repositorySpec}{Environment.NewLine}" +
            $"当前仓库: {actualSpec}{Environment.NewLine}" +
            "处理方式：修改配置里的 projectDirectoryName 使用新的目录，或手动确认后删除/重命名旧仓库目录。");
    }

    private async Task UpdateOrSwitchAsync(string cmExecutable, string branchSpec, string selectorText)
    {
        bool isBranchRef = PlasticRepositorySpec.IsBranchRef(_config.Branch);
        string currentBranch = PlasticRepositorySpec.ParseSelectorBranch(selectorText);
        string targetBranch = PlasticRepositorySpec.NormalizeBranchPath(_config.Branch);
        bool sameBranch = isBranchRef &&
                          !string.IsNullOrWhiteSpace(currentBranch) &&
                          string.Equals(currentBranch, targetBranch, StringComparison.OrdinalIgnoreCase);

        if (sameBranch)
        {
            _logger.Info($"Plastic SCM 工作区已在分支 {currentBranch}，执行 cm update 获取最新变更集。");
            await RunCmAsync(cmExecutable, ["update"], _paths.RepositoryRoot);
            return;
        }

        _logger.Info($"Plastic SCM 切换工作区到 {branchSpec} 并更新内容。");
        await RunCmAsync(cmExecutable, ["switch", branchSpec], _paths.RepositoryRoot);
    }

    private static string ReadSelectorText(string repositoryRoot)
    {
        string selectorPath = Path.Combine(repositoryRoot, ".plastic", "plastic.selector");
        if (File.Exists(selectorPath))
        {
            try
            {
                return File.ReadAllText(selectorPath);
            }
            catch
            {
            }
        }

        return "";
    }

    private async Task RunCmAsync(string cmExecutable, IReadOnlyList<string> args, string workingDirectory)
    {
        var environment = new Dictionary<string, string>(_config.Environment, StringComparer.OrdinalIgnoreCase);
        try
        {
            await _processRunner.RunAsync(cmExecutable, args, workingDirectory, environment: environment);
        }
        catch (InvalidOperationException ex) when (PlasticAuthFailureDetector.IsAuthFailure(ex.Message))
        {
            string stderrSummary = GitAuthFailureDetector.ExtractStderrSummary(ex.Message);
            throw new InvalidOperationException(
                $"Plastic SCM 认证失败：构建机器上的 Unity VCS / Plastic SCM 客户端可能未登录或登录已过期。{Environment.NewLine}" +
                $"仓库: {PlasticRepositorySpec.Normalize(_config.RepositoryUrl)}{Environment.NewLine}" +
                $"分支: {_config.Branch}{Environment.NewLine}" +
                $"原始错误: {stderrSummary}{Environment.NewLine}" +
                $"解决方法:{Environment.NewLine}" +
                $"  1. 在构建机器上以与 BuildServer 相同的系统用户登录 Plastic SCM / Unity Version Control 客户端{Environment.NewLine}" +
                $"  2. 确认该账号对目标仓库有读取权限{Environment.NewLine}" +
                $"  3. 在构建机器上执行 cm find repository 验证登录状态与仓库可见性",
                ex);
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
        }
    }
}

internal static class PlasticAuthFailureDetector
{
    private static readonly string[] AuthFailurePatterns =
    [
        "Authentication failed",
        "Authentication error",
        "authentication required",
        "not authenticated",
        "You are not logged in",
        "Login failed",
        "Invalid credentials",
        "Invalid username or password",
        "The user name or password is incorrect",
        "User not found",
        "Access denied",
        "Permission denied",
        "not authorized",
        "not have permissions",
        "doesn't have permissions",
        "requires authentication",
        "身份验证失败",
        "认证失败",
        "用户名或密码不正确",
        "用户名或密码错误",
        "没有权限",
        "未登录",
        "登录失败",
        "权限不足"
    ];

    public static bool IsAuthFailure(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return false;
        }

        foreach (string pattern in AuthFailurePatterns)
        {
            if (message.Contains(pattern, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
