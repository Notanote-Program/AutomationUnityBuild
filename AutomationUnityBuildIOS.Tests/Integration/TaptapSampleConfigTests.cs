using Xunit;

namespace AutomationUnityBuildIOS.Tests;

public class TaptapSampleConfigTests
{
    [Fact]
    public void LoadTaptapSampleConfig_DoesNotThrow()
    {
        string tempDir = TestHelpers.CreateTempDir();
        try
        {
            string configPath = Path.Combine(tempDir, "build-taptap.sample.json");
            File.WriteAllText(configPath, SampleFiles.BuildTaptapConfigJson);
            BuildConfig config = BuildConfig.Load(configPath);
            Assert.True(config.IsTaptap);
        }
        finally
        {
            TestHelpers.CleanupTempDir(tempDir);
        }
    }

    [Fact]
    public void LoadTaptapSampleConfig_HasTaptapBuilderMethod()
    {
        string tempDir = TestHelpers.CreateTempDir();
        try
        {
            string configPath = Path.Combine(tempDir, "build-taptap.sample.json");
            File.WriteAllText(configPath, SampleFiles.BuildTaptapConfigJson);
            BuildConfig config = BuildConfig.Load(configPath);
            Assert.Equal(DefaultUnityBuildMethods.Taptap, config.UnityBuildMethod);
        }
        finally
        {
            TestHelpers.CleanupTempDir(tempDir);
        }
    }

    [Fact]
    public void LoadTaptapConfig_WithoutUnityBuildMethod_DefaultsToTaptapBuilder()
    {
        string tempDir = TestHelpers.CreateTempDir();
        try
        {
            string configPath = Path.Combine(tempDir, "build-taptap.json");
            string json = SampleFiles.BuildTaptapConfigJson
                .Replace("\"unityBuildMethod\": \"BuildAutomation.TapTapBuilder.Build\"", "\"unityBuildMethod\": \"\"");
            File.WriteAllText(configPath, json);
            BuildConfig config = BuildConfig.Load(configPath);
            Assert.Equal(DefaultUnityBuildMethods.Taptap, config.UnityBuildMethod);
        }
        finally
        {
            TestHelpers.CleanupTempDir(tempDir);
        }
    }
}
