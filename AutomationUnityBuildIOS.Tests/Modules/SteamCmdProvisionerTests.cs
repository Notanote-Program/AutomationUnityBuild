using System.Formats.Tar;
using System.IO.Compression;
using System.Net;
using System.Text;
using Xunit;

namespace AutomationUnityBuildIOS.Tests;

public class SteamCmdProvisionerTests
{
    [Fact]
    public void Downloads_UseOfficialValveUrls()
    {
        Assert.Equal("https://steamcdn-a.akamaihd.net/client/installer/steamcmd.zip", SteamCmdDownloads.Windows.Url);
        Assert.True(SteamCmdDownloads.Windows.IsZip);
        Assert.Equal("steamcmd.exe", SteamCmdDownloads.Windows.ExecutableFileName);

        Assert.Equal("https://steamcdn-a.akamaihd.net/client/installer/steamcmd_linux.tar.gz", SteamCmdDownloads.Linux.Url);
        Assert.False(SteamCmdDownloads.Linux.IsZip);
        Assert.Equal("steamcmd.sh", SteamCmdDownloads.Linux.ExecutableFileName);

        Assert.Equal("https://steamcdn-a.akamaihd.net/client/installer/steamcmd_osx.tar.gz", SteamCmdDownloads.MacOs.Url);
        Assert.False(SteamCmdDownloads.MacOs.IsZip);
        Assert.Equal("steamcmd.sh", SteamCmdDownloads.MacOs.ExecutableFileName);
    }

    [Fact]
    public async Task EnsureAsync_DownloadsExtractsAndReusesCache()
    {
        string root = TestHelpers.CreateTempDir();
        try
        {
            string cacheDirectory = Path.Combine(root, "tools", "steamcmd");
            byte[] zipBytes = CreateZip(("steamcmd.exe", Encoding.UTF8.GetBytes("stub")));
            var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(zipBytes)
            });

            using var httpClient = new HttpClient(handler);
            using BuildLogger logger = TestHelpers.CreateTestLogger();
            var provisioner = new SteamCmdProvisioner(logger, cacheDirectory, httpClient, SteamCmdDownloads.Windows);

            string first = await provisioner.EnsureAsync();
            string second = await provisioner.EnsureAsync();

            Assert.Equal(Path.Combine(cacheDirectory, "steamcmd.exe"), first);
            Assert.Equal(first, second);
            Assert.True(File.Exists(first));
            Assert.Equal(1, handler.RequestCount);
            Assert.Equal(SteamCmdDownloads.Windows.Url, handler.RequestedUris[0].ToString());
            Assert.Empty(Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(cacheDirectory)!, ".steamcmd-*"));
        }
        finally
        {
            TestHelpers.CleanupTempDir(root);
        }
    }

    [Fact]
    public async Task EnsureAsync_ExtractsTarGzForUnixDownload()
    {
        string root = TestHelpers.CreateTempDir();
        try
        {
            string cacheDirectory = Path.Combine(root, "tools", "steamcmd");
            byte[] tarGzBytes = CreateTarGz(
                ("steamcmd.sh", Encoding.UTF8.GetBytes("#!/bin/bash")),
                ("linux32/steamcmd", Encoding.UTF8.GetBytes("stub")));
            var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(tarGzBytes)
            });

            using var httpClient = new HttpClient(handler);
            using BuildLogger logger = TestHelpers.CreateTestLogger();
            var provisioner = new SteamCmdProvisioner(logger, cacheDirectory, httpClient, SteamCmdDownloads.Linux);

            string result = await provisioner.EnsureAsync();

            Assert.Equal(Path.Combine(cacheDirectory, "steamcmd.sh"), result);
            Assert.True(File.Exists(result));
            Assert.True(File.Exists(Path.Combine(cacheDirectory, "linux32", "steamcmd")));
            Assert.Equal(SteamCmdDownloads.Linux.Url, handler.RequestedUris[0].ToString());
        }
        finally
        {
            TestHelpers.CleanupTempDir(root);
        }
    }

    [Fact]
    public async Task EnsureAsync_ThrowsWhenArchiveIsMissingExecutable()
    {
        string root = TestHelpers.CreateTempDir();
        try
        {
            string cacheDirectory = Path.Combine(root, "tools", "steamcmd");
            byte[] zipBytes = CreateZip(("readme.txt", Encoding.UTF8.GetBytes("no executable")));
            var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(zipBytes)
            });

            using var httpClient = new HttpClient(handler);
            using BuildLogger logger = TestHelpers.CreateTestLogger();
            var provisioner = new SteamCmdProvisioner(logger, cacheDirectory, httpClient, SteamCmdDownloads.Windows);

            await Assert.ThrowsAsync<InvalidOperationException>(() => provisioner.EnsureAsync());
            Assert.False(File.Exists(Path.Combine(cacheDirectory, "steamcmd.exe")));
        }
        finally
        {
            TestHelpers.CleanupTempDir(root);
        }
    }

    [Fact]
    public void EnsureArchiveEntryStaysUnderDestination_RejectsTraversal()
    {
        string destination = TestHelpers.CreateTempDir();
        try
        {
            Assert.Throws<InvalidOperationException>(() =>
                SteamCmdProvisioner.EnsureArchiveEntryStaysUnderDestination("../evil.txt", destination));
            Assert.Throws<InvalidOperationException>(() =>
                SteamCmdProvisioner.EnsureArchiveEntryStaysUnderDestination("nested/../../evil.txt", destination));

            SteamCmdProvisioner.EnsureArchiveEntryStaysUnderDestination("linux32/steamcmd", destination);
        }
        finally
        {
            TestHelpers.CleanupTempDir(destination);
        }
    }

    [Fact]
    public void ExtractArchive_RejectsZipTraversal()
    {
        string root = TestHelpers.CreateTempDir();
        try
        {
            string archivePath = Path.Combine(root, "evil.zip");
            File.WriteAllBytes(archivePath, CreateZip(("../evil.txt", Encoding.UTF8.GetBytes("evil"))));
            string destination = Path.Combine(root, "out");
            Directory.CreateDirectory(destination);

            Assert.Throws<InvalidOperationException>(() =>
                SteamCmdProvisioner.ExtractArchive(archivePath, SteamCmdDownloads.Windows, destination));
            Assert.False(File.Exists(Path.Combine(root, "evil.txt")));
        }
        finally
        {
            TestHelpers.CleanupTempDir(root);
        }
    }

    private static byte[] CreateZip(params (string Name, byte[] Content)[] entries)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, byte[] content) in entries)
            {
                ZipArchiveEntry entry = archive.CreateEntry(name);
                using Stream entryStream = entry.Open();
                entryStream.Write(content);
            }
        }

        return stream.ToArray();
    }

    private static byte[] CreateTarGz(params (string Name, byte[] Content)[] entries)
    {
        using var stream = new MemoryStream();
        using (var gzip = new GZipStream(stream, CompressionLevel.Fastest, leaveOpen: true))
        using (var writer = new TarWriter(gzip, TarEntryFormat.Pax, leaveOpen: true))
        {
            foreach ((string name, byte[] content) in entries)
            {
                var entry = new PaxTarEntry(TarEntryType.RegularFile, name)
                {
                    DataStream = new MemoryStream(content)
                };
                writer.WriteEntry(entry);
            }
        }

        return stream.ToArray();
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public int RequestCount { get; private set; }
        public List<Uri> RequestedUris { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            RequestedUris.Add(request.RequestUri!);
            return Task.FromResult(responder(request));
        }
    }
}
