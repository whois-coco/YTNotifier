using System;
using System.Diagnostics;

namespace YTNotifier.Services;

internal static class BrowserLaunchHelper
{
    private const string HttpsScheme = "https://";
    private const string HttpScheme  = "http://";

    /// <summary>
    /// 既定のブラウザでURLを開く。http/https以外の先頭のURLは無視する。
    /// </summary>
    internal static void OpenUrl(string url)
    {
        if (!IsHttpUrl(url))
        {
            return;
        }

        using var browserProcess = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    /// <summary>http:// または https:// で始まるURLか（大文字小文字は区別しない）</summary>
    internal static bool IsHttpUrl(string url)
    {
        return url.StartsWith(HttpsScheme, StringComparison.OrdinalIgnoreCase)
            || url.StartsWith(HttpScheme,  StringComparison.OrdinalIgnoreCase);
    }
}
