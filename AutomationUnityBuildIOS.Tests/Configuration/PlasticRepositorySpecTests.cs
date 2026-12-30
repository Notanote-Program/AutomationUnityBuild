using Xunit;

namespace AutomationUnityBuildIOS.Tests;

public class PlasticRepositorySpecTests
{
    private const string TuanjieSpec = "YourGame@tj_6c98aeac_9a28_4a5c_88f5_90db1804437e@cloud.cn";

    [Fact]
    public void Normalize_StripsRepPrefixQuotesAndTrailingSlash()
    {
        Assert.Equal(TuanjieSpec, PlasticRepositorySpec.Normalize($"rep:\"{TuanjieSpec}/\""));
    }

    [Fact]
    public void TryParse_TuanjieCloudSpec_ReturnsRepositoryAndServer()
    {
        bool parsed = PlasticRepositorySpec.TryParse(TuanjieSpec, out string repository, out string server);

        Assert.True(parsed);
        Assert.Equal("YourGame", repository);
        Assert.Equal("tj_6c98aeac_9a28_4a5c_88f5_90db1804437e@cloud.cn", server);
    }

    [Fact]
    public void TryParse_SelfHostedSpecWithPort_IsValid()
    {
        bool parsed = PlasticRepositorySpec.TryParse("repo@server.home:8084", out string repository, out string server);

        Assert.True(parsed);
        Assert.Equal("repo", repository);
        Assert.Equal("server.home:8084", server);
    }

    [Fact]
    public void TryParse_GitSshUrl_IsRejected()
    {
        Assert.False(PlasticRepositorySpec.TryParse("git@github.com:company/game.git", out _, out _));
    }

    [Theory]
    [InlineData("")]
    [InlineData("YourGame")]
    [InlineData("@cloud.cn")]
    [InlineData("YourGame@")]
    [InlineData("YourGame @cloud.cn")]
    [InlineData("YourGame@[cloud].cn")]
    [InlineData("YourGame/extra@cloud.cn")]
    public void TryParse_InvalidSpecs_AreRejected(string value)
    {
        Assert.False(PlasticRepositorySpec.TryParse(value, out _, out _));
    }

    [Fact]
    public void ServerHost_UsesCloudHostWithoutOrganizationOrPort()
    {
        Assert.Equal("cloud.cn", PlasticRepositorySpec.ServerHost(TuanjieSpec));
        Assert.Equal("server.home", PlasticRepositorySpec.ServerHost("repo@server.home:8084"));
    }

    [Fact]
    public void DeriveDirectoryName_FromTuanjieSpec_ReturnsRepositoryName()
    {
        Assert.Equal("YourGame", PlasticRepositorySpec.DeriveDirectoryName(TuanjieSpec));
    }

    [Fact]
    public void DeriveDirectoryName_SanitizesUnsafeCharacters()
    {
        Assert.Equal("My_Game", PlasticRepositorySpec.DeriveDirectoryName("My Game@cloud.cn"));
    }

    [Theory]
    [InlineData("/main/Release 3.X/Patch", "br:/main/Release 3.X/Patch")]
    [InlineData("br:/main/Release 3.X/Patch", "br:/main/Release 3.X/Patch")]
    [InlineData("main/Release 3.X/Patch", "br:/main/Release 3.X/Patch")]
    [InlineData("cs:123", "cs:123")]
    [InlineData("lb:Release1.0", "lb:Release1.0")]
    public void ToBranchSpec_MapsBranchAndNonBranchRefs(string branch, string expected)
    {
        Assert.Equal(expected, PlasticRepositorySpec.ToBranchSpec(branch));
    }

    [Fact]
    public void IsBranchRef_NonBranchSpecs_ReturnFalse()
    {
        Assert.True(PlasticRepositorySpec.IsBranchRef("/main/Release 3.X/Patch"));
        Assert.False(PlasticRepositorySpec.IsBranchRef("cs:123"));
        Assert.False(PlasticRepositorySpec.IsBranchRef("lb:Release1.0"));
        Assert.False(PlasticRepositorySpec.IsBranchRef("sh:2"));
        Assert.False(PlasticRepositorySpec.IsBranchRef(""));
    }

    [Fact]
    public void BuildSelector_ProducesPlasticCompatibleSelector()
    {
        string selector = PlasticRepositorySpec.BuildSelector(TuanjieSpec, "/main/Release 3.X/Patch");

        Assert.Contains($"rep \"{TuanjieSpec}\"", selector);
        Assert.Contains("path \"/\"", selector);
        Assert.Contains("smartbranch \"/main/Release 3.X/Patch\"", selector);
    }

    [Fact]
    public void ParseSelector_ReadsRepositoryAndBranchFromWorkspaceFile()
    {
        string selector = $"rep \"{TuanjieSpec}\"\n  path \"/\"\n    smartbranch \"/main/Release 3.X/Patch\"";

        Assert.Equal(TuanjieSpec, PlasticRepositorySpec.ParseSelectorRepository(selector));
        Assert.Equal("/main/Release 3.X/Patch", PlasticRepositorySpec.ParseSelectorBranch(selector));
    }

    [Theory]
    [InlineData(null, "git")]
    [InlineData("", "git")]
    [InlineData("git", "git")]
    [InlineData("plastic", "plastic")]
    [InlineData("PlasticSCM", "plastic")]
    [InlineData("tuanjieDevOps", "plastic")]
    public void RepositoryTypes_Normalize_MapsAliases(string? input, string expected)
    {
        Assert.Equal(expected, RepositoryTypes.Normalize(input));
    }

    [Fact]
    public void RepositoryTypes_IsKnown_RejectsUnknownValue()
    {
        Assert.True(RepositoryTypes.IsKnown("git"));
        Assert.True(RepositoryTypes.IsKnown("plastic"));
        Assert.False(RepositoryTypes.IsKnown("svn"));
    }
}
