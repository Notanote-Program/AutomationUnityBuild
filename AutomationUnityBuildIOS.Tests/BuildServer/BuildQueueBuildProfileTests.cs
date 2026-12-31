using System.Text.Json.Nodes;
using BuildServer;
using BuildServer.Persistence;
using BuildServer.Security;
using BuildServer.Services;
using Xunit;

namespace AutomationUnityBuildIOS.Tests.BuildServer;

public sealed class BuildQueueBuildProfileTests
{
    private static async Task<(string Root, BuildServerOptions Options, JsonDatabase Database, BuildQueueService Queue)> CreateQueueAsync(string buildProfileInConfig, string buildPlatform, string profileName = "game")
    {
        string root = Path.Combine(Path.GetTempPath(), $"build-queue-profile-{Guid.NewGuid():N}");
        string projectDir = Path.Combine(root, profileName);
        string profileDir = Path.Combine(projectDir, "Assets", "Settings", "Build Profiles");
        Directory.CreateDirectory(profileDir);

        await File.WriteAllTextAsync(Path.Combine(profileDir, "AndroidRelease.asset"), """
            %YAML 1.1
            %TAG !u! tag:unity3d.com,2011:
            --- !u!114 &11400000
            MonoBehaviour:
              m_Script: {fileID: 15003, guid: 0000000000000000e000000000000000, type: 0}
              m_Name: AndroidRelease
              m_AssetVersion: 1
              m_BuildTarget: 13
              m_Subtarget: 0
              m_PlatformId: 11111111111111111111111111111111
              m_PlatformBuildProfile:
                rid: 1
            """);
        await File.WriteAllTextAsync(Path.Combine(profileDir, "IosRelease.asset"), """
            %YAML 1.1
            %TAG !u! tag:unity3d.com,2011:
            --- !u!114 &11400000
            MonoBehaviour:
              m_Script: {fileID: 15003, guid: 0000000000000000e000000000000000, type: 0}
              m_Name: IosRelease
              m_AssetVersion: 1
              m_BuildTarget: 9
              m_Subtarget: 0
              m_PlatformId: 22222222222222222222222222222222
              m_PlatformBuildProfile:
                rid: 2
            """);
        await File.WriteAllTextAsync(Path.Combine(profileDir, "AndroidTapTapRelease.asset"), """
            %YAML 1.1
            %TAG !u! tag:unity3d.com,2011:
            --- !u!114 &11400000
            MonoBehaviour:
              m_Script: {fileID: 15003, guid: 0000000000000000e000000000000000, type: 0}
              m_Name: AndroidTapTapRelease
              m_AssetVersion: 1
              m_BuildTarget: 13
              m_Subtarget: 0
              m_PlatformId: 33333333333333333333333333333333
              m_PlatformBuildProfile:
                rid: 3
            """);

        string configPath = Path.Combine(root, "build-config.json");
        await File.WriteAllTextAsync(configPath, $$"""
        {
          "buildPlatform": "{{buildPlatform}}",
          "projectDirectoryName": "{{profileName}}",
          "unityProjectRelativePath": ".",
          "buildProfile": "{{buildProfileInConfig}}"
        }
        """);

        var options = new BuildServerOptions
        {
            DataRoot = root,
            AllowedConfigRoots = [root],
            AllowedWorkspaceRoots = [root],
            AllowedArtifactsRoots = [root],
            WorkerName = "test-worker"
        };
        var database = new JsonDatabase(options);
        await database.InitializeAsync();
        await database.UpdateAsync(db =>
        {
            db.Projects.Add(new ProjectRecord
            {
                Id = "project-1",
                Name = "Game",
                RepositoryUrl = "https://github.com/org/game.git",
                DefaultBranch = "main",
                AllowedBranches = ["main"],
                WorkspaceRoot = root,
                ArtifactsRoot = root,
                NextBuildNumber = 1
            });
            db.Configs.Add(new BuildConfigRecord
            {
                Id = "config-1",
                ProjectId = "project-1",
                Name = "Release",
                BuildPlatform = buildPlatform,
                ConfigPath = configPath
            });
        });

        return (root, options, database, new BuildQueueService(database, options));
    }

