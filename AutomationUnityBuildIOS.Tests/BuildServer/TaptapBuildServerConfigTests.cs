using System.Reflection;
using System.Text.Json.Nodes;
using BuildServer;
using Xunit;

namespace AutomationUnityBuildIOS.Tests;

public class TaptapBuildServerConfigTests
{
    [Fact]
    public void BuildConfigJson_Taptap_GeneratesLoadableConfig()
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
                "taptap-release",
                "taptap",
                null,
                null,
                ".",
                "6000.0.0f1",
                "",
                null,
                "game",
                "game.taptap.company.game",
                "1.0.0",
                TaptapAppId: "187168",
                TaptapClientId: "client123",
                TaptapServerSecret: "server-secret",
                TaptapUploadEnabled: true);

            MethodInfo method = typeof(ApiRoutes).GetMethod(
                "BuildConfigJson",
                BindingFlags.NonPublic | BindingFlags.Static)
                ?? throw new InvalidOperationException("找不到 ApiRoutes.BuildConfigJson。");
            var json = (JsonObject)method.Invoke(null, [project, request, "taptap-release", "taptap"])!;

            Assert.Equal("taptap", json["buildPlatform"]!.GetValue<string>());
            Assert.Equal(DefaultUnityBuildMethods.Taptap, json["unityBuildMethod"]!.GetValue<string>());
            Assert.Equal("187168", json["taptapAppId"]!.GetValue<string>());
            Assert.True(json["taptapUploadEnabled"]!.GetValue<bool>());

            string configPath = Path.Combine(tempDir, "build-taptap.json");
            File.WriteAllText(configPath, json.ToJsonString());
            BuildConfig config = BuildConfig.Load(configPath);
            Assert.True(config.IsTaptap);
            Assert.Equal(DefaultUnityBuildMethods.Taptap, config.UnityBuildMethod);
            Assert.Equal("187168", config.TaptapAppId);
            Assert.Equal("client123", config.TaptapClientId);
            Assert.Equal("server-secret", config.TaptapServerSecret);
            Assert.True(config.TaptapUploadEnabled);
        }
        finally
        {
            TestHelpers.CleanupTempDir(tempDir);
        }
    }
}
