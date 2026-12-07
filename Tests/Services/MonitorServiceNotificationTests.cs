using YTNotifier.Constants;
using YTNotifier.Models;
using YTNotifier.Services;
using YTNotifier.Tests.Support;

namespace YTNotifier.Tests.Services;

/// <summary>
/// 監視サービスの通知の判断（出す・出さない・何を出す）のテスト。
/// チャンネル1件の最新情報取得（ManualCheckChannelAsync）を偽の YouTube 応答で動かし、偽の送り口に記録された内容を確かめる。
/// 監視サービスはテスト用の一時フォルダの設定サービス・通知記録サービス、偽の YouTube 応答、偽の送り口、固定した時計で組み立て、
/// 通知クリックの受け付け（StartToastActivation）と監視の開始（Start）は呼ばない。
/// </summary>
public class MonitorServiceNotificationTests : IDisposable
{
    /// <summary>通常の動画の種別の表示名（VideoInfo.KindLabel の実際の文字列）</summary>
    private const string VideoKindLabel = "動画";

    /// <summary>ショートの種別の表示名（VideoInfo.KindLabel の実際の文字列）</summary>
    private const string ShortKindLabel = "Short";

    /// <summary>配信中・予定のライブの種別の表示名（VideoInfo.KindLabel の実際の文字列）</summary>
    private const string LiveKindLabel = "ライブ";

    /// <summary>配信終了済みのライブの種別の表示名（VideoInfo.KindLabel の実際の文字列）</summary>
    private const string ArchiveKindLabel = "アーカイブ";

    private const string TestChannelId   = "UC_notification_test";
    private const string TestChannelName = "通知テストチャンネル";
    private const string TestPlaylistId  = "UU_notification_test";

    /// <summary>確認済みのチャンネルの既読位置（取得結果には含めない古い動画）</summary>
    private const string CheckedCursorVideoId = "already_checked_video";

    private const string VideoId           = "new_video";
    private const string VideoTitle        = "新着の動画";
    private const string ShortId           = "new_short";
    private const string ShortTitle        = "新着のショート";
    private const string LiveId            = "live_now";
    private const string LiveTitle         = "配信中のライブ";
    private const string NewerArchiveId    = "archive_newer";
    private const string NewerArchiveTitle = "新しいアーカイブ";
    private const string OlderArchiveId    = "archive_older";
    private const string OlderArchiveTitle = "古いアーカイブ";
    private const string UpcomingId        = "upcoming_live";
    private const string UpcomingTitle     = "配信予定のライブ";

    /// <summary>ミュートワード</summary>
    private const string MuteWord = "ネタバレ";

    /// <summary>ミュートワードを含むタイトル</summary>
    private const string MutedTitle = "最終回ネタバレあり";

    /// <summary>配信中のライブの開始日を、現在時刻からこの日数だけ前にする（当日でなくても通知されることを確かめる）</summary>
    private const int OldLiveStartDaysAgo = 30;

    /// <summary>新しい方の動画の投稿日時を、現在時刻から何時間前にするか</summary>
    private const int NewerPublishedHoursAgo = 1;

    /// <summary>古い方の動画の投稿日時を、現在時刻から何時間前にするか（一覧の並び：先頭ほど新しい、とそろえる）</summary>
    private const int OlderPublishedHoursAgo = 2;

    /// <summary>配信予定の時刻を、現在時刻からこの日数だけ先にする</summary>
    private const int UpcomingDaysAhead = 1;

    /// <summary>テストの現在時刻（日本時間 2026-11-25 10:00）</summary>
    private static readonly DateTime TokyoNow = new(2026, 11, 25, 10, 0, 0);

    private readonly TestTempDirectory      _tempDirectory      = new();
    private readonly FixedTimeProvider      _timeProvider       = FixedTimeProvider.FromTokyoLocal(TokyoNow);
    private readonly FakeYouTubeApiClient   _youtubeClient      = new();
    private readonly FakeNotificationSender _notificationSender = new();
    private readonly SettingsService        _settingsService;
    private readonly MonitorService         _monitor;

    public MonitorServiceNotificationTests()
    {
        // 設定の読み込みや保存の途中でログが出ても落ちないよう、共有の呼び口を登録しておく
        SharedServiceRegistration.EnsureRegistered();

        // 設定サービス・通知記録サービスにも監視サービスと同じ固定した時計を渡し、テストの「今」をそろえる
        _settingsService = new SettingsService(_tempDirectory.Path, _timeProvider);
        _settingsService.Load();
        var notifiedRecordService = new NotifiedRecordService(_settingsService, _timeProvider);
        _monitor = new MonitorService(_youtubeClient, _settingsService, notifiedRecordService, _notificationSender, _timeProvider);

        // アップロード一覧のIDは未取得のチャンネルで1回だけ問い合わせられる
        _youtubeClient.GetUploadsPlaylistIdHandler = _ => TestPlaylistId;
    }

