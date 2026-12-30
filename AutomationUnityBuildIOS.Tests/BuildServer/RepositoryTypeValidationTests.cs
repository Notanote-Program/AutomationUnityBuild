using System.Reflection;
using BuildServer;
using Xunit;

namespace AutomationUnityBuildIOS.Tests.BuildServer;

public sealed class RepositoryTypeValidationTests
{
    private const string TuanjieSpec = "Notanote@tj_6c98aeac_9a28_4a5c_88f5_90db1804437e@cloud.cn";

    [Fact]
    public void NormalizeRepositoryType_UnknownValue_ThrowsClientError()
    {
        TargetInvocationException ex = Assert.Throws<TargetInvocationException>(() => InvokeNormalizeRepositoryType("svn"));
        Assert.IsType<InvalidOperationException>(ex.InnerException);
    }

    [Fact]
    public void NormalizeRepositoryType_Aliases_MapToCanonicalValues()
    {
        Assert.Equal(RepositoryTypes.Git, InvokeNormalizeRepositoryType(null));
        Assert.Equal(RepositoryTypes.Plastic, InvokeNormalizeRepositoryType("PlasticSCM"));
        Assert.Equal(RepositoryTypes.Plastic, InvokeNormalizeRepositoryType("tuanjieDevOps"));
    }

    [Fact]
    public void ValidateRepositoryUrl_PlasticSpec_WithCloudWhitelist_Passes()
    {
        var options = new BuildServerOptions { AllowedRepositoryHosts = ["cloud.cn"] };
        string result = InvokeValidateRepositoryUrl(TuanjieSpec, RepositoryTypes.Plastic, options);
        Assert.Equal(TuanjieSpec, result);
    }

    [Fact]
    public void ValidateRepositoryUrl_PlasticSpec_WithGithubOnlyWhitelist_Throws()
    {
        var options = new BuildServerOptions { AllowedRepositoryHosts = ["github.com", "gitee.com"] };
        TargetInvocationException ex = Assert.Throws<TargetInvocationException>(
            () => InvokeValidateRepositoryUrl(TuanjieSpec, RepositoryTypes.Plastic, options));
        Assert.IsType<InvalidOperationException>(ex.InnerException);
    }

    [Fact]
    public void ValidateRepositoryUrl_PlasticTypeWithGitUrl_Throws()
    {
        TargetInvocationException ex = Assert.Throws<TargetInvocationException>(
            () => InvokeValidateRepositoryUrl("https://github.com/org/game.git", RepositoryTypes.Plastic, new BuildServerOptions()));
        Assert.IsType<InvalidOperationException>(ex.InnerException);
    }

    [Fact]
    public void ValidateRepositoryUrl_GitTypeWithGithubUrl_Passes()
    {
        var options = new BuildServerOptions { AllowedRepositoryHosts = ["github.com"] };
        string result = InvokeValidateRepositoryUrl("https://github.com/org/game.git", RepositoryTypes.Git, options);
        Assert.Equal("https://github.com/org/game.git", result);
    }

    [Fact]
    public void DeriveProjectDirectoryName_PlasticSpec_UsesRepositoryName()
    {
        var project = new ProjectRecord
        {
            Name = "Notanote",
            RepositoryType = RepositoryTypes.Plastic,
            RepositoryUrl = TuanjieSpec
        };

        Assert.Equal("Notanote", InvokeDeriveProjectDirectoryName(project));
    }

    private static string InvokeNormalizeRepositoryType(string? value)
    {
        MethodInfo method = typeof(ApiRoutes).GetMethod("NormalizeRepositoryType", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("NormalizeRepositoryType was not found.");
        return (string)method.Invoke(null, [value])!;
    }

    private static string InvokeValidateRepositoryUrl(string value, string? repositoryType, BuildServerOptions options)
    {
        MethodInfo method = typeof(ApiRoutes).GetMethod("ValidateRepositoryUrl", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("ValidateRepositoryUrl was not found.");
        return (string)method.Invoke(null, [value, repositoryType, options])!;
    }

    private static string InvokeDeriveProjectDirectoryName(ProjectRecord project)
    {
        MethodInfo method = typeof(ApiRoutes).GetMethod("DeriveProjectDirectoryName", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("DeriveProjectDirectoryName was not found.");
        return (string)method.Invoke(null, [project])!;
    }
}
