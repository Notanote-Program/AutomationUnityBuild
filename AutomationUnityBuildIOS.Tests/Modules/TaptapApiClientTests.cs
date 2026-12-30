using System.Text;
using Xunit;

namespace AutomationUnityBuildIOS.Tests;

public class TaptapApiClientTests
{
    [Fact]
    public void BuildSignParts_MatchesTapTapSignatureFormat()
    {
        string headersPart = "x-tap-nonce:q1w2e3r4\nx-tap-ts:1692347090";
        string signParts = TaptapApiClient.BuildSignParts(
            "GET",
            "/apk/v1/upload-params?app_id=187168&file_name=example.apk&client_id=client123",
            headersPart,
            "");

        Assert.Equal(
            "GET\n/apk/v1/upload-params?app_id=187168&file_name=example.apk&client_id=client123\nx-tap-nonce:q1w2e3r4\nx-tap-ts:1692347090\n\n",
            signParts);
    }

    [Fact]
    public void ComputeSignature_MatchesIndependentHmacVector()
    {
        string headersPart = "x-tap-nonce:q1w2e3r4\nx-tap-ts:1692347090";
        string signParts = TaptapApiClient.BuildSignParts(
            "GET",
            "/apk/v1/upload-params?app_id=187168&file_name=example.apk&client_id=client123",
            headersPart,
            "");

        string signature = TaptapApiClient.ComputeSignature("test_secret", signParts);

        Assert.Equal("0nhnlP4H9/L6ZjZQZBzKe1skzZT0P97N7fgIrwAjZ6M=", signature);
    }

    [Fact]
    public async Task RequestUploadParamsAsync_SendsSignedRequestAndParsesResponse()
    {
        const string responseBody = """
            {
              "data": {
                "url": "https://oss.example.com/upload/187168-test.apk",
                "method": "PUT",
                "headers": {
                  "content-type": "application/vnd.android.package-archive",
                  "host": "oss.example.com",
                  "x-oss-date": "20240923T113220Z"
                }
              },
              "success": true
            }
            """;
        var handler = new StubHttpHandler(_ => new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent(responseBody, Encoding.UTF8, "application/json")
        });
        using var httpClient = new HttpClient(handler);
        var client = new TaptapApiClient(
            httpClient,
            "https://cloud.tapapis.cn",
            "187168",
            "client123",
            "test_secret",
            TestHelpers.CreateTestLogger(),
            unixTimeProvider: () => 1692347090,
            nonceProvider: () => "q1w2e3r4");

        TaptapUploadRequest upload = await client.RequestUploadParamsAsync("Notanote_TapTap_3.4.0.apk");

        CapturedRequest captured = Assert.Single(handler.Requests);
        Assert.Equal("GET", captured.Method);
        Assert.Equal(
            "https://cloud.tapapis.cn/apk/v1/upload-params?app_id=187168&file_name=Notanote_TapTap_3_4_0.apk&client_id=client123",
            captured.Url);
        Assert.Equal("1692347090", captured.Headers["X-Tap-Ts"]);
        Assert.Equal("q1w2e3r4", captured.Headers["X-Tap-Nonce"]);
        Assert.False(string.IsNullOrWhiteSpace(captured.Headers["X-Tap-Sign"]));
        Assert.Empty(captured.Body);

