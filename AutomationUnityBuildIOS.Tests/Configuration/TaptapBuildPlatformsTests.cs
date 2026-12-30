using Xunit;

namespace AutomationUnityBuildIOS.Tests;

public class TaptapBuildPlatformsTests
{
    [Fact]
    public void IsKnown_Taptap_ReturnsTrue()
    {
        Assert.True(BuildPlatforms.IsKnown("taptap"));
    }

    [Fact]
    public void IsKnown_TaptapCaseInsensitive_ReturnsTrue()
    {
        Assert.True(BuildPlatforms.IsKnown("TapTap"));
        Assert.True(BuildPlatforms.IsKnown("TAPTAP"));
        Assert.True(BuildPlatforms.IsKnown("taptap"));
    }

    [Fact]
    public void CliOptions_PlatformTaptap_IsAccepted()
    {
        CliOptions options = CliOptions.Parse(["--platform", "taptap"]);
        Assert.Equal("taptap", options.TemplatePlatform);
    }

    [Fact]
    public void Shortcut14_IsKnownShortcut()
    {
        Assert.True(ShortcutCommands.IsShortcut("14"));
    }
}