    private static StartBuildRequest CreateRequest(string? buildProfile, string? clientRequestId = null)
    {
        return new StartBuildRequest(
            "project-1",
            "config-1",
            Branch: null,
            BuildNumber: null,
            DryRun: false,
            SkipGit: true,
            SkipUnity: true,
            SkipXcode: true,
            AllowNonMac: true,
            ClientRequestId: clientRequestId,
            Notes: null,
            BuildProfile: buildProfile);
    }

    [Fact]
    public async Task EnqueueAsync_WithoutOverride_UsesConfigBuildProfile()
    {
        (string root, _, JsonDatabase database, BuildQueueService queue) = await CreateQueueAsync(
            "Assets/Settings/Build Profiles/AndroidRelease.asset", BuildPlatforms.Android);
        try
        {
            var user = new CurrentUser("user-1", "admin", "Admin", Roles.Admin);
            BuildJobRecord job = await queue.EnqueueAsync(CreateRequest(null, "req-1"), user, BuildSources.Web);

            Assert.Equal("Assets/Settings/Build Profiles/AndroidRelease.asset", job.BuildProfile);
            JsonObject materialized = JsonNode.Parse(await File.ReadAllTextAsync(job.MaterializedConfigPath))!.AsObject();
            Assert.Equal("Assets/Settings/Build Profiles/AndroidRelease.asset", materialized["buildProfile"]!.GetValue<string>());
        }
        finally
        {
            Cleanup(root);
        }
    }

    [Fact]
    public async Task EnqueueAsync_WithOverride_ReplacesMaterializedBuildProfile()
    {
        (string root, _, JsonDatabase database, BuildQueueService queue) = await CreateQueueAsync(
            "Assets/Settings/Build Profiles/AndroidRelease.asset", BuildPlatforms.Android);
        try
        {
            var user = new CurrentUser("user-1", "admin", "Admin", Roles.Admin);
            BuildJobRecord job = await queue.EnqueueAsync(
                CreateRequest("Assets/Settings/Build Profiles/AndroidTapTapRelease.asset", "req-2"), user, BuildSources.Web);

            Assert.Equal("Assets/Settings/Build Profiles/AndroidTapTapRelease.asset", job.BuildProfile);
            JsonObject materialized = JsonNode.Parse(await File.ReadAllTextAsync(job.MaterializedConfigPath))!.AsObject();
            Assert.Equal("Assets/Settings/Build Profiles/AndroidTapTapRelease.asset", materialized["buildProfile"]!.GetValue<string>());
        }
        finally
        {
            Cleanup(root);
        }
    }

    [Fact]
    public async Task EnqueueAsync_WithPlatformMismatchOverride_Throws()
    {
        (string root, _, JsonDatabase database, BuildQueueService queue) = await CreateQueueAsync(
            "Assets/Settings/Build Profiles/AndroidRelease.asset", BuildPlatforms.Android);
        try
        {
            var user = new CurrentUser("user-1", "admin", "Admin", Roles.Admin);
            InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                queue.EnqueueAsync(
                    CreateRequest("Assets/Settings/Build Profiles/IosRelease.asset", "req-3"), user, BuildSources.Web));
            Assert.Contains("不匹配", ex.Message);

            BuildServerDatabase snapshot = await database.ReadAsync(db => db);
            Assert.Empty(snapshot.Jobs);
            Assert.Equal(1, snapshot.Projects.Single().NextBuildNumber);
        }
        finally
        {
            Cleanup(root);
        }
    }

    [Fact]
    public async Task EnqueueAsync_WithMissingProfileOverride_Throws()
    {
        (string root, _, JsonDatabase database, BuildQueueService queue) = await CreateQueueAsync(
            "Assets/Settings/Build Profiles/AndroidRelease.asset", BuildPlatforms.Android);
        try
        {
            var user = new CurrentUser("user-1", "admin", "Admin", Roles.Admin);
            InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                queue.EnqueueAsync(
                    CreateRequest("Assets/Settings/Build Profiles/Missing.asset", "req-4"), user, BuildSources.Web));
            Assert.Contains("不存在", ex.Message);
        }
        finally
        {
            Cleanup(root);
        }
    }

    private static void Cleanup(string root)
    {
        try
        {
            Directory.Delete(root, recursive: true);
        }
        catch
        {
        }
    }
}