        Assert.Equal("https://oss.example.com/upload/187168-test.apk", upload.Url);
        Assert.Equal("PUT", upload.Method);
        Assert.Equal("application/vnd.android.package-archive", upload.Headers["content-type"]);
        Assert.Equal("oss.example.com", upload.Headers["host"]);
    }

    [Fact]
    public async Task RequestUploadParamsAsync_WhenSuccessFalse_Throws()
    {
        var handler = new StubHttpHandler(_ => new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent("{\"success\":false,\"data\":null}", Encoding.UTF8, "application/json")
        });
        using var httpClient = new HttpClient(handler);
        var client = new TaptapApiClient(
            httpClient,
            "https://cloud.tapapis.cn",
            "187168",
            "client123",
            "test_secret",
            TestHelpers.CreateTestLogger());

        await Assert.ThrowsAsync<InvalidOperationException>(() => client.RequestUploadParamsAsync("game.apk"));
    }

    [Fact]
    public async Task UploadApkAsync_SendsApkWithReturnedHeaders()
    {
        byte[] apkBytes = [1, 2, 3, 4, 5];
        var handler = new StubHttpHandler(_ => new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent("{\"ok\":true}", Encoding.UTF8, "application/json")
        });
        using var httpClient = new HttpClient(handler);
        var client = new TaptapApiClient(
            httpClient,
            "https://cloud.tapapis.cn",
            "187168",
            "client123",
            "test_secret",
            TestHelpers.CreateTestLogger());
        string tempDir = TestHelpers.CreateTempDir();
        try
        {
            string apkPath = Path.Combine(tempDir, "game.apk");
            await File.WriteAllBytesAsync(apkPath, apkBytes);
            var upload = new TaptapUploadRequest(
                "https://oss.example.com/upload/187168-test.apk",
                "PUT",
                new Dictionary<string, string>
                {
                    ["content-type"] = "application/vnd.android.package-archive",
                    ["host"] = "oss.example.com",
                    ["x-oss-date"] = "20240923T113220Z",
                    ["content-length"] = "5"
                });

            string body = await client.UploadApkAsync(upload, apkPath);

            Assert.Equal("{\"ok\":true}", body);
            CapturedRequest captured = Assert.Single(handler.Requests);
            Assert.Equal("PUT", captured.Method);
            Assert.Equal("https://oss.example.com/upload/187168-test.apk", captured.Url);
            Assert.Equal(apkBytes, captured.Body);
            Assert.Equal("oss.example.com", captured.Headers["Host"]);
            Assert.Equal("20240923T113220Z", captured.Headers["x-oss-date"]);
            Assert.Contains("application/vnd.android.package-archive", captured.Headers["Content-Type"]);
        }
        finally
        {
            TestHelpers.CleanupTempDir(tempDir);
        }
    }

    [Fact]
    public async Task UploadApkAsync_WhenFailed_Throws()
    {
        var handler = new StubHttpHandler(_ => new HttpResponseMessage(System.Net.HttpStatusCode.Forbidden)
        {
            Content = new StringContent("AccessDenied", Encoding.UTF8, "text/plain")
        });
        using var httpClient = new HttpClient(handler);
        var client = new TaptapApiClient(
            httpClient,
            "https://cloud.tapapis.cn",
            "187168",
            "client123",
            "test_secret",
            TestHelpers.CreateTestLogger());
        string tempDir = TestHelpers.CreateTempDir();
        try
        {
            string apkPath = Path.Combine(tempDir, "game.apk");
            await File.WriteAllBytesAsync(apkPath, [1, 2, 3]);
            var upload = new TaptapUploadRequest(
                "https://oss.example.com/upload/187168-test.apk",
                "PUT",
                new Dictionary<string, string>());

            InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
                () => client.UploadApkAsync(upload, apkPath));
            Assert.Contains("403", ex.Message);
        }
        finally
        {
            TestHelpers.CleanupTempDir(tempDir);
        }
    }

    private sealed record CapturedRequest(
        string Method,
        string Url,
        Dictionary<string, string> Headers,
        byte[] Body);

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public List<CapturedRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            byte[] body = request.Content is null
                ? []
                : await request.Content.ReadAsByteArrayAsync(cancellationToken);
            Dictionary<string, string> headers = new(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(request.Headers.Host))
            {
                headers["Host"] = request.Headers.Host;
            }

            foreach (KeyValuePair<string, IEnumerable<string>> header in request.Headers)
            {
                headers[header.Key] = string.Join(",", header.Value);
            }

            if (request.Content is not null)
            {
                foreach (KeyValuePair<string, IEnumerable<string>> header in request.Content.Headers)
                {
                    headers[header.Key] = string.Join(",", header.Value);
                }
            }

            Requests.Add(new CapturedRequest(request.Method.Method, request.RequestUri!.ToString(), headers, body));
            return responder(request);
        }
    }
}
