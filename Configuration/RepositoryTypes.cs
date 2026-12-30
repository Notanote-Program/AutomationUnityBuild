namespace AutomationUnityBuildIOS;

/// <summary>
/// 仓库类型：git（默认）与 plastic（Unity VCS / Plastic SCM，含团结 DevOps 托管的 Plastic 仓库）。
/// 同时被 BuildServer 通过 csproj Link 方式复用，保持独立、不依赖其它类型。
/// </summary>
internal static class RepositoryTypes
{
    public const string Git = "git";
    public const string Plastic = "plastic";

    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Git;
        }

        string normalized = value.Trim().ToLowerInvariant();
        return normalized switch
        {
            Git or "github" or "gitee" or "gitlab" => Git,
            Plastic or "plasticscm" or "plastic-scm" or "uvcs" or "unityvcs" or "unity-vcs"
                or "tuanjie" or "tuanjie-devops" or "tuanjiedevops" or "unity-devops" or "unitydevops" => Plastic,
            _ => normalized
        };
    }

    public static bool IsKnown(string? value)
    {
        string normalized = Normalize(value);
        return normalized is Git or Plastic;
    }

    public static bool IsPlastic(string? value)
    {
        return string.Equals(Normalize(value), Plastic, StringComparison.Ordinal);
    }
}
