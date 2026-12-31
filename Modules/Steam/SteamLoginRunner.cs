using System.Diagnostics;
using System.Text;

namespace AutomationUnityBuildIOS;

internal enum SteamLoginPromptKind
{
    None,
    Code,
    Confirm
}

internal sealed record SteamLoginRunResult(bool Success, string Message, string Output);

internal static class SteamLoginOutputAnalyzer
{
    private static readonly string[] ConfirmPromptMarkers =
    [
        "confirm the login in your steam mobile app",
        "confirm the login in steam mobile app",
        "confirm the login in the steam mobile app",
        "please confirm the login in your steam mobile app",
        "confirm the login on your steam mobile app"
    ];

    private static readonly string[] CodePromptMarkers =
    [
        "steam guard code",
        "set_steam_guard_code",
        "not been authenticated for your account using steam guard",
        "enter the steam guard code"
    ];

    private static readonly string[] SuccessMarkers =
    [
        "waiting for user info...ok",
        "waiting for client config...ok",
        "logged in ok",
        "logged in successfully"
    ];

    private static readonly string[] FailureMarkers =
    [
        "failed (",
        "failed to log in",
        "invalid password",
        "invalid login auth code",
        "invalid guard code",
        "steam guard code incorrect",
        "account login denied",
        "rate limit exceeded",
        "no connection"
    ];

    public static SteamLoginPromptKind DetectPrompt(string? output)
    {
        if (string.IsNullOrEmpty(output))
        {
            return SteamLoginPromptKind.None;
        }

        if (ConfirmPromptMarkers.Any(marker => output.Contains(marker, StringComparison.OrdinalIgnoreCase)))
        {
            return SteamLoginPromptKind.Confirm;
        }

        if (CodePromptMarkers.Any(marker => output.Contains(marker, StringComparison.OrdinalIgnoreCase)))
        {
            return SteamLoginPromptKind.Code;
        }

        return SteamLoginPromptKind.None;
    }

    public static bool LooksLikeSuccess(string? output)
    {
        return !string.IsNullOrEmpty(output) &&
               SuccessMarkers.Any(marker => output.Contains(marker, StringComparison.OrdinalIgnoreCase));
    }

    public static bool LooksLikeFailure(string? output)
    {
        return !string.IsNullOrEmpty(output) &&
               FailureMarkers.Any(marker => output.Contains(marker, StringComparison.OrdinalIgnoreCase));
    }

