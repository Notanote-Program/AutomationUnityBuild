using Xunit;

namespace AutomationUnityBuildIOS.Tests;

public class BuildProfileScannerTests
{
    private static string CreateProjectWithProfiles(string tempDir)
    {
        string profileDir = Path.Combine(tempDir, "Assets", "Settings", "Build Profiles");
        Directory.CreateDirectory(profileDir);

        File.WriteAllText(Path.Combine(profileDir, "AndroidTapTapRelease.asset"), """
            %YAML 1.1
            %TAG !u! tag:unity3d.com,2011:
            --- !u!114 &11400000
            MonoBehaviour:
              m_ObjectHideFlags: 0
              m_Script: {fileID: 15003, guid: 0000000000000000e000000000000000, type: 0}
              m_Name: AndroidTapTapRelease
              m_EditorClassIdentifier: 
              m_AssetVersion: 1
              m_BuildTarget: 13
              m_Subtarget: 0
              m_PlatformId: b9b35072a6f44c2e863f17467ea3dc13
              m_PlatformBuildProfile:
                rid: 3862865850376126475
            """);

        File.WriteAllText(Path.Combine(profileDir, "WindowsRelease.asset"), """
            %YAML 1.1
            %TAG !u! tag:unity3d.com,2011:
            --- !u!114 &11400000
            MonoBehaviour:
              m_Script: {fileID: 15003, guid: 0000000000000000e000000000000000, type: 0}
              m_Name: WindowsRelease
              m_AssetVersion: 1
              m_BuildTarget: 19
              m_Subtarget: 2
              m_PlatformId: 11111111111111111111111111111111
              m_PlatformBuildProfile:
                rid: 1
            """);

        File.WriteAllText(Path.Combine(profileDir, "NotAProfile.asset"), """
            %YAML 1.1
            %TAG !u! tag:unity3d.com,2011:
            --- !u!114 &-6453590059136016362
            MonoBehaviour:
              m_Script: {fileID: 11500000, guid: 7f64f689317e344bd94dad777079b3bb, type: 3}
              m_Name: 
              m_EditorClassIdentifier: Unity.AdaptivePerformance.Google.Android::GoogleAndroidProviderLoader
            """);

        return tempDir;
    }

    [Fact]
    public void Scan_FindsOnlyBuildProfileAssets()
    {
        string tempDir = TestHelpers.CreateTempDir();
        try
        {
            CreateProjectWithProfiles(tempDir);

            IReadOnlyList<BuildProfileAsset> profiles = BuildProfileScanner.Scan(tempDir);

            Assert.Equal(2, profiles.Count);
            BuildProfileAsset android = Assert.Single(profiles, profile => profile.Name == "AndroidTapTapRelease");
            Assert.Equal("Assets/Settings/Build Profiles/AndroidTapTapRelease.asset", android.AssetPath);
            Assert.Equal("Android", android.BuildTargetName);
            Assert.Equal(BuildProfileScanner.PlatformAndroid, android.Platform);

            BuildProfileAsset windows = Assert.Single(profiles, profile => profile.Name == "WindowsRelease");
            Assert.Equal("StandaloneWindows64", windows.BuildTargetName);
            Assert.Equal(BuildProfileScanner.PlatformSteam, windows.Platform);
        }
        finally
        {
            TestHelpers.CleanupTempDir(tempDir);
        }
    }

    [Fact]
    public void ValidateProfileForPlatform_MatchingPlatform_ReturnsNull()
    {
        string tempDir = TestHelpers.CreateTempDir();
        try
        {
            CreateProjectWithProfiles(tempDir);
            Assert.Null(BuildProfileScanner.ValidateProfileForPlatform(
                tempDir, "Assets/Settings/Build Profiles/AndroidTapTapRelease.asset", "taptap"));
            Assert.Null(BuildProfileScanner.ValidateProfileForPlatform(
                tempDir, "Assets/Settings/Build Profiles/WindowsRelease.asset", "steam"));
        }
        finally
        {
            TestHelpers.CleanupTempDir(tempDir);
        }
    }

    [Fact]
    public void ValidateProfileForPlatform_MissingFile_ReturnsError()
    {
        string tempDir = TestHelpers.CreateTempDir();
        try
        {
            CreateProjectWithProfiles(tempDir);
            string? error = BuildProfileScanner.ValidateProfileForPlatform(
                tempDir, "Assets/Settings/Build Profiles/Missing.asset", "android");
            Assert.NotNull(error);
            Assert.Contains("不存在", error);
        }
        finally
        {
            TestHelpers.CleanupTempDir(tempDir);
        }
    }

    [Fact]
    public void ValidateProfileForPlatform_PlatformMismatch_ReturnsError()
    {
        string tempDir = TestHelpers.CreateTempDir();
        try
        {
            CreateProjectWithProfiles(tempDir);
            string? error = BuildProfileScanner.ValidateProfileForPlatform(
                tempDir, "Assets/Settings/Build Profiles/WindowsRelease.asset", "ios");
            Assert.NotNull(error);
            Assert.Contains("不匹配", error);
        }
        finally
        {
            TestHelpers.CleanupTempDir(tempDir);
        }
    }

    [Fact]
    public void ValidateProfileForPlatform_NonProfileAsset_ReturnsError()
    {
        string tempDir = TestHelpers.CreateTempDir();
        try
        {
            CreateProjectWithProfiles(tempDir);
            string? error = BuildProfileScanner.ValidateProfileForPlatform(
                tempDir, "Assets/Settings/Build Profiles/NotAProfile.asset", "android");
            Assert.NotNull(error);
            Assert.Contains("不是有效的", error);
        }
        finally
        {
            TestHelpers.CleanupTempDir(tempDir);
        }
    }
}
