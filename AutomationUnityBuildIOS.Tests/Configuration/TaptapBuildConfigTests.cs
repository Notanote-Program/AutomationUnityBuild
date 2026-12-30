using Xunit;

namespace AutomationUnityBuildIOS.Tests;

public class TaptapBuildConfigTests
{
    private static BuildConfig CreateValidTaptapConfig()
    {
        return new BuildConfig
        {
            ConfigName = "taptap-test",
            BuildPlatform = "taptap",
            RepositoryUrl = "https://github.com/company/game.git",
            Branch = "main",
            WorkspaceRoot = TestHelpers.CreateTempDir(),
            ProjectDirectoryName = "game",
            UnityProjectRelativePath = ".",
            UnityVersion = "6000.0.0f1",
            UnityBuildMethod = DefaultUnityBuildMethods.Taptap,
            BundleIdentifier = "game.taptap.company.game",
            ProductName = "Game",
            BundleVersion = "1.0.0",
            BuildNumber = "1",
            ArtifactsRoot = TestHelpers.CreateTempDir(),
            TaptapAppId = "187168",
            TaptapClientId = "client123",
            TaptapServerSecret = "server-secret"
        };
    }

    [Fact]
    public void Validate_ValidTaptapConfig_DoesNotThrow()
    {
        BuildConfig config = CreateValidTaptapConfig();
        config.EnsureValid();
    }

    [Fact]
    public void Validate_ValidTaptapConfigWithUpload_DoesNotThrow()
    {
        BuildConfig config = CreateValidTaptapConfig();
        config.TaptapUploadEnabled = true;
        config.EnsureValid();
    }

    [Fact]
    public void Validate_TaptapWithIosBuilder_Throws()
    {
        BuildConfig config = CreateValidTaptapConfig();
        config.UnityBuildMethod = DefaultUnityBuildMethods.Ios;
        Assert.Throws<InvalidOperationException>(() => config.EnsureValid());
    }

    [Fact]
    public void Validate_TaptapWithAndroidBuilder_Throws()
    {
        BuildConfig config = CreateValidTaptapConfig();
        config.UnityBuildMethod = DefaultUnityBuildMethods.Android;
        Assert.Throws<InvalidOperationException>(() => config.EnsureValid());
    }

    [Fact]
    public void Validate_TaptapWithTiktokBuilder_Throws()
    {
        BuildConfig config = CreateValidTaptapConfig();
        config.UnityBuildMethod = DefaultUnityBuildMethods.Tiktok;
        Assert.Throws<InvalidOperationException>(() => config.EnsureValid());
    }

    [Fact]
    public void Validate_AndroidWithTaptapBuilder_Throws()
    {
        BuildConfig config = CreateValidTaptapConfig();
        config.BuildPlatform = BuildPlatforms.Android;
        Assert.Throws<InvalidOperationException>(() => config.EnsureValid());
    }

    [Fact]
    public void Validate_IosWithTaptapBuilder_Throws()
    {
        BuildConfig config = CreateValidTaptapConfig();
        config.BuildPlatform = BuildPlatforms.Ios;
        Assert.Throws<InvalidOperationException>(() => config.EnsureValid());
    }

    [Fact]
    public void Validate_TiktokWithTaptapBuilder_Throws()
    {
        BuildConfig config = CreateValidTaptapConfig();
        config.BuildPlatform = BuildPlatforms.Tiktok;
        Assert.Throws<InvalidOperationException>(() => config.EnsureValid());
    }

    [Fact]
    public void Validate_TaptapUploadWithoutAppId_Throws()
    {
        BuildConfig config = CreateValidTaptapConfig();
        config.TaptapUploadEnabled = true;
        config.TaptapAppId = "";
        Assert.Throws<InvalidOperationException>(() => config.EnsureValid());
    }

    [Fact]
    public void Validate_TaptapUploadWithNonNumericAppId_Throws()
    {
        BuildConfig config = CreateValidTaptapConfig();
        config.TaptapUploadEnabled = true;
        config.TaptapAppId = "com.company.game";
        Assert.Throws<InvalidOperationException>(() => config.EnsureValid());
    }

    [Fact]
    public void Validate_TaptapUploadWithoutClientId_Throws()
    {
        BuildConfig config = CreateValidTaptapConfig();
        config.TaptapUploadEnabled = true;
        config.TaptapClientId = "";
        Assert.Throws<InvalidOperationException>(() => config.EnsureValid());
    }

    [Fact]
    public void Validate_TaptapUploadWithoutServerSecret_Throws()
    {
        BuildConfig config = CreateValidTaptapConfig();
        config.TaptapUploadEnabled = true;
        config.TaptapServerSecret = "";
        Assert.Throws<InvalidOperationException>(() => config.EnsureValid());
    }

    [Fact]
    public void Validate_TaptapUploadDisabled_WithoutCredentials_DoesNotThrow()
    {
        BuildConfig config = CreateValidTaptapConfig();
        config.TaptapUploadEnabled = false;
        config.TaptapAppId = "";
        config.TaptapClientId = "";
        config.TaptapServerSecret = "";
        config.EnsureValid();
    }

    [Fact]
    public void Validate_TaptapApkPathWithoutApkSuffix_Throws()
    {
        BuildConfig config = CreateValidTaptapConfig();
        config.TaptapApkPath = "Builds/TapTap/game.zip";
        Assert.Throws<InvalidOperationException>(() => config.EnsureValid());
    }

    [Fact]
    public void Validate_TaptapInvalidApiEndpoint_Throws()
    {
        BuildConfig config = CreateValidTaptapConfig();
        config.TaptapApiEndpoint = "ftp://example.com";
        Assert.Throws<InvalidOperationException>(() => config.EnsureValid());
    }

    [Fact]
    public void Validate_TaptapInvalidBuildNumber_Throws()
    {
        BuildConfig config = CreateValidTaptapConfig();
        config.BuildNumber = "0";
        Assert.Throws<InvalidOperationException>(() => config.EnsureValid());
    }

    [Fact]
    public void IsTaptap_TaptapPlatform_ReturnsTrue()
    {
        BuildConfig config = CreateValidTaptapConfig();
        Assert.True(config.IsTaptap);
        Assert.False(config.IsIos);
        Assert.False(config.IsAndroid);
        Assert.False(config.IsTiktok);
    }

    [Fact]
    public void IsTaptap_AndroidPlatform_ReturnsFalse()
    {
        BuildConfig config = CreateValidTaptapConfig();
        config.BuildPlatform = BuildPlatforms.Android;
        config.UnityBuildMethod = DefaultUnityBuildMethods.Android;
        Assert.False(config.IsTaptap);
        Assert.True(config.IsAndroid);
    }
}
