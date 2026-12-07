using YTNotifier.Services;

namespace YTNotifier.Tests.Services;

/// <summary>自己更新のダウンロード先の判定（UpdateCheckService.IsAllowedDownloadUrl）のテスト</summary>
public class UpdateCheckServiceTests
{
    /// <summary>公開元のホスト部分</summary>
    private const string GitHubHost = "github.com";

    /// <summary>公開元のリポジトリの場所（所有者/リポジトリ名）</summary>
    private const string OfficialRepositoryPath = "whois-coco/YTNotifier";

    /// <summary>別の公開元のリポジトリの場所</summary>
    private const string OtherRepositoryPath = "other/YTNotifier";

    /// <summary>公開元のホストに似せた別ホスト</summary>
    private const string LookalikeHost = "github.com.example.com";

    /// <summary>ダウンロード用の場所を表すリポジトリ以下の部分</summary>
    private const string ReleasesDownloadSegment = "releases/download";

    /// <summary>ダウンロードするファイルのタグとファイル名の部分</summary>
    private const string AssetPath = "v0.9.8/YTNotifier.exe";

    /// <summary>ダウンロード用の場所（所有者/リポジトリ/releases/download）から github.com の直下まで戻る「../」の並び</summary>
    private const string ParentSegmentEscape = "../../../../";

    /// <summary>ParentSegmentEscape の「.」を符号化（%2e）した並び</summary>
    private const string EncodedParentSegmentEscape = "%2e%2e/%2e%2e/%2e%2e/%2e%2e/";

    /// <summary>URLとして解釈できない文字列</summary>
    private const string NotUrlText = "not a url";

    private static string BuildUrl(string scheme, string host, string repositoryPath) =>
        $"{scheme}://{host}/{repositoryPath}/{ReleasesDownloadSegment}/{AssetPath}";

    [Fact]
    public void IsAllowedDownloadUrl_公開元のhttpsのダウンロードURLは許可()
    {
        var url = BuildUrl(Uri.UriSchemeHttps, GitHubHost, OfficialRepositoryPath);

        Assert.True(UpdateCheckService.IsAllowedDownloadUrl(url));
    }

    [Fact]
    public void IsAllowedDownloadUrl_大文字小文字が違うだけなら許可()
    {
        var url = BuildUrl(Uri.UriSchemeHttps, GitHubHost, OfficialRepositoryPath).ToUpperInvariant();

        Assert.True(UpdateCheckService.IsAllowedDownloadUrl(url));
    }

    [Fact]
    public void IsAllowedDownloadUrl_httpは不許可()
    {
        var url = BuildUrl(Uri.UriSchemeHttp, GitHubHost, OfficialRepositoryPath);

        Assert.False(UpdateCheckService.IsAllowedDownloadUrl(url));
    }

    [Fact]
    public void IsAllowedDownloadUrl_別の公開元は不許可()
    {
        var url = BuildUrl(Uri.UriSchemeHttps, GitHubHost, OtherRepositoryPath);

        Assert.False(UpdateCheckService.IsAllowedDownloadUrl(url));
    }

    [Fact]
    public void IsAllowedDownloadUrl_公開元に似せた別ホストは不許可()
    {
        var url = BuildUrl(Uri.UriSchemeHttps, LookalikeHost, OfficialRepositoryPath);

        Assert.False(UpdateCheckService.IsAllowedDownloadUrl(url));
    }

    [Fact]
    public void IsAllowedDownloadUrl_上の階層へ抜けて別の公開元を指すURLは不許可()
    {
        var url = $"{Uri.UriSchemeHttps}://{GitHubHost}/{OfficialRepositoryPath}/{ReleasesDownloadSegment}/{ParentSegmentEscape}{OtherRepositoryPath}/{ReleasesDownloadSegment}/{AssetPath}";

        Assert.False(UpdateCheckService.IsAllowedDownloadUrl(url));
    }

    [Fact]
    public void IsAllowedDownloadUrl_符号化した上の階層へ抜けて別の公開元を指すURLは不許可()
    {
        var url = $"{Uri.UriSchemeHttps}://{GitHubHost}/{OfficialRepositoryPath}/{ReleasesDownloadSegment}/{EncodedParentSegmentEscape}{OtherRepositoryPath}/{ReleasesDownloadSegment}/{AssetPath}";

        Assert.False(UpdateCheckService.IsAllowedDownloadUrl(url));
    }

    [Fact]
    public void IsAllowedDownloadUrl_URLとして解釈できない文字列は不許可()
    {
        Assert.False(UpdateCheckService.IsAllowedDownloadUrl(NotUrlText));
    }

    [Fact]
    public void IsAllowedDownloadUrl_空文字は不許可()
    {
        Assert.False(UpdateCheckService.IsAllowedDownloadUrl(string.Empty));
    }
}
