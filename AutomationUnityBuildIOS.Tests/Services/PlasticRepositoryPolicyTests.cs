using Xunit;

namespace AutomationUnityBuildIOS.Tests;

public class PlasticRepositoryPolicyTests
{
    private const string TuanjieSpec = "YourGame@tj_6c98aeac_9a28_4a5c_88f5_90db1804437e@cloud.cn";
    private static BuildLogger CreateLogger() => TestHelpers.CreateTestLogger();

    [Fact]
    public void Validate_ValidPlasticSpec_DoesNotThrow()
    {
        BuildConfig config = new()
        {
            RepositoryType = RepositoryTypes.Plastic,
            RepositoryUrl = TuanjieSpec
        };

        GitRepositoryPolicy.Validate(config, CreateLogger());
    }

    [Fact]
    public void Validate_PlasticTypeWithGitUrl_Throws()
    {
        BuildConfig config = new()
        {
            RepositoryType = RepositoryTypes.Plastic,
            RepositoryUrl = "https://github.com/company/game.git"
        };

        Assert.Throws<InvalidOperationException>(() => GitRepositoryPolicy.Validate(config, CreateLogger()));
    }

    [Fact]
    public void Validate_PlasticInWhitelist_DoesNotThrow()
    {
        BuildConfig config = new()
        {
            RepositoryType = RepositoryTypes.Plastic,
            RepositoryUrl = TuanjieSpec,
            AllowedRepositoryUrls = ["yourgame@TJ_6C98AEAC_9A28_4A5C_88F5_90DB1804437E@cloud.cn"]
        };

        GitRepositoryPolicy.Validate(config, CreateLogger());
    }

    [Fact]
    public void Validate_PlasticNotInWhitelist_Throws()
    {
        BuildConfig config = new()
        {
            RepositoryType = RepositoryTypes.Plastic,
            RepositoryUrl = TuanjieSpec,
            AllowedRepositoryUrls = ["Other@tj_6c98aeac_9a28_4a5c_88f5_90db1804437e@cloud.cn"]
        };

        Assert.Throws<InvalidOperationException>(() => GitRepositoryPolicy.Validate(config, CreateLogger()));
    }

    [Fact]
    public void Validate_GitTypeWithPlasticSpec_UsesGitValidation()
    {
        BuildConfig config = new()
        {
            RepositoryType = RepositoryTypes.Git,
            RepositoryUrl = TuanjieSpec,
            AllowedRepositoryUrls = [TuanjieSpec]
        };

        // Git 策略只校验格式（无空白、无方括号）与白名单，不要求 GitHub 地址。
        GitRepositoryPolicy.Validate(config, CreateLogger());
    }
}
