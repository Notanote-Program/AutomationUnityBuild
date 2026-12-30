using System.Text.Json.Nodes;
using BuildServer;
using BuildServer.Persistence;
using BuildServer.Security;
using BuildServer.Services;
using Xunit;

namespace AutomationUnityBuildIOS.Tests.BuildServer;

public sealed class PlasticRepositoryBuildQueueTests
{
    [Fact]
    public async Task EnqueueAsync_MaterializesPlasticRepositoryConfig()
    {
        string root = Path.Combine(Path.GetTempPath(), $"build-queue-plastic-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            string configPath = Path.Combine(root, "build-android.json");
            await File.WriteAllTextAsync(configPath, "{}");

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
            const string plasticSpec = "Notanote@tj_6c98aeac_9a28_4a5c_88f5_90db1804437e@cloud.cn";
            await database.UpdateAsync(db =>
            {
                db.Projects.Add(new ProjectRecord
                {
                    Id = "project-plastic",
                    Name = "Notanote",
                    RepositoryType = RepositoryTypes.Plastic,
                    RepositoryUrl = plasticSpec,
                    DefaultBranch = "/main/Release 3.X/Patch",
                    AllowedBranches = ["*"],
                    WorkspaceRoot = root,
                    ArtifactsRoot = root,
                    NextBuildNumber = 1
                });
                db.Configs.Add(new BuildConfigRecord
                {
                    Id = "config-plastic",
                    ProjectId = "project-plastic",
                    Name = "Android",
                    BuildPlatform = BuildPlatforms.Android,
                    ConfigPath = configPath
                });
            });

            var queue = new BuildQueueService(database, options);
            var user = new CurrentUser("user-1", "admin", "Admin", Roles.Admin);
            var request = new StartBuildRequest(
                "project-plastic",
                "config-plastic",
                Branch: null,
                BuildNumber: null,
                DryRun: true,
                SkipGit: false,
                SkipUnity: true,
                SkipXcode: true,
                AllowNonMac: true,
                ClientRequestId: null,
                Notes: null);

            BuildJobRecord job = await queue.EnqueueAsync(request, user, BuildSources.Web);

            JsonObject materialized = JsonNode.Parse(await File.ReadAllTextAsync(job.MaterializedConfigPath))!.AsObject();
            Assert.Equal(RepositoryTypes.Plastic, materialized["repositoryType"]!.GetValue<string>());
            Assert.Equal(plasticSpec, materialized["repositoryUrl"]!.GetValue<string>());
            Assert.Equal(plasticSpec, materialized["allowedRepositoryUrls"]!.AsArray()[0]!.GetValue<string>());
            Assert.Equal("/main/Release 3.X/Patch", materialized["branch"]!.GetValue<string>());
        }
        finally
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
}
