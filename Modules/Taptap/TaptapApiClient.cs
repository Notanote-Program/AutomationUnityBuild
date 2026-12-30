using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AutomationUnityBuildIOS;

internal sealed record TaptapUploadRequest(string Url, string Method, IReadOnlyDictionary<string, string> Headers);

internal sealed class TaptapApiClient
{
    private const string UploadParamsPath = "/apk/v1/upload-params";

    private readonly HttpClient _httpClient;
    private readonly string _apiEndpoint;
    private readonly string _appId;
    private readonly string _clientId;
    private readonly string _serverSecret;
    private readonly BuildLogger _logger;
    private readonly Func<long> _unixTimeProvider;
    private readonly Func<string> _nonceProvider;

    public TaptapApiClient(HttpClient httpClient, BuildConfig config, BuildLogger logger)
        : this(
            httpClient,
            config.TaptapApiEndpoint,
            config.TaptapAppId,
            config.TaptapClientId,
            config.TaptapServerSecret,
            logger)
    {
    }

    public TaptapApiClient(
        HttpClient httpClient,
        string apiEndpoint,
        string appId,
        string clientId,
        string serverSecret,
        BuildLogger logger,
        Func<long>? unixTimeProvider = null,
        Func<string>? nonceProvider = null)
    {
        _httpClient = httpClient;
        _apiEndpoint = apiEndpoint.TrimEnd('/');
        _appId = appId.Trim();
        _clientId = clientId.Trim();
        _serverSecret = serverSecret.Trim();
        _logger = logger;
        _unixTimeProvider = unixTimeProvider ?? (() => DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        _nonceProvider = nonceProvider ?? CreateNonce;
    }

    public async Task<TaptapUploadRequest> RequestUploadParamsAsync(string fileName, CancellationToken cancellationToken = default)
    {
        string normalizedFileName = TaptapFileNames.ToUploadFileName(fileName);
        string pathAndQuery =
            $"{UploadParamsPath}?app_id={Uri.EscapeDataString(_appId)}" +
            $"&file_name={Uri.EscapeDataString(normalizedFileName)}" +
            $"&client_id={Uri.EscapeDataString(_clientId)}";
        string ts = _unixTimeProvider().ToString(CultureInfo.InvariantCulture);
        string nonce = _nonceProvider();
        string headersPart = $"x-tap-nonce:{nonce}\nx-tap-ts:{ts}";
        string sign = ComputeSignature(_serverSecret, BuildSignParts("GET", pathAndQuery, headersPart, ""));

        using var request = new HttpRequestMessage(HttpMethod.Get, _apiEndpoint + pathAndQuery);
        request.Headers.TryAddWithoutValidation("X-Tap-Ts", ts);
        request.Headers.TryAddWithoutValidation("X-Tap-Nonce", nonce);
        request.Headers.TryAddWithoutValidation("X-Tap-Sign", sign);

        _logger.Info($"TapTap 获取上传参数: appId={_appId}, file={normalizedFileName}");
        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken);
        string responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"TapTap 获取上传参数失败 ({(int)response.StatusCode} {response.StatusCode}): {responseBody}");
        }

        return ParseUploadParams(responseBody);
    }

    public async Task<string> UploadApkAsync(
        TaptapUploadRequest upload,
        string apkPath,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(apkPath))
        {
            throw new FileNotFoundException($"TapTap 上传的 APK 不存在: {apkPath}");
        }

        using var request = new HttpRequestMessage(new HttpMethod(upload.Method), upload.Url);
        using FileStream fileStream = File.OpenRead(apkPath);
        var content = new StreamContent(fileStream);
        request.Content = content;

        foreach (KeyValuePair<string, string> header in upload.Headers)
        {
            if (string.IsNullOrEmpty(header.Value) ||
                header.Key.Equals("content-length", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (header.Key.Equals("host", StringComparison.OrdinalIgnoreCase))
            {
                request.Headers.Host = header.Value;
                continue;
            }

            if (header.Key.Equals("content-type", StringComparison.OrdinalIgnoreCase))
            {
                content.Headers.TryAddWithoutValidation("Content-Type", header.Value);
                continue;
            }

            if (!request.Headers.TryAddWithoutValidation(header.Key, header.Value))
            {
                content.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }

        if (content.Headers.ContentType is null)
        {
            content.Headers.TryAddWithoutValidation("Content-Type", "application/vnd.android.package-archive");
        }

        using HttpResponseMessage response = await _httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        string responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"TapTap APK 上传失败 ({(int)response.StatusCode} {response.StatusCode}): {responseBody}");
        }

        return responseBody;
    }

    internal static string BuildSignParts(string method, string urlPathAndQuery, string headersPart, string body)
    {
        return $"{method}\n{urlPathAndQuery}\n{headersPart}\n{body}\n";
    }

    internal static string ComputeSignature(string serverSecret, string signParts)
    {
        byte[] hash = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(serverSecret),
            Encoding.UTF8.GetBytes(signParts));
        return Convert.ToBase64String(hash);
    }

    internal static string CreateNonce()
    {
        Span<byte> bytes = stackalloc byte[4];
        RandomNumberGenerator.Fill(bytes);
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    private static TaptapUploadRequest ParseUploadParams(string responseBody)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(responseBody);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"TapTap 上传参数响应不是有效 JSON: {responseBody}", ex);
        }

        bool success = TryGetBool(root?["success"]);
        if (!success)
        {
            throw new InvalidOperationException($"TapTap 获取上传参数失败: {responseBody}");
        }

        if (root?["data"] is not JsonObject data)
        {
            throw new InvalidOperationException($"TapTap 上传参数响应缺少 data: {responseBody}");
        }

        string url = ReadString(data["url"]);
        if (string.IsNullOrWhiteSpace(url) ||
            !Uri.TryCreate(url, UriKind.Absolute, out Uri? uploadUri) ||
            (uploadUri.Scheme != Uri.UriSchemeHttps && uploadUri.Scheme != Uri.UriSchemeHttp))
        {
            throw new InvalidOperationException($"TapTap 上传参数响应里的 url 无效: {responseBody}");
        }

        string method = ReadString(data["method"]);
        if (string.IsNullOrWhiteSpace(method))
        {
            method = "PUT";
        }

        Dictionary<string, string> headers = new(StringComparer.OrdinalIgnoreCase);
        if (data["headers"] is JsonObject headersNode)
        {
            foreach (KeyValuePair<string, JsonNode?> pair in headersNode)
            {
                headers[pair.Key] = ReadString(pair.Value);
            }
        }

        return new TaptapUploadRequest(url, method, headers);
    }

    private static bool TryGetBool(JsonNode? node)
    {
        return node is JsonValue value && value.TryGetValue(out bool result) && result;
    }

    private static string ReadString(JsonNode? node)
    {
        if (node is null)
        {
            return "";
        }

        if (node is JsonValue value && value.TryGetValue(out string? text))
        {
            return text ?? "";
        }

        return node.ToJsonString().Trim('"');
    }
}
