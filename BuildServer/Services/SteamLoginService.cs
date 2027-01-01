using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using AutomationUnityBuildIOS;
using BuildServer.Persistence;
using BuildServer.Security;

namespace BuildServer.Services;

public sealed record SteamLoginResult(string SessionId, string State, string Message);

public sealed class SteamLoginService(
    JsonDatabase database,
    BuildServerOptions options,
    IWebHostEnvironment environment,
    ILogger<SteamLoginService> logger) : IDisposable
{
    public const string StateStarting = "starting";
    public const string StateAwaitingCode = "awaiting_code";
    public const string StateAwaitingConfirm = "awaiting_confirm";
    public const string StateProcessing = "processing";
    public const string StateSuccess = "success";
    public const string StateFailed = "failed";
    public const string StateExpired = "expired";

    private static readonly TimeSpan SessionLifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan StartWait = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan SubmitWait = TimeSpan.FromSeconds(60);

    private readonly ConcurrentDictionary<string, SteamLoginSession> _sessions = new(StringComparer.Ordinal);

    public async Task<SteamLoginResult> StartAsync(
        string? username,
        string? password,
        string? steamCmdPath,
        CancellationToken cancellationToken = default)
    {
        string trimmedUsername = (username ?? "").Trim();
        string rawPassword = password ?? "";
        string trimmedSteamCmdPath = (steamCmdPath ?? "").Trim();
        SteamSettingsRecord? savedSettings = await database.ReadAsync(db => db.SteamSettings);
        if (trimmedUsername.Length == 0 && savedSettings is not null)
        {
            trimmedUsername = (savedSettings.Username ?? "").Trim();
        }

        if (string.IsNullOrWhiteSpace(trimmedUsername))
        {
            throw new InvalidOperationException("请先在「Steam 管理」中填写 Steam 账号。");
        }

        if (string.IsNullOrWhiteSpace(rawPassword) &&
            savedSettings is not null &&
            string.Equals((savedSettings.Username ?? "").Trim(), trimmedUsername, StringComparison.OrdinalIgnoreCase))
        {
            rawPassword = savedSettings.Password ?? "";
        }

        if (string.IsNullOrWhiteSpace(rawPassword))
        {
            throw new InvalidOperationException("请填写 Steam 密码。首次登录需要用它向 Steam 请求验证码。");
        }

        string effectiveSteamCmdPath = trimmedSteamCmdPath.Length == 0
            ? (savedSettings?.SteamCmdPath ?? "").Trim()
            : trimmedSteamCmdPath;

        CleanupExpired();

        AutomationToolSettingsRecord? toolSettings = await database.ReadAsync(db => db.AutomationToolSettings);
        AutomationCommand command = AutomationToolLocator.TryLocateWithSettings(toolSettings, options, environment)
            ?? throw new InvalidOperationException("找不到 AutomationUnityBuildIOS 打包工具，无法启动 Steam 登录。请在系统设置中配置 CLI 路径。");

        var startInfo = new ProcessStartInfo
        {
            FileName = command.FileName,
            WorkingDirectory = command.WorkingDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardInputEncoding = Encoding.UTF8,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (string arg in command.PrefixArgs)
        {
            startInfo.ArgumentList.Add(arg);
        }

        startInfo.ArgumentList.Add("steam-login");
        startInfo.Environment[SteamLoginProtocol.UsernameEnvironmentVariable] = trimmedUsername;
        startInfo.Environment[SteamLoginProtocol.PasswordEnvironmentVariable] = rawPassword;
        startInfo.Environment[SteamLoginProtocol.SteamCmdPathEnvironmentVariable] = effectiveSteamCmdPath;
        startInfo.Environment[SteamLoginProtocol.ProtocolEnvironmentVariable] = "1";

        var session = new SteamLoginSession(Ids.New("steamlogin"), startInfo, logger);
        _sessions[session.Id] = session;
        try
        {
            session.Start();
        }
        catch
        {
            session.Dispose();
            _sessions.TryRemove(session.Id, out _);
            throw;
        }

        await WaitUntilAsync(() => session.State != StateStarting || session.HasExited, StartWait, cancellationToken);
        return session.ToResult();
    }

    public async Task<SteamLoginResult> SubmitCodeAsync(
        string? sessionId,
        string? code,
        CancellationToken cancellationToken = default)
    {
        string trimmedCode = (code ?? "").Trim();
        if (string.IsNullOrWhiteSpace(trimmedCode))
        {
            throw new InvalidOperationException("请输入 Steam Guard 验证码。");
        }

        CleanupExpired();
        if (string.IsNullOrWhiteSpace(sessionId) || !_sessions.TryGetValue(sessionId, out SteamLoginSession? session))
        {
            throw new InvalidOperationException("登录会话已失效，请重新发送验证码。");
        }

        session.WriteCode(trimmedCode);
        await WaitUntilAsync(() => session.IsTerminal || session.HasExited, SubmitWait, cancellationToken);
        if (session.HasExited && !session.IsTerminal)
        {
            await Task.Delay(200, cancellationToken);
        }

        return session.ToResult();
    }

    public SteamLoginResult GetStatus(string? sessionId)
    {
        CleanupExpired();
        if (string.IsNullOrWhiteSpace(sessionId) || !_sessions.TryGetValue(sessionId, out SteamLoginSession? session))
        {
            return new SteamLoginResult(sessionId ?? "", StateExpired, "登录会话已失效，请重新发送验证码。");
        }

        return session.ToResult();
    }

    public void Dispose()
    {
        foreach (string key in _sessions.Keys.ToArray())
        {
            if (_sessions.TryRemove(key, out SteamLoginSession? session))
            {
                session.Dispose();
            }
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition, TimeSpan timeout, CancellationToken cancellationToken)
    {
        DateTime deadline = DateTime.UtcNow + timeout;
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(100, cancellationToken);
        }
    }

    private void CleanupExpired()
    {
        DateTimeOffset cutoff = DateTimeOffset.UtcNow - SessionLifetime;
        foreach ((string id, SteamLoginSession session) in _sessions)
        {
            if (session.IsExpired(cutoff) && _sessions.TryRemove(id, out _))
            {
                session.Dispose();
            }
        }
    }

    private sealed class SteamLoginSession : IDisposable
    {
        private readonly Process _process;
        private readonly ILogger _logger;
        private readonly object _lock = new();
        private readonly StringBuilder _output = new();
        private readonly StringBuilder _lineBuffer = new();
        private Task _stdoutTask = Task.CompletedTask;
        private Task _stderrTask = Task.CompletedTask;
        private string _state = StateStarting;
        private string _message = "正在准备 steamcmd（首次会自动下载并初始化）…";
        private DateTimeOffset _lastActivityAt = DateTimeOffset.UtcNow;

        public SteamLoginSession(string id, ProcessStartInfo startInfo, ILogger logger)
        {
            Id = id;
            _logger = logger;
            _process = new Process { StartInfo = startInfo };
        }

        public string Id { get; }

        public bool HasExited
        {
            get
            {
                try
                {
                    return _process.HasExited;
                }
                catch
                {
                    return true;
                }
            }
        }

        public string State
        {
            get
            {
                lock (_lock)
                {
                    return _state;
                }
            }
        }

        public bool IsTerminal
        {
            get
            {
                lock (_lock)
                {
                    return _state is StateSuccess or StateFailed or StateExpired;
                }
            }
        }

        public SteamLoginResult ToResult()
        {
            lock (_lock)
            {
                return new SteamLoginResult(Id, _state, _message);
            }
        }

        public bool IsExpired(DateTimeOffset cutoff)
        {
            lock (_lock)
            {
                return _lastActivityAt < cutoff;
            }
        }

        public void Start()
        {
            if (!_process.Start())
            {
                throw new InvalidOperationException("无法启动 Steam 登录进程。");
            }

            _stdoutTask = Task.Run(() => PumpAsync(_process.StandardOutput));
            _stderrTask = Task.Run(() => PumpAsync(_process.StandardError));
            _ = Task.Run(WatchExitAsync);
        }

        public void WriteCode(string code)
        {
            lock (_lock)
            {
                if (_state == StateExpired)
                {
                    throw new InvalidOperationException("登录会话已超时，请重新发送验证码。");
                }

                if (_state != StateAwaitingCode)
                {
                    throw new InvalidOperationException("当前会话不在等待验证码状态，请重新发送验证码。");
                }

                _state = StateProcessing;
                _message = "正在提交验证码…";
                _lastActivityAt = DateTimeOffset.UtcNow;
            }

            try
            {
                _process.StandardInput.WriteLine(code);
                _process.StandardInput.Flush();
            }
            catch (Exception ex)
            {
                lock (_lock)
                {
                    _state = StateFailed;
                    _message = $"无法向 steamcmd 提交验证码: {ex.Message}";
                }

                throw new InvalidOperationException("无法向 steamcmd 提交验证码，请重新发送验证码。", ex);
            }
        }

        public void Dispose()
        {
            try
            {
                if (!_process.HasExited)
                {
                    _process.Kill(entireProcessTree: true);
                }
            }
            catch
            {
            }

            try
            {
                _process.Dispose();
            }
            catch
            {
            }
        }

        private async Task WatchExitAsync()
        {
            try
            {
                await _process.WaitForExitAsync();
            }
            catch
            {
            }

            try
            {
                await Task.WhenAll(_stdoutTask, _stderrTask);
            }
            catch
            {
            }

            int exitCode = 0;
            try
            {
                exitCode = _process.ExitCode;
            }
            catch
            {
            }

            lock (_lock)
            {
                _lastActivityAt = DateTimeOffset.UtcNow;
                if (_state is not (StateSuccess or StateFailed or StateExpired))
                {
                    if (exitCode == 0 && !LooksLikeFailure(_output.ToString()))
                    {
                        _state = StateSuccess;
                        _message = "Steam 登录成功，登录令牌已缓存，后续上传无需验证码。";
                    }
                    else
                    {
                        _state = StateFailed;
                        _message = $"Steam 登录失败: {SummarizeFailure(exitCode)}";
                    }
                }
            }
        }

        private async Task PumpAsync(StreamReader reader)
        {
            char[] buffer = new char[512];
            while (true)
            {
                int read;
                try
                {
                    read = await reader.ReadAsync(buffer.AsMemory(0, buffer.Length));
                }
                catch
                {
                    break;
                }

                if (read <= 0)
                {
                    break;
                }

                string chunk = new string(buffer, 0, read);
                List<(string EventName, string Detail)> events = [];
                lock (_lock)
                {
                    _output.Append(chunk);
                    if (_output.Length > 20000)
                    {
                        _output.Remove(0, _output.Length - 20000);
                    }

                    _lineBuffer.Append(chunk);
                    _lastActivityAt = DateTimeOffset.UtcNow;
                    while (true)
                    {
                        string buffered = _lineBuffer.ToString();
                        int newlineIndex = buffered.IndexOfAny(['\r', '\n']);
                        if (newlineIndex < 0)
                        {
                            if (_lineBuffer.Length > 4096)
                            {
                                _lineBuffer.Remove(0, _lineBuffer.Length - 2048);
                            }

                            break;
                        }

                        string line = buffered[..newlineIndex];
                        int consume = newlineIndex + 1;
                        if (buffered[newlineIndex] == '\r' && consume < buffered.Length && buffered[consume] == '\n')
                        {
                            consume++;
                        }

                        _lineBuffer.Remove(0, consume);
                        if (SteamLoginProtocol.TryParseLine(line, out string eventName, out string detail))
                        {
                            events.Add((eventName, detail));
                        }
                        else if (!string.IsNullOrWhiteSpace(line))
                        {
                            _logger.LogDebug("steam-login: {Line}", line.Trim());
                        }
                    }
                }

                foreach ((string eventName, string detail) in events)
                {
                    ApplyProtocolEvent(eventName, detail);
                }
            }
        }

        private void ApplyProtocolEvent(string eventName, string detail)
        {
            lock (_lock)
            {
                _lastActivityAt = DateTimeOffset.UtcNow;
                switch (eventName)
                {
                    case SteamLoginProtocol.EventAwaitingCode:
                        if (_state is StateStarting or StateProcessing)
                        {
                            _state = StateAwaitingCode;
                            _message = "已触发 Steam Guard：请查收邮箱验证码，或填写 Steam 手机令牌码；若手机 App 显示登录确认，请直接确认。";
                        }

                        break;
                    case SteamLoginProtocol.EventAwaitingConfirm:
                        if (_state is not (StateSuccess or StateFailed or StateExpired))
                        {
                            _state = StateAwaitingConfirm;
                            _message = "请在 Steam 手机 App 中确认登录，确认后会自动完成。";
                        }

                        break;
                    case SteamLoginProtocol.EventSuccess:
                        if (_state is not (StateFailed or StateExpired))
                        {
                            _state = StateSuccess;
                            _message = "Steam 登录成功，登录令牌已缓存，后续上传无需验证码。";
                        }

                        break;
                    case SteamLoginProtocol.EventFailed:
                        _state = StateFailed;
                        _message = string.IsNullOrWhiteSpace(detail) ? "Steam 登录失败。" : $"Steam 登录失败: {detail}";
                        break;
                }
            }
        }

        private static bool LooksLikeFailure(string output)
        {
            return output.Contains("FAILED", StringComparison.OrdinalIgnoreCase) ||
                   output.Contains("Invalid Password", StringComparison.OrdinalIgnoreCase) ||
                   output.Contains("Invalid Login Auth Code", StringComparison.OrdinalIgnoreCase);
        }

        private string SummarizeFailure(int exitCode)
        {
            string[] lines = _output.ToString()
                .Replace('\r', '\n')
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            string? line = lines.FirstOrDefault(item =>
                item.Contains("FAILED", StringComparison.OrdinalIgnoreCase) ||
                item.Contains("Invalid", StringComparison.OrdinalIgnoreCase) ||
                item.Contains("Denied", StringComparison.OrdinalIgnoreCase));
            line ??= lines.LastOrDefault();
            if (string.IsNullOrWhiteSpace(line))
            {
                return $"退出码 {exitCode}";
            }

            string singleLine = new(line.Select(ch => char.IsControl(ch) ? ' ' : ch).ToArray());
            singleLine = singleLine.Trim();
            return singleLine.Length <= 240 ? singleLine : singleLine[..240] + "…";
        }
    }
}