    public void Dispose() => _tempDirectory.Dispose();

    // ===== 新着の動画・ショート =====

    [Fact]
    public async Task 新着の動画は通知される()
    {
        var channel = CreateCheckedChannel();
        SetScanResult(CreateVideo(VideoId, VideoTitle, VideoKind.Video, NewerPublishedHoursAgo));

        Assert.True(await _monitor.ManualCheckChannelAsync(channel));

        var sent = Assert.Single(_notificationSender.SentNotifications);
        Assert.Equal(SentNotificationType.Video, sent.Type);
        Assert.Equal(TestChannelName, sent.ChannelName);
        Assert.Equal(VideoTitle, sent.VideoTitle);
        Assert.Equal(VideoKindLabel, sent.KindLabel);
        Assert.Equal(VideoKind.Video, sent.Kind);
        Assert.Equal(YouTubeConstants.WatchUrlBase + VideoId, sent.VideoUrl);
        Assert.Equal(TestChannelId, sent.ChannelId);
    }

    [Fact]
    public async Task 新着のショートは通知される()
    {
        var channel = CreateCheckedChannel();
        SetScanResult(CreateVideo(ShortId, ShortTitle, VideoKind.Short, NewerPublishedHoursAgo));

        Assert.True(await _monitor.ManualCheckChannelAsync(channel));

        var sent = Assert.Single(_notificationSender.SentNotifications);
        Assert.Equal(SentNotificationType.Video, sent.Type);
        Assert.Equal(ShortTitle, sent.VideoTitle);
        Assert.Equal(ShortKindLabel, sent.KindLabel);
        Assert.Equal(VideoKind.Short, sent.Kind);
    }

    [Theory]
    [InlineData(VideoKind.Video)]
    [InlineData(VideoKind.Short)]
    public async Task 種別の通知がオフならその種別は通知されない(VideoKind kind)
    {
        var channel = CreateCheckedChannel();
        if (kind == VideoKind.Short)
        {
            channel.NotifyShort = false;
        }
        else
        {
            channel.NotifyVideo = false;
        }
        SetScanResult(CreateVideo(VideoId, VideoTitle, kind, NewerPublishedHoursAgo));

        Assert.True(await _monitor.ManualCheckChannelAsync(channel));

        Assert.Empty(_notificationSender.SentNotifications);
    }

    [Fact]
    public async Task 共通のミュートワードを含むタイトルは通知されない()
    {
        _settingsService.Settings.MuteWords = new List<string> { MuteWord };
        var channel = CreateCheckedChannel();
        SetScanResult(CreateVideo(VideoId, MutedTitle, VideoKind.Video, NewerPublishedHoursAgo));

        Assert.True(await _monitor.ManualCheckChannelAsync(channel));

        Assert.Empty(_notificationSender.SentNotifications);
    }

    [Fact]
    public async Task チャンネル個別のミュートワードを含むタイトルは通知されない()
    {
        var channel = CreateCheckedChannel();
        channel.MuteWords = new List<string> { MuteWord };
        SetScanResult(CreateVideo(VideoId, MutedTitle, VideoKind.Video, NewerPublishedHoursAgo));

        Assert.True(await _monitor.ManualCheckChannelAsync(channel));

        Assert.Empty(_notificationSender.SentNotifications);
    }

    // ===== ライブ・アーカイブ・配信予定 =====

    [Fact]
    public async Task 配信中のライブは開始日が古くても通知される()
    {
        var channel   = CreateCheckedChannel();
        var startedAt = UtcNow.AddDays(-OldLiveStartDaysAgo);
        var live = new VideoInfo
        {
            VideoId         = LiveId,
            Title           = LiveTitle,
            Kind            = VideoKind.Live,
            IsCurrentlyLive = true,
            PublishedAt     = startedAt,
            ActualStartTime = startedAt,
        };
        SetScanResult(live);

        Assert.True(await _monitor.ManualCheckChannelAsync(channel));

        var sent = Assert.Single(_notificationSender.SentNotifications);
        Assert.Equal(SentNotificationType.Video, sent.Type);
        Assert.Equal(LiveTitle, sent.VideoTitle);
        Assert.Equal(LiveKindLabel, sent.KindLabel);
        Assert.Equal(VideoKind.Live, sent.Kind);
    }

    [Fact]
    public async Task 初めて確認するチャンネルではアーカイブの最新1件だけがアーカイブとして通知される()
    {
        var channel = CreateFirstCheckChannel();
        SetScanResult(
            CreateVideo(NewerArchiveId, NewerArchiveTitle, VideoKind.Live, NewerPublishedHoursAgo),
            CreateVideo(OlderArchiveId, OlderArchiveTitle, VideoKind.Live, OlderPublishedHoursAgo));

        Assert.True(await _monitor.ManualCheckChannelAsync(channel));

        var sent = Assert.Single(_notificationSender.SentNotifications);
        Assert.Equal(NewerArchiveTitle, sent.VideoTitle);
        Assert.Equal(ArchiveKindLabel, sent.KindLabel);
        Assert.Equal(VideoKind.Live, sent.Kind);
    }

