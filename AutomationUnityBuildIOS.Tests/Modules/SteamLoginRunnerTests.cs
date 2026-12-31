using Xunit;

namespace AutomationUnityBuildIOS.Tests;

public class SteamLoginRunnerTests
{
    [Fact]
    public void DetectPrompt_EmailSteamGuardMessage_ReturnsCode()
    {
        const string output = "Logging in user 'builder' to Steam Public...\n" +
            "This computer has not been authenticated for your account using Steam Guard. " +
            "Please check your email for the message from Steam, and enter the Steam Guard code from that message. " +
            "Steam Guard code:";

        Assert.Equal(SteamLoginPromptKind.Code, SteamLoginOutputAnalyzer.DetectPrompt(output));
    }

    [Fact]
    public void DetectPrompt_MobileConfirmMessage_ReturnsConfirm()
    {
        const string output = "This account is protected by Steam mobile authenticator. " +
            "Please confirm the login in Steam mobile app on your phone.";

        Assert.Equal(SteamLoginPromptKind.Confirm, SteamLoginOutputAnalyzer.DetectPrompt(output));
    }

    [Fact]
    public void DetectPrompt_LoginProgressOnly_ReturnsNone()
    {
        Assert.Equal(
            SteamLoginPromptKind.None,
            SteamLoginOutputAnalyzer.DetectPrompt("Logging in user 'builder' to Steam Public..."));
    }

    [Fact]
    public void LooksLikeSuccess_RecognizesLoggedInOutput()
    {
        Assert.True(SteamLoginOutputAnalyzer.LooksLikeSuccess("Waiting for client config...OK\nWaiting for user info...OK"));
        Assert.True(SteamLoginOutputAnalyzer.LooksLikeSuccess("Logged in OK"));
        Assert.False(SteamLoginOutputAnalyzer.LooksLikeSuccess("Logging in user..."));
    }

    [Fact]
    public void LooksLikeFailure_RecognizesFailedLogin()
    {
        Assert.True(SteamLoginOutputAnalyzer.LooksLikeFailure("FAILED (Invalid Password?)"));
        Assert.True(SteamLoginOutputAnalyzer.LooksLikeFailure("FAILED (Invalid Login Auth Code)"));
        Assert.False(SteamLoginOutputAnalyzer.LooksLikeFailure("Waiting for user info...OK"));
    }

    [Fact]
    public void SummarizeFailure_PrefersFailedLine()
    {
        string summary = SteamLoginOutputAnalyzer.SummarizeFailure(
            "Logging in user...\nFAILED (Invalid Login Auth Code)\n",
            exitCode: 1);

        Assert.Equal("FAILED (Invalid Login Auth Code)", summary);
    }

    [Fact]
    public void SummarizeFailure_NoOutput_UsesExitCode()
    {
        Assert.Contains("5", SteamLoginOutputAnalyzer.SummarizeFailure("", exitCode: 5));
    }

    [Fact]
    public void Protocol_FormatAndParse_LineRoundTrip()
    {
        string line = SteamLoginProtocol.FormatLine(SteamLoginProtocol.EventFailed, "FAILED (Invalid Password?)");
        Assert.True(SteamLoginProtocol.TryParseLine(line, out string eventName, out string detail));
        Assert.Equal(SteamLoginProtocol.EventFailed, eventName);
        Assert.Equal("FAILED (Invalid Password?)", detail);

        string success = SteamLoginProtocol.FormatLine(SteamLoginProtocol.EventSuccess);
        Assert.True(SteamLoginProtocol.TryParseLine(success, out string successEvent, out string successDetail));
        Assert.Equal(SteamLoginProtocol.EventSuccess, successEvent);
        Assert.Equal("", successDetail);
    }

    [Fact]
    public void Protocol_NonProtocolLine_IsRejected()
    {
        Assert.False(SteamLoginProtocol.TryParseLine("Waiting for user info...OK", out _, out _));
        Assert.False(SteamLoginProtocol.TryParseLine("", out _, out _));
    }
}
