using YTNotifier.Models;
using YTNotifier.Services;

namespace YTNotifier.Tests.Support;

/// <summary>
/// ネットワークに出ない偽の YouTube 応答。
/// 最新動画の確認（CheckLatestVideosAsync）とアップロード一覧の取得（GetUploadsPlaylistIdAsync）は、
/// テストごとに返す内容を設定できる。設定していない処理が呼ばれた場合は例外にしてテストの想定外を知らせる。
/// </summary>
internal sealed class FakeYouTubeApiClient : IYouTubeApiClient
{
    /// <summary>呼ばれることを想定していない処理が呼ばれたときの例外の文言</summary>
    private const string NotExpectedMessage = "テストでは YouTube への問い合わせを想定していません";

    /// <summary>取得件数の既定値（IYouTubeApiClient の宣言と同じ値）</summary>
    private const int DefaultMaxResults = 50;

    /// <summary>最新動画の確認で返す内容（チャンネルIDを受け取る）。未設定なら呼ばれたときに例外にする</summary>
    public Func<string, ChannelScanResult>? CheckLatestVideosHandler { get; set; }

    /// <summary>アップロード一覧のIDの取得で返す内容（チャンネルIDを受け取る）。未設定なら呼ばれたときに例外にする</summary>
    public Func<string, string?>? GetUploadsPlaylistIdHandler { get; set; }

    public Task<string?> GetUploadsPlaylistIdAsync(string channelId)
    {
        if (GetUploadsPlaylistIdHandler is null) throw new NotSupportedException(NotExpectedMessage);
        return Task.FromResult(GetUploadsPlaylistIdHandler(channelId));
    }

    public Task<ApiKeyTestResult> TestApiKeyAsync(string apiKey, string channelId)
        => throw new NotSupportedException(NotExpectedMessage);

    public Task<ChannelInfo?> FetchChannelInfoAsync(string input)
        => throw new NotSupportedException(NotExpectedMessage);

    public Task<ChannelScanResult> CheckLatestVideosAsync(
        string channelId, string lastVideoId,
        string uploadsPlaylistId = "", IReadOnlyList<string>? pendingUpcomingVideoIds = null,
        int maxResults = DefaultMaxResults, DateTime? lastVideoPublishedAt = null,
        System.Collections.Concurrent.ConcurrentDictionary<string, VideoKind>? videoKindCache = null)
    {
        if (CheckLatestVideosHandler is null) throw new NotSupportedException(NotExpectedMessage);
        return Task.FromResult(CheckLatestVideosHandler(channelId));
    }

    public Task<Dictionary<string, bool>> CheckChannelsBannedAsync(IReadOnlyList<string> channelIds)
        => throw new NotSupportedException(NotExpectedMessage);
}