    [Fact]
    public async Task 確認済みのチャンネルではアーカイブは通知されない()
    {
        var channel = CreateCheckedChannel();
        SetScanResult(
            CreateVideo(NewerArchiveId, NewerArchiveTitle, VideoKind.Live, NewerPublishedHoursAgo),
            CreateVideo(OlderArchiveId, OlderArchiveTitle, VideoKind.Live, OlderPublishedHoursAgo));

        Assert.True(await _monitor.ManualCheckChannelAsync(channel));

        Assert.Empty(_notificationSender.SentNotifications);
    }

    [Fact]
    public async Task 配信予定は通知されず待機リストに入る()
    {
        var channel  = CreateCheckedChannel();
        var upcoming = new VideoInfo
        {
            VideoId            = UpcomingId,
            Title              = UpcomingTitle,
            Kind               = VideoKind.Live,
            IsUpcoming         = true,
            ScheduledStartTime = UtcNow.AddDays(UpcomingDaysAhead),
            PublishedAt        = UtcNow,
        };
        // 配信予定の後ろに通常の動画を置き、配信予定の処理の後も巡回が最後まで進んだ（通知まで届いた）ことを確かめる
        SetScanResult(upcoming, CreateVideo(VideoId, VideoTitle, VideoKind.Video, NewerPublishedHoursAgo));

        Assert.True(await _monitor.ManualCheckChannelAsync(channel));

        var sent = Assert.Single(_notificationSender.SentNotifications);
        Assert.Equal(VideoTitle, sent.VideoTitle);
        var pendingEntry = Assert.Single(channel.State.PendingLives);
        Assert.Equal(UpcomingId, pendingEntry.VideoId);
        Assert.Equal(UpcomingTitle, pendingEntry.Title);
    }

    // ===== 通知済みの記録 =====

    [Fact]
    public async Task 通知済みとして記録された動画は再度取得しても通知されない()
    {
        var channel = CreateCheckedChannel();
        SetScanResult(CreateVideo(VideoId, VideoTitle, VideoKind.Video, NewerPublishedHoursAgo));

        Assert.True(await _monitor.ManualCheckChannelAsync(channel));
        // 既読位置が巻き戻った場合と同じく、同じ動画がもう一度新着として取得される
        channel.State.LastCheckedVideoId = CheckedCursorVideoId;
        Assert.True(await _monitor.ManualCheckChannelAsync(channel));

        var sent = Assert.Single(_notificationSender.SentNotifications);
        Assert.Equal(VideoTitle, sent.VideoTitle);
    }

    // ===== デスクトップ通知・音の設定 =====

    [Fact]
    public async Task デスクトップ通知がオフで音がオンなら音だけ鳴る()
    {
        _settingsService.Settings.ShowDesktopNotification = false;
        _settingsService.Settings.NotificationSound       = true;
        var channel = CreateCheckedChannel();
        SetScanResult(CreateVideo(ShortId, ShortTitle, VideoKind.Short, NewerPublishedHoursAgo));

        Assert.True(await _monitor.ManualCheckChannelAsync(channel));

        var sent = Assert.Single(_notificationSender.SentNotifications);
        Assert.Equal(SentNotificationType.Sound, sent.Type);
        Assert.Equal(VideoKind.Short, sent.Kind);
    }

    [Fact]
    public async Task デスクトップ通知も音もオフなら何も出ない()
    {
        _settingsService.Settings.ShowDesktopNotification = false;
        _settingsService.Settings.NotificationSound       = false;
        var channel = CreateCheckedChannel();
        SetScanResult(CreateVideo(VideoId, VideoTitle, VideoKind.Video, NewerPublishedHoursAgo));

        Assert.True(await _monitor.ManualCheckChannelAsync(channel));

        Assert.Empty(_notificationSender.SentNotifications);
    }

    // ===== 「動画を通知した」イベント（新着履歴への受け渡し） =====

    [Fact]
    public async Task 新着を通知すると動画を通知したイベントが1回発火する()
    {
        var notifiedVideos = SubscribeVideoNotified();
        var channel = CreateCheckedChannel();
        SetScanResult(CreateVideo(VideoId, VideoTitle, VideoKind.Video, NewerPublishedHoursAgo));

        Assert.True(await _monitor.ManualCheckChannelAsync(channel));

        var (notifiedChannel, notifiedVideo) = Assert.Single(notifiedVideos);
        Assert.Same(channel, notifiedChannel);
        Assert.Equal(VideoId, notifiedVideo.VideoId);
        Assert.Equal(VideoTitle, notifiedVideo.Title);
    }

