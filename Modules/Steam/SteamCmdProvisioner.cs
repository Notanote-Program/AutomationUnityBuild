using System.Formats.Tar;
using System.IO.Compression;

namespace AutomationUnityBuildIOS;

internal sealed record SteamCmdDownload(
    string PlatformKey,
    string Url,
    string ArchiveExtension,
    bool IsZip,
    string ExecutableFileName);

internal static class SteamCmdDownloads
{
    public static readonly SteamCmdDownload Windows = new(
        "win-x64",
        "https://steamcdn-a.akamaihd.net/client/installer/steamcmd.zip",
        ".zip",
        IsZip: true,
        "steamcmd.exe");

    public static readonly SteamCmdDownload Linux = new(
        "linux-x64",
        "https://steamcdn-a.akamaihd.net/client/installer/steamcmd_linux.tar.gz",
        ".tar.gz",
        IsZip: false,
        "steamcmd.sh");

    public static readonly SteamCmdDownload MacOs = new(
        "osx-x64",
        "https://steamcdn-a.akamaihd.net/client/installer/steamcmd_osx.tar.gz",
        ".tar.gz",
        IsZip: false,
        "steamcmd.sh");

    public static SteamCmdDownload ForCurrentPlatform()
    {
        if (OperatingSystem.IsWindows())
        {
            return Windows;
        }

        return OperatingSystem.IsMacOS() ? MacOs : Linux;
    }

    public static string DefaultCacheDirectory()
    {
        string localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localData))
        {
            localData = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".local",
                "share");
        }

        return Path.GetFullPath(Path.Combine(localData, "AutomationUnityBuildIOS", "tools", "steamcmd"));
    }
}

