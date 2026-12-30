using Xunit;

namespace AutomationUnityBuildIOS.Tests;

public class TaptapBuildPathsTests
{
    private static BuildConfig CreateValidTaptapConfig(string artifactsRoot, string productName = "Game")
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
            ProductName = productName,
            BundleVersion = "1.0.0",
            BuildNumber = "1",
            ArtifactsRoot = artifactsRoot
        };
    }

    [Fact]
    public void Create_TaptapConfig_ResolvesApkPathUnderArtifactsRoot()
    {
        string artifactsRoot = TestHelpers.CreateTempDir();
        try
        {
            BuildConfig config = CreateValidTaptapConfig(artifactsRoot);
            BuildPaths paths = BuildPaths.Create(config);
            Assert.Contains("TapTap", paths.TaptapOutputDirectory);
            Assert.EndsWith("Game.apk", paths.TaptapApkPath, StringComparison.OrdinalIgnoreCase);
            string normalizedArtifactsRoot = Path.GetFullPath(artifactsRoot)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string normalizedApkPath = Path.GetFullPath(paths.TaptapApkPath);
            Assert.StartsWith(normalizedArtifactsRoot, normalizedApkPath, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            TestHelpers.CleanupTempDir(artifactsRoot);
        }
    }

    [Fact]
    public void Create_TaptapConfig_UsesConfiguredApkPath()
    {
        string artifactsRoot = TestHelpers.CreateTempDir();
        try
        {
            BuildConfig config = CreateValidTaptapConfig(artifactsRoot);
            config.TaptapApkPath = "custom/Notanote_TapTap_3.4.0.apk";
            BuildPaths paths = BuildPaths.Create(config);
            Assert.Equal("Notanote_TapTap_3.4.0.apk", Path.GetFileName(paths.TaptapApkPath));
            Assert.EndsWith(Path.Combine("TapTap", "custom", "Notanote_TapTap_3.4.0.apk"), paths.TaptapApkPath);
        }
        finally
        {
            TestHelpers.CleanupTempDir(artifactsRoot);
        }
    }

    [Fact]
    public void Create_TaptapConfig_SanitizesDefaultApkFileName()
    {
        string artifactsRoot = TestHelpers.CreateTempDir();
        try
        {
            BuildConfig config = CreateValidTaptapConfig(artifactsRoot, "诺物语 3.4");
            BuildPaths paths = BuildPaths.Create(config);
            string fileName = Path.GetFileName(paths.TaptapApkPath);
            Assert.Matches(@"^[A-Za-z0-9_-]+\.apk$", fileName);
        }
        finally
        {
            TestHelpers.CleanupTempDir(artifactsRoot);
        }
    }

    [Theory]
    [InlineData("Notanote_TapTap_3.4.0.apk", "Notanote_TapTap_3_4_0.apk")]
    [InlineData("example.apk", "example.apk")]
    [InlineData("my game.apk", "my_game.apk")]
    [InlineData("中文名.apk", "game.apk")]
    [InlineData("", "game.apk")]
    public void ToUploadFileName_MatchesTapTapRules(string input, string expected)
    {
        Assert.Equal(expected, TaptapFileNames.ToUploadFileName(input));
    }
}