    [Fact]
    public async Task デスクトップ通知がオフでも動画を通知したイベントは発火する()
    {
        _settingsService.Settings.ShowDesktopNotification = false;
        _settingsService.Settings.NotificationSound       = false;
        var notifiedVideos = SubscribeVideoNotified();
        var channel = CreateCheckedChannel();
        SetScanResult(CreateVideo(VideoId, VideoTitle, VideoKind.Video, NewerPublishedHoursAgo));

        Assert.True(await _monitor.ManualCheckChannelAsync(channel));

        Assert.Empty(_notificationSender.SentNotifications);
        var (_, notifiedVideo) = Assert.Single(notifiedVideos);
        Assert.Equal(VideoId, notifiedVideo.VideoId);
    }

    [Fact]
    public async Task 通知済みの動画では動画を通知したイベントは発火しない()
    {
        var notifiedVideos = SubscribeVideoNotified();
        var channel = CreateCheckedChannel();
        SetScanResult(CreateVideo(VideoId, VideoTitle, VideoKind.Video, NewerPublishedHoursAgo));

        Assert.True(await _monitor.ManualCheckChannelAsync(channel));
        // 既読位置が巻き戻った場合と同じく、同じ動画がもう一度新着として取得される（2回目は重複として弾かれる）
        channel.State.LastCheckedVideoId = CheckedCursorVideoId;
        Assert.True(await _monitor.ManualCheckChannelAsync(channel));

        var (_, notifiedVideo) = Assert.Single(notifiedVideos);
        Assert.Equal(VideoId, notifiedVideo.VideoId);
    }

    // ===== クォータ超過 =====

    [Fact]
    public async Task 問い合わせでクォータ超過になるとクォータ超過の通知が1回出る()
    {
        var channel = CreateCheckedChannel();
        _youtubeClient.CheckLatestVideosHandler = _ => throw new QuotaExceededException();

        Assert.True(await _monitor.ManualCheckChannelAsync(channel));

        var sent = Assert.Single(_notificationSender.SentNotifications);
        Assert.Equal(SentNotificationType.QuotaExceeded, sent.Type);
        Assert.Equal(QuotaResetTimeHelper.GetNextQuotaResetTime(UtcNow), sent.ResumeAt);
    }

    // ===== 補助 =====

    /// <summary>固定した時計の現在の UTC 時刻</summary>
    private DateTime UtcNow => _timeProvider.GetUtcNow().UtcDateTime;

    /// <summary>「動画を通知した」イベントを購読し、発火のたびにチャンネルと動画を記録するリストを返す</summary>
    private List<(ChannelInfo Channel, VideoInfo Video)> SubscribeVideoNotified()
    {
        var notifiedVideos = new List<(ChannelInfo Channel, VideoInfo Video)>();
        var notifiedVideosLock = new object();
        _monitor.VideoNotified += (channel, video) =>
        {
            lock (notifiedVideosLock)
            {
                notifiedVideos.Add((channel, video));
            }
        };
        return notifiedVideos;
    }

    /// <summary>まだ一度も中身を見ていない（既読位置が空の）テスト用チャンネルを作る</summary>
    private static ChannelInfo CreateFirstCheckChannel()
    {
        return new ChannelInfo
        {
            ChannelId    = TestChannelId,
            ChannelName  = TestChannelName,
            IsEnabled    = true,
            // 開発者ツールの読み込みに入らないよう、テストデータの指定は空にする
            TestDataPath = string.Empty,
        };
    }

    /// <summary>既読位置が設定済み（確認済み）のテスト用チャンネルを作る</summary>
    private static ChannelInfo CreateCheckedChannel()
    {
        var channel = CreateFirstCheckChannel();
        channel.State.LastCheckedVideoId = CheckedCursorVideoId;
        return channel;
    }

    /// <summary>公開済みの動画を作る。ライブ種別の場合は配信終了済み（アーカイブ）になる</summary>
    private VideoInfo CreateVideo(string videoId, string title, VideoKind kind, int publishedHoursAgo)
    {
        return new VideoInfo
        {
            VideoId     = videoId,
            Title       = title,
            Kind        = kind,
            PublishedAt = UtcNow.AddHours(-publishedHoursAgo),
        };
    }

    /// <summary>最新動画の確認で、指定した動画（先頭ほど新しい）を新着として返すように偽の YouTube 応答を設定する</summary>
    private void SetScanResult(params VideoInfo[] newVideos)
    {
        _youtubeClient.CheckLatestVideosHandler = _ => new ChannelScanResult(
            newVideos.ToList(),
            new List<VideoInfo>(),
            newVideos.ToList(),
            newVideos.ToList(),
            PlaylistEmpty: false);
    }
}