internal sealed class SteamCmdProvisioner(
    BuildLogger logger,
    string cacheDirectory,
    HttpClient httpClient,
    SteamCmdDownload? download = null)
{
    private readonly SteamCmdDownload _download = download ?? SteamCmdDownloads.ForCurrentPlatform();

    public string CacheDirectory => cacheDirectory;
    public string ExecutablePath => Path.Combine(cacheDirectory, _download.ExecutableFileName);

    public async Task<string> EnsureAsync(CancellationToken cancellationToken = default)
    {
        if (File.Exists(ExecutablePath))
        {
            logger.Info($"使用已缓存的 steamcmd: {ExecutablePath}");
            return ExecutablePath;
        }

        string fullCacheDirectory = Path.GetFullPath(cacheDirectory);
        string parentDirectory = Path.GetDirectoryName(fullCacheDirectory)
            ?? throw new InvalidOperationException($"无法确定 steamcmd 缓存目录的父目录: {cacheDirectory}");
        Directory.CreateDirectory(parentDirectory);

        string operationId = Guid.NewGuid().ToString("N");
        string archivePath = Path.Combine(parentDirectory, $".steamcmd-download-{operationId}{_download.ArchiveExtension}");
        string stagingDirectory = Path.Combine(parentDirectory, $".steamcmd-staging-{operationId}");

        try
        {
            logger.Info($"未找到 steamcmd，自动从 Valve 官方 CDN 下载: {_download.Url}");
            logger.Info($"steamcmd 缓存目录: {fullCacheDirectory}");
            await DownloadAsync(archivePath, cancellationToken);

            Directory.CreateDirectory(stagingDirectory);
            ExtractArchive(archivePath, _download, stagingDirectory);

            string stagedExecutable = Path.Combine(stagingDirectory, _download.ExecutableFileName);
            if (!File.Exists(stagedExecutable))
            {
                throw new InvalidOperationException(
                    $"steamcmd 压缩包解压后缺少 {_download.ExecutableFileName}，下载内容可能不完整。");
            }

            if (File.Exists(ExecutablePath))
            {
                return ExecutablePath;
            }

            if (Directory.Exists(fullCacheDirectory))
            {
                Directory.Delete(fullCacheDirectory, recursive: true);
            }

            Directory.Move(stagingDirectory, fullCacheDirectory);
            logger.Info($"steamcmd 已下载并缓存: {ExecutablePath}");
            return ExecutablePath;
        }
        finally
        {
            TryDeleteFile(archivePath);
            TryDeleteDirectory(stagingDirectory);
        }
    }

    private async Task DownloadAsync(string destinationPath, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await httpClient.GetAsync(
                _download.Url,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            response.EnsureSuccessStatusCode();
            await using FileStream file = File.Create(destinationPath);
            await response.Content.CopyToAsync(file, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new InvalidOperationException(
                $"自动下载 steamcmd 失败: {ex.Message}。请检查网络，或在配置里用 steamCmdPath 指定已有的 steamcmd。",
                ex);
        }

        var info = new FileInfo(destinationPath);
        logger.Info($"steamcmd 下载完成（{info.Length} 字节）。");
    }

    internal static void ExtractArchive(string archivePath, SteamCmdDownload download, string destinationDirectory)
    {
        if (download.IsZip)
        {
            ValidateZipEntries(archivePath, destinationDirectory);
            ZipFile.ExtractToDirectory(archivePath, destinationDirectory, overwriteFiles: true);
        }
        else
        {
            ValidateTarGzEntries(archivePath, destinationDirectory);
            using FileStream archive = File.OpenRead(archivePath);
            using var gzip = new GZipStream(archive, CompressionMode.Decompress);
            TarFile.ExtractToDirectory(gzip, destinationDirectory, overwriteFiles: true);
        }

        EnsureUnixExecutables(destinationDirectory, download);
    }

    private static void ValidateZipEntries(string archivePath, string destinationDirectory)
    {
        using ZipArchive archive = ZipFile.OpenRead(archivePath);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            EnsureArchiveEntryStaysUnderDestination(entry.FullName, destinationDirectory);
            int unixFileType = (entry.ExternalAttributes >> 16) & 0xF000;
            if (unixFileType == 0xA000)
            {
                throw new InvalidOperationException($"steamcmd 压缩包不能包含符号链接: {entry.FullName}");
            }
        }
    }

    private static void ValidateTarGzEntries(string archivePath, string destinationDirectory)
    {
        using FileStream archive = File.OpenRead(archivePath);
        using var gzip = new GZipStream(archive, CompressionMode.Decompress);
        using var reader = new TarReader(gzip);
        TarEntry? entry;
        while ((entry = reader.GetNextEntry()) is not null)
        {
            EnsureArchiveEntryStaysUnderDestination(entry.Name, destinationDirectory);
            if (entry.EntryType is not (TarEntryType.Directory or
                                        TarEntryType.DirectoryList or
                                        TarEntryType.RegularFile or
                                        TarEntryType.V7RegularFile or
                                        TarEntryType.ContiguousFile))
            {
                throw new InvalidOperationException(
                    $"steamcmd 压缩包包含不支持的 TAR 条目类型 {entry.EntryType}: {entry.Name}");
            }
        }
    }

    internal static void EnsureArchiveEntryStaysUnderDestination(string entryName, string destinationDirectory)
    {
        if (string.IsNullOrWhiteSpace(entryName) || entryName.Any(char.IsControl))
        {
            throw new InvalidOperationException("steamcmd 压缩包包含空路径或控制字符路径。");
        }

        string normalizedEntryName = entryName
            .Replace('/', Path.DirectorySeparatorChar)
            .Replace('\\', Path.DirectorySeparatorChar);
        string destinationBase = Path.GetFullPath(destinationDirectory)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string destinationRoot = destinationBase + Path.DirectorySeparatorChar;
        string destinationPath = Path.GetFullPath(Path.Combine(destinationBase, normalizedEntryName));
        StringComparison comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        if (!destinationPath.Equals(destinationBase, comparison) &&
            !destinationPath.StartsWith(destinationRoot, comparison))
        {
            throw new InvalidOperationException($"steamcmd 压缩包包含越界路径: {entryName}");
        }
    }

    private static void EnsureUnixExecutables(string directory, SteamCmdDownload download)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        TrySetUnixExecutable(Path.Combine(directory, download.ExecutableFileName));
        foreach (string file in Directory.EnumerateFiles(directory, "steamcmd", SearchOption.AllDirectories))
        {
            TrySetUnixExecutable(file);
        }
    }

    private static void TrySetUnixExecutable(string path)
    {
        if (OperatingSystem.IsWindows() || !File.Exists(path))
        {
            return;
        }

        try
        {
            UnixFileMode mode = File.GetUnixFileMode(path);
            File.SetUnixFileMode(
                path,
                mode | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
        }
    }
}
