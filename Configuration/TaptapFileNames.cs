namespace AutomationUnityBuildIOS;

internal static class TaptapFileNames
{
    /// <summary>
    /// TapTap 上传接口要求 file_name 必须带 .apk 后缀，且只能包含字母、数字、下划线和中横线。
    /// </summary>
    public static string ToUploadFileName(string pathOrName)
    {
        string fileName = Path.GetFileName(pathOrName ?? "");
        if (fileName.EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
        {
            fileName = fileName[..^4];
        }

        char[] sanitized = fileName
            .Select(ch => char.IsAsciiLetterOrDigit(ch) || ch is '_' or '-' ? ch : '_')
            .ToArray();
        string stem = new string(sanitized).Trim('_', '-');
        if (string.IsNullOrEmpty(stem))
        {
            stem = "game";
        }

        if (stem.Length > 100)
        {
            stem = stem[..100].TrimEnd('_', '-');
        }

        return $"{stem}.apk";
    }
}
