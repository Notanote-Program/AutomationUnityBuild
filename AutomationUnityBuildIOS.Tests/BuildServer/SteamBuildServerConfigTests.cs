using System.Reflection;
using System.Text.Json.Nodes;
using BuildServer;
using Xunit;

namespace AutomationUnityBuildIOS.Tests;

public class SteamBuildServerConfigTests
{
    [Fact]
    public void BuildConfigJson_Steam_GeneratesLoadableConfig()
    {
        string tempDir = TestHelpers.CreateTempDir();
        try
        {
            var project = new ProjectRecord
            {
                Id = "project-1",
                Name = "game",
                RepositoryUrl = "https://github.com/company/game.git",
                DefaultBranch = "main",
                WorkspaceRoot = tempDir,
                ArtifactsRoot = tempDir
            };
            var request = new BuildConfigFileRequest(
                "project-1",
                "steam-release",
                "steam",
                null,
                null,
                ".",
                "6000.0.0f1",
                "",
                null,
                "game",
                "com.company.game",
                "1.0.0",
                SteamAppId: "123456",
                SteamDepotId: "123457",
                SteamUsername: "builder",
                SteamPassword: "secret",
                SteamUploadEnabled: true,
                SteamBranch: "beta",
                SteamPreview: true);

            MethodInfo method = typeof(ApiRoutes).GetMethod(
                "BuildConfigJson",
                BindingFlags.NonPublic | BindingFlags.Static)
                ?? throw new InvalidOperationException("找不到 ApiRoutes.BuildConfigJson。");
            var json = (JsonObject)method.Invoke(null, [project, request, "steam-release", "steam"])!;

            Assert.Equal("steam", json["buildPlatform"]!.GetValue<string>());
            Assert.Equal(DefaultUnityBuildMethods.Steam, json["unityBuildMethod"]!.GetValue<string>());
            Assert.Equal("123456", json["steamAppId"]!.GetValue<string>());
            Assert.Equal("123457", json["steamDepotId"]!.GetValue<string>());
            Assert.True(json["steamUploadEnabled"]!.GetValue<bool>());
            Assert.Equal("beta", json["steamBranch"]!.GetValue<string>());
            Assert.True(json["steamPreview"]!.GetValue<bool>());

            string configPath = Path.Combine(tempDir, "build-steam.json");
            File.WriteAllText(configPath, json.ToJsonString());
            BuildConfig config = BuildConfig.Load(configPath);
            Assert.True(config.IsSteam);
            Assert.Equal(DefaultUnityBuildMethods.Steam, config.UnityBuildMethod);
            Assert.Equal("123456", config.SteamAppId);
            Assert.Equal("123457", config.SteamDepotId);
            Assert.Equal("builder", config.SteamUsername);
            Assert.True(config.SteamUploadEnabled);
        }
        finally
        {
            TestHelpers.CleanupTempDir(tempDir);
        }
    }

    [Fact]
    public void BuildConfigJson_SteamUploadWithoutAccount_Throws()
    {
        string tempDir = TestHelpers.CreateTempDir();
        try
        {
            var project = new ProjectRecord
            {
                Id = "project-1",
                Name = "game",
                RepositoryUrl = "https://github.com/company/game.git",
                DefaultBranch = "main",
                WorkspaceRoot = tempDir,
                ArtifactsRoot = tempDir
            };
            var request = new BuildConfigFileRequest(
                "project-1",
                "steam-release",
                "steam",
                null,
                null,
                ".",
                "6000.0.0f1",
                "",
                null,
                "game",
                "com.company.game",
                "1.0.0",
                SteamUploadEnabled: true);

            MethodInfo method = typeof(ApiRoutes).GetMethod(
                "BuildConfigJson",
                BindingFlags.NonPublic | BindingFlags.Static)
                ?? throw new InvalidOperationException("找不到 ApiRoutes.BuildConfigJson。");
            TargetInvocationException ex = Assert.Throws<TargetInvocationException>(
                () => method.Invoke(null, [project, request, "steam-release", "steam"]));
            Assert.Contains("Steam App ID", ex.InnerException?.Message ?? "");
        }
        finally
        {
            TestHelpers.CleanupTempDir(tempDir);
        }
    }
}
