using System.Net.Http;
using System.Net.Http.Headers;
using Newtonsoft.Json.Linq;
using YTNotifier.Constants;
using YTNotifier.Models;

namespace YTNotifier.Services;

internal static class UpdateCheckService
{
    private const string GitHubReleasesApiBaseUrl = "https://api.github.com/repos/whois-coco/YTNotifier/releases";

    /// <summary>自己更新のダウンロードを許可する公開元のダウンロード用の場所（この場所から始まる https のURLだけを許可する）</summary>
    private const string GitHubReleasesDownloadBaseUrl = "https://github.com/whois-coco/YTNotifier/releases/download/";

    // ===== GitHub Releases の応答の項目名 =====
    /// <summary>リリースのタグ名</summary>
    private const string ReleaseTagNameField = "tag_name";

    /// <summary>リリースの本文（Markdown形式のリリースノート）</summary>
    private const string ReleaseBodyField = "body";

    /// <summary>リリースに添付されたファイルの一覧</summary>
    private const string ReleaseAssetsField = "assets";

    /// <summary>添付ファイルの名前</summary>
    private const string AssetNameField = "name";

    /// <summary>添付ファイルのダウンロードURL</summary>
    private const string AssetDownloadUrlField = "browser_download_url";

    /// <summary>添付ファイルのハッシュ値（"sha256:xxxx" 形式）</summary>
    private const string AssetDigestField = "digest";

    /// <summary>自己更新に使う添付ファイルの拡張子</summary>
    private const string UpdateAssetExtension = ".exe";

    /// <summary>リリースのタグの先頭に付くバージョンの印（"v0.9.4" の "v"）</summary>
    private const char ReleaseTagVersionPrefix = 'v';

    /// <summary>リリース確認のタイムアウト（秒）</summary>
    private const int ReleaseCheckTimeoutSeconds = 10;

    private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(ReleaseCheckTimeoutSeconds) };

    static UpdateCheckService()
    {
        _http.DefaultRequestHeaders.UserAgent.Add(
            new ProductInfoHeaderValue(AppConstants.AppName, AppConstants.AppVersion));
    }

    /// <summary>
    /// GitHub Releases の最新タグを取得し、現在バージョンより新しければそのタグ文字列を返す。
    /// 最新版であるか取得失敗の場合は null を返す。
    /// </summary>
    public static async Task<string?> CheckAsync()
    {
        var result = await CheckWithStatusAsync();
        return result.Status == UpdateCheckStatus.UpdateFound ? result.LatestTag : null;
    }

    /// <summary>
    /// GitHub Releases の最新タグを取得し、新バージョンあり／最新版／通信失敗の3状態を区別して返す。
    /// </summary>
    public static async Task<UpdateCheckResult> CheckWithStatusAsync()
    {
        try
        {
            var json = await _http.GetStringAsync($"{GitHubReleasesApiBaseUrl}/latest");
            var tag = JObject.Parse(json)[ReleaseTagNameField]?.ToString();
            if (string.IsNullOrEmpty(tag)) return new UpdateCheckResult(UpdateCheckStatus.Failed, null);

            var latest  = ParseVersion(tag.TrimStart(ReleaseTagVersionPrefix));
            var current = ParseVersion(AppConstants.AppVersion);
            return latest > current
                ? new UpdateCheckResult(UpdateCheckStatus.UpdateFound, tag)
                : new UpdateCheckResult(UpdateCheckStatus.UpToDate, null);
        }
        catch
        {
            return new UpdateCheckResult(UpdateCheckStatus.Failed, null);
        }
    }

    private static Version ParseVersion(string versionText)
    {
        return Version.TryParse(versionText, out var parsedVersion) ? parsedVersion : new Version(0, 0);
    }

    /// <summary>candidate が baseline より新しいバージョンかどうかを判定する（"1.2.3" 形式の文字列を比較）。</summary>
    public static bool IsNewerVersion(string candidate, string baseline) =>
        ParseVersion(candidate) > ParseVersion(baseline);

    /// <summary>
    /// 最新リリースのタグと本文（Markdown形式のリリースノート）を取得する。取得失敗時は null。
    /// </summary>
    public static async Task<ReleaseNotes?> GetLatestReleaseNotesAsync()
    {
        try
        {
            var json = await _http.GetStringAsync($"{GitHubReleasesApiBaseUrl}/latest");
            var release = JObject.Parse(json);
            var tag = release[ReleaseTagNameField]?.ToString();
            if (string.IsNullOrEmpty(tag)) return null;

            var body = release[ReleaseBodyField]?.ToString();
            return new ReleaseNotes(tag, body);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 指定タグ（例: "v0.9.4"）のリリースのタグと本文（Markdown形式のリリースノート）を取得する。取得失敗時は null。
    /// </summary>
    public static async Task<ReleaseNotes?> GetReleaseNotesByTagAsync(string tag)
    {
        try
        {
            var json = await _http.GetStringAsync($"{GitHubReleasesApiBaseUrl}/tags/{tag}");
            var release = JObject.Parse(json);
            var tagName = release[ReleaseTagNameField]?.ToString();
            if (string.IsNullOrEmpty(tagName)) return null;

            var body = release[ReleaseBodyField]?.ToString();
            return new ReleaseNotes(tagName, body);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 最新リリースの情報を取得し、拡張子が .exe の最初のアセットのダウンロードURLと
    /// ハッシュ値（digest フィールド、"sha256:xxxx" 形式）を返す。
    /// 取得失敗時、またはダウンロードURLが公開元のダウンロード用の場所でない場合は null。
    /// </summary>
    public static async Task<UpdateAssetInfo?> GetLatestAssetAsync()
    {
        try
        {
            var json = await _http.GetStringAsync($"{GitHubReleasesApiBaseUrl}/latest");
            var release = JObject.Parse(json);
            var tag = release[ReleaseTagNameField]?.ToString();
            if (string.IsNullOrEmpty(tag)) return null;

            var asset = release[ReleaseAssetsField]?
                .FirstOrDefault(a => (a[AssetNameField]?.ToString() ?? "").EndsWith(UpdateAssetExtension, StringComparison.OrdinalIgnoreCase));
            var downloadUrl = asset?[AssetDownloadUrlField]?.ToString();
            if (string.IsNullOrEmpty(downloadUrl)) return null;
            if (!IsAllowedDownloadUrl(downloadUrl)) return null;

            var digest = asset?[AssetDigestField]?.ToString();
            return new UpdateAssetInfo(tag, downloadUrl, digest);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// ダウンロードURLが、https で公開元のダウンロード用の場所から始まる絶対URLかどうかを判定する。
    /// 比較は大文字小文字を区別しない。
    /// </summary>
    internal static bool IsAllowedDownloadUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var parsedUri)) return false;
        if (!string.Equals(parsedUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;

        // 「../」などを整理した後の実際の行き先で比べる（元の文字列で比べると、整理後に別の場所へ抜けるURLを通してしまう）
        return parsedUri.AbsoluteUri.StartsWith(GitHubReleasesDownloadBaseUrl, StringComparison.OrdinalIgnoreCase);
    }
}