    public static string SummarizeFailure(string? output, int exitCode)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return $"steamcmd 退出码 {exitCode}，没有输出。";
        }

        string[] lines = output
            .Replace('\r', '\n')
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string? failureLine = lines.FirstOrDefault(line =>
            line.Contains("FAILED", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("Invalid", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("Denied", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("Error", StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(failureLine))
        {
            return Clip(failureLine, 240);
        }

        string tail = string.Join(" | ", lines.TakeLast(3));
        return string.IsNullOrWhiteSpace(tail) ? $"steamcmd 退出码 {exitCode}。" : Clip(tail, 240);
    }

    private static string Clip(string value, int maxLength)
    {
        string singleLine = new(value.Select(ch => char.IsControl(ch) ? ' ' : ch).ToArray());
        singleLine = singleLine.Trim();
        return singleLine.Length <= maxLength ? singleLine : singleLine[..maxLength] + "…";
    }
}

internal static class SteamLoginRunner
{
    private const int PromptFallbackSeconds = 6;

    public static async Task<SteamLoginRunResult> RunAsync(
        string steamCmdPath,
        string username,
        string password,
        bool protocolMode,
        BuildLogger logger)
    {
        string workingDirectory = Path.GetDirectoryName(steamCmdPath) ?? "";
        bool pumpStandardInput = Console.IsInputRedirected;
        var startInfo = new ProcessStartInfo
        {
            FileName = steamCmdPath,
            WorkingDirectory = string.IsNullOrWhiteSpace(workingDirectory)
                ? Environment.CurrentDirectory
                : workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = pumpStandardInput,
            UseShellExecute = false,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        startInfo.ArgumentList.Add("+@ShutdownOnFailedCommand");
        startInfo.ArgumentList.Add("1");
        startInfo.ArgumentList.Add("+login");
        startInfo.ArgumentList.Add(username);
        if (!string.IsNullOrWhiteSpace(password))
        {
            startInfo.ArgumentList.Add(password);
        }
        startInfo.ArgumentList.Add("+quit");

        var output = new StringBuilder();
        object sync = new();
        object consoleLock = new();
        SteamLoginPromptKind signaledPrompt = SteamLoginPromptKind.None;
        using var process = new Process { StartInfo = startInfo };

        void WriteConsole(string text, bool isError)
        {
            lock (consoleLock)
            {
                TextWriter writer = isError ? Console.Error : Console.Out;
                writer.Write(text);
                writer.Flush();
            }
        }

        void EmitProtocolMarker(string line)
        {
            lock (consoleLock)
            {
                Console.Out.Write(Environment.NewLine + line + Environment.NewLine);
                Console.Out.Flush();
            }
        }

        void SignalPrompt(SteamLoginPromptKind kind)
        {
            string? marker = null;
            string? friendly = null;
            lock (sync)
            {
                if (kind == SteamLoginPromptKind.None || signaledPrompt == kind)
                {
                    return;
                }

                if (signaledPrompt == SteamLoginPromptKind.Code && kind == SteamLoginPromptKind.Confirm)
                {
                    signaledPrompt = SteamLoginPromptKind.Confirm;
                }
                else if (signaledPrompt == SteamLoginPromptKind.None)
                {
                    signaledPrompt = kind;
                }
                else
                {
                    return;
                }

                if (kind == SteamLoginPromptKind.Confirm)
                {
                    marker = SteamLoginProtocol.FormatLine(SteamLoginProtocol.EventAwaitingConfirm);
                    friendly = "请在 Steam 手机 App 中确认登录，确认后会自动继续。";
                }
                else
                {
                    marker = SteamLoginProtocol.FormatLine(SteamLoginProtocol.EventAwaitingCode);
                    friendly = "已触发 Steam Guard：请输入邮箱验证码或手机令牌码并回车。";
                }
            }

            if (protocolMode)
            {
                EmitProtocolMarker(marker!);
            }
            else
            {
                logger.Info(friendly!);
            }
        }

        async Task PumpAsync(StreamReader reader, bool isError)
        {
            char[] buffer = new char[512];
            while (true)
            {
                int read;
                try
                {
                    read = await reader.ReadAsync(buffer.AsMemory(0, buffer.Length));
                }
                catch (IOException)
                {
                    break;
                }

                if (read <= 0)
                {
                    break;
                }

                string chunk = new string(buffer, 0, read);
                WriteConsole(chunk, isError);
                SteamLoginPromptKind detected;
                lock (sync)
                {
                    output.Append(chunk);
                    detected = SteamLoginOutputAnalyzer.DetectPrompt(output.ToString());
                }

                if (detected != SteamLoginPromptKind.None)
                {
                    SignalPrompt(detected);
                }
            }
        }

        async Task PromptFallbackAsync(CancellationToken cancellationToken)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(PromptFallbackSeconds), cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            bool shouldSignal = false;
            lock (sync)
            {
                string current = output.ToString();
                if (signaledPrompt == SteamLoginPromptKind.None &&
                    !process.HasExited &&
                    !SteamLoginOutputAnalyzer.LooksLikeSuccess(current) &&
                    !SteamLoginOutputAnalyzer.LooksLikeFailure(current))
                {
                    shouldSignal = true;
                }
            }

            if (shouldSignal)
            {
                // steamcmd 的部分提示在等待输入时不刷新到重定向输出，超时未退出即视为等待验证码。
                SignalPrompt(SteamLoginPromptKind.Code);
            }
        }

        process.Start();
        if (pumpStandardInput)
        {
            // WebUI/管道模式下把上游写入的验证码转发给 steamcmd，不依赖孙进程标准输入句柄继承。
            _ = PumpStandardInputAsync(process);
        }

        using var fallbackCts = new CancellationTokenSource();
        Task stdoutTask = PumpAsync(process.StandardOutput, isError: false);
        Task stderrTask = PumpAsync(process.StandardError, isError: true);
        Task fallbackTask = PromptFallbackAsync(fallbackCts.Token);

        try
        {
            await process.WaitForExitAsync();
        }
        finally
        {
            fallbackCts.Cancel();
        }

        await Task.WhenAll(stdoutTask, stderrTask, fallbackTask);

        string fullOutput;
        lock (sync)
        {
            fullOutput = output.ToString();
        }

        bool failed = SteamLoginOutputAnalyzer.LooksLikeFailure(fullOutput);
        bool succeeded = !failed &&
                         (SteamLoginOutputAnalyzer.LooksLikeSuccess(fullOutput) || process.ExitCode == 0);
        string message = succeeded
            ? "Steam 登录成功，登录令牌已缓存。"
            : SteamLoginOutputAnalyzer.SummarizeFailure(fullOutput, process.ExitCode);

        if (protocolMode)
        {
            EmitProtocolMarker(succeeded
                ? SteamLoginProtocol.FormatLine(SteamLoginProtocol.EventSuccess)
                : SteamLoginProtocol.FormatLine(SteamLoginProtocol.EventFailed, message));
        }
        else if (succeeded)
        {
            logger.Info(message);
        }
        else
        {
            logger.Error(message);
        }

        return new SteamLoginRunResult(succeeded, message, fullOutput);
    }

    private static async Task PumpStandardInputAsync(Process process)
    {
        try
        {
            using Stream source = Console.OpenStandardInput();
            Stream target = process.StandardInput.BaseStream;
            byte[] buffer = new byte[256];
            while (true)
            {
                int read = await source.ReadAsync(buffer.AsMemory(0, buffer.Length));
                if (read <= 0)
                {
                    break;
                }

                await target.WriteAsync(buffer.AsMemory(0, read));
                await target.FlushAsync();
            }
        }
        catch
        {
        }
    }
}
