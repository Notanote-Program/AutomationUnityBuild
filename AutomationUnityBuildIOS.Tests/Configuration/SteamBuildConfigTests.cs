using Xunit;

namespace AutomationUnityBuildIOS.Tests;

public class SteamBuildConfigTests
{
    private static BuildConfig CreateValidSteamConfig()
    {
        return new BuildConfig
        {
            ConfigName = "steam-test",
            BuildPlatform = BuildPlatforms.Steam,
            RepositoryUrl = "https://github.com/company/game.git",
            Branch = "main",
            WorkspaceRoot = TestHelpers.CreateTempDir(),
            ProjectDirectoryName = "game",
            UnityProjectRelativePath = ".",
            UnityVersion = "6000.0.0f1",
            UnityBuildMethod = DefaultUnityBuildMethods.Steam,
            BundleIdentifier = "com.company.game",
            ProductName = "Game",
            BundleVersion = "1.0.0",
            BuildNumber = "1",
            ArtifactsRoot = TestHelpers.CreateTempDir(),
            SteamAppId = "123456",
            SteamDepotId = "123457",
            SteamUsername = "builder",
            SteamPassword = "secret"
        };
    }

    [Fact]
    public void BuildPlatforms_IsKnown_SupportsSteam()
    {
        Assert.True(BuildPlatforms.IsKnown(BuildPlatforms.Steam));
    }

    [Fact]
    public void Validate_ValidSteamConfig_DoesNotThrow()
    {
        BuildConfig config = CreateValidSteamConfig();
        config.EnsureValid();
        Assert.True(config.IsSteam);
        Assert.False(config.IsIos);
        Assert.False(config.IsAndroid);
    }

    [Fact]
    public void Validate_SteamWithUpload_RequiresAppIdAndDepot()
    {
        BuildConfig config = CreateValidSteamConfig();
        config.SteamUploadEnabled = true;
        config.SteamAppId = "";
        Assert.Throws<InvalidOperationException>(() => config.EnsureValid());

        config.SteamAppId = "abc";
        Assert.Throws<InvalidOperationException>(() => config.EnsureValid());

        config.SteamAppId = "123456";
        config.SteamDepotId = "";
        Assert.Throws<InvalidOperationException>(() => config.EnsureValid());

        config.SteamDepotId = "123457";
        config.SteamUsername = "";
        Assert.Throws<InvalidOperationException>(() => config.EnsureValid());

        config.SteamUsername = "builder";
        config.SteamPassword = "";
        Assert.Throws<InvalidOperationException>(() => config.EnsureValid());

        config.SteamPassword = "secret";
        config.EnsureValid();
    }

    [Fact]
    public void Validate_SteamWithAndroidBuilder_Throws()
    {
        BuildConfig config = CreateValidSteamConfig();
        config.UnityBuildMethod = DefaultUnityBuildMethods.Android;
        Assert.Throws<InvalidOperationException>(() => config.EnsureValid());
    }

    [Fact]
    public void Validate_IosWithSteamBuilder_Throws()
    {
        BuildConfig config = CreateValidSteamConfig();
        config.BuildPlatform = BuildPlatforms.Ios;
        Assert.Throws<InvalidOperationException>(() => config.EnsureValid());
    }

    [Fact]
    public void Validate_SteamExecutablePathMustBeExe()
    {
        BuildConfig config = CreateValidSteamConfig();
        config.SteamExecutablePath = "Builds/Game/Game";
        Assert.Throws<InvalidOperationException>(() => config.EnsureValid());

        config.SteamExecutablePath = "Builds/Game/Game.exe";
        config.EnsureValid();
    }

    [Fact]
    public void Load_DefaultsUnityBuildMethodToSteam()
    {
        string tempDir = TestHelpers.CreateTempDir();
        try
        {
            string configPath = Path.Combine(tempDir, "build-steam.json");
            File.WriteAllText(configPath, SampleFiles.BuildSteamConfigJson);
            BuildConfig config = BuildConfig.Load(configPath);

            Assert.True(config.IsSteam);
            Assert.Equal(DefaultUnityBuildMethods.Steam, config.UnityBuildMethod);
        }
        finally
        {
            TestHelpers.CleanupTempDir(tempDir);
        }
    }

    [Fact]
    public void BuildPaths_DefaultsSteamOutputAndExecutable()
    {
        BuildConfig config = CreateValidSteamConfig();
        BuildPaths paths = BuildPaths.Create(config);

        Assert.EndsWith(Path.Combine("Steam"), paths.SteamOutputDirectory);
        Assert.EndsWith("Game.exe", paths.SteamExecutablePath);
        Assert.Equal(paths.SteamOutputDirectory, Path.GetDirectoryName(paths.SteamExecutablePath));
    }
}
