using YTNotifier.Models;
using YTNotifier.Services;
using YTNotifier.Tests.Support;

namespace YTNotifier.Tests.Services;

/// <summary>
/// 監視サービスの、ライブ/プレミアの開始予定時刻から行う集中確認のテスト。
/// チャンネル1件の最新情報取得（ManualCheckChannelAsync）を偽の YouTube 応答で動かし、
/// 待機リストの集中確認の状態と次回確認時刻を確かめる。時刻は固定した時計を確認ごとに進めて与える。
/// 監視サービスはテスト用の一時フォルダの設定サービス・通知記録サービス、偽の YouTube 応答、偽の送り口、固定した時計で組み立て、
/// 通知クリックの受け付け（StartToastActivation）と監視の開始（Start）は呼ばない。
/// </summary>
public class MonitorServiceGracePeriodTests : IDisposable
{
    /// <summary>集中確認の長さの仕様値（分）。指示書049で決めた値</summary>
    private const int SpecifiedGracePeriodMinutes = 15;

    /// <summary>テストで設定する全体の監視間隔（分）。既定値・集中確認の間隔と区別できる値にする</summary>
    private const int GlobalIntervalMinutes = 7;

    /// <summary>配信予定の開始予定時刻を、テストの現在時刻からこの分数だけ前にする（予定時刻を過ぎた状態）</summary>
    private const int ScheduledMinutesAgo = 1;

    private const string TestChannelId   = "UC_grace_period_test";
    private const string TestChannelName = "集中確認テストチャンネル";
    private const string TestPlaylistId  = "UU_grace_period_test";

    /// <summary>確認済みのチャンネルの既読位置（取得結果には含めない古い動画）</summary>
    private const string CheckedCursorVideoId = "already_checked_video";

    private const string UpcomingId    = "upcoming_live";
    private const string UpcomingTitle = "配信予定のライブ";

    /// <summary>テストの現在時刻（日本時間 2026-11-25 10:00）</summary>
    private static readonly DateTime TokyoNow = new(2026, 11, 25, 10, 0, 0);

    private readonly TestTempDirectory      _tempDirectory      = new();
    private readonly FixedTimeProvider      _timeProvider       = FixedTimeProvider.FromTokyoLocal(TokyoNow);
    private readonly FakeYouTubeApiClient   _youtubeClient      = new();
    private readonly FakeNotificationSender _notificationSender = new();
    private readonly SettingsService        _settingsService;
    private readonly MonitorService         _monitor;

    public MonitorServiceGracePeriodTests()
    {
        // 設定の読み込みや保存の途中でログが出ても落ちないよう、共有の呼び口を登録しておく
        SharedServiceRegistration.EnsureRegistered();

        // 設定サービス・通知記録サービスにも監視サービスと同じ固定した時計を渡し、テストの「今」をそろえる
        _settingsService = new SettingsService(_tempDirectory.Path, _timeProvider);
        _settingsService.Load();
        _settingsService.Settings.CheckIntervalMinutes = GlobalIntervalMinutes;
        var notifiedRecordService = new NotifiedRecordService(_settingsService, _timeProvider);
        _monitor = new MonitorService(_youtubeClient, _settingsService, notifiedRecordService, _notificationSender, _timeProvider);

        // アップロード一覧のIDは未取得のチャンネルで1回だけ問い合わせられる
        _youtubeClient.GetUploadsPlaylistIdHandler = _ => TestPlaylistId;
    }

    public void Dispose() => _tempDirectory.Dispose();

    [Fact]
    public async Task 開始予定時刻を過ぎた配信予定があると集中確認が始まり次の確認は集中確認の間隔だけ先になる()
    {
        var channel = CreateChannelWithOverduePending();
        SetEmptyScanResult();

        Assert.True(await _monitor.ManualCheckChannelAsync(channel));

        var pendingEntry = Assert.Single(channel.State.PendingLives);
        // 1回目の確認で集中確認が始まり、その回の分だけ残り回数が減っている
        Assert.Equal(MonitorService.GracePeriodAttempts - 1, pendingEntry.GraceRemaining);
        Assert.Equal(channel.State.LastCheckedAt.AddSeconds(MonitorService.GracePeriodIntervalSeconds), channel.State.NextCheckAt);
    }

    [Fact]
    public async Task 配信が始まらないまま集中確認の回数分確認すると集中確認が終わり通常の監視間隔に戻る()
    {
        var channel = CreateChannelWithOverduePending();
        SetEmptyScanResult();

        // 集中確認の回数分は、毎回集中確認の間隔だけ先が次の確認になる（最後の回も含む）
        for (var attemptIndex = 0; attemptIndex < MonitorService.GracePeriodAttempts; attemptIndex++)
        {
            Assert.True(await _monitor.ManualCheckChannelAsync(channel));
            Assert.Equal(channel.State.LastCheckedAt.AddSeconds(MonitorService.GracePeriodIntervalSeconds), channel.State.NextCheckAt);
            AdvanceToNextCheck(channel);
        }

        // 回数分の確認を終えると集中確認は終了済みになり、予定は待機リストに残る
        var pendingEntry = Assert.Single(channel.State.PendingLives);
        Assert.Equal(UpcomingId, pendingEntry.VideoId);
        Assert.Equal(MonitorService.GraceStateExpired, pendingEntry.GraceRemaining);

        // その後の確認は通常の監視間隔に戻り、集中確認は始め直さない
        Assert.True(await _monitor.ManualCheckChannelAsync(channel));
        Assert.Equal(channel.State.LastCheckedAt.AddMinutes(GlobalIntervalMinutes), channel.State.NextCheckAt);
        Assert.Equal(MonitorService.GraceStateExpired, Assert.Single(channel.State.PendingLives).GraceRemaining);
    }

    [Fact]
    public void 集中確認の長さは回数と間隔から15分になる()
    {
        var gracePeriodLength = TimeSpan.FromSeconds(MonitorService.GracePeriodAttempts * MonitorService.GracePeriodIntervalSeconds);

        Assert.Equal(SpecifiedGracePeriodMinutes, MonitorService.GracePeriodMinutes);
        Assert.Equal(TimeSpan.FromMinutes(MonitorService.GracePeriodMinutes), gracePeriodLength);
    }

    [Fact]
    public async Task 集中確認中に配信が始まると予定が待機リストから外れ以降は集中確認の間隔にならない()
    {
        var channel = CreateChannelWithOverduePending();
        SetEmptyScanResult();

        // 1回目：集中確認が始まる
        Assert.True(await _monitor.ManualCheckChannelAsync(channel));
        Assert.Equal(channel.State.LastCheckedAt.AddSeconds(MonitorService.GracePeriodIntervalSeconds), channel.State.NextCheckAt);
        AdvanceToNextCheck(channel);

        // 2回目：配信が始まっている
        var startedAt = UtcNow;
        var live = new VideoInfo
        {
            VideoId         = UpcomingId,
            Title           = UpcomingTitle,
            Kind            = VideoKind.Live,
            IsCurrentlyLive = true,
            PublishedAt     = startedAt,
            ActualStartTime = startedAt,
        };
        SetScanResult(live);

        Assert.True(await _monitor.ManualCheckChannelAsync(channel));

        Assert.Empty(channel.State.PendingLives);
        Assert.NotEqual(channel.State.LastCheckedAt.AddSeconds(MonitorService.GracePeriodIntervalSeconds), channel.State.NextCheckAt);
        Assert.Equal(_monitor.CalcNextCheckAt(channel, channel.State.LastCheckedAt), channel.State.NextCheckAt);
        AdvanceToNextCheck(channel);

        // 3回目：新着なし。集中確認の間隔には戻らない
        SetEmptyScanResult();

        Assert.True(await _monitor.ManualCheckChannelAsync(channel));

        Assert.NotEqual(channel.State.LastCheckedAt.AddSeconds(MonitorService.GracePeriodIntervalSeconds), channel.State.NextCheckAt);
        Assert.Equal(_monitor.CalcNextCheckAt(channel, channel.State.LastCheckedAt), channel.State.NextCheckAt);
    }

    // ===== 補助 =====

    /// <summary>固定した時計の現在の UTC 時刻</summary>
    private DateTime UtcNow => _timeProvider.GetUtcNow().UtcDateTime;

    /// <summary>固定した時計の現在の日本時間（監視サービスの現在時刻と同じ取り方）</summary>
    private DateTime LocalNow => DateTime.SpecifyKind(_timeProvider.GetLocalNow().DateTime, DateTimeKind.Local);

    /// <summary>
    /// 既読位置が設定済み（確認済み）で、開始予定時刻を過ぎた配信予定が待機リストにある（集中確認は未開始の）テスト用チャンネルを作る
    /// </summary>
    private ChannelInfo CreateChannelWithOverduePending()
    {
        var channel = new ChannelInfo
        {
            ChannelId    = TestChannelId,
            ChannelName  = TestChannelName,
            IsEnabled    = true,
            // 開発者ツールの読み込みに入らないよう、テストデータの指定は空にする
            TestDataPath = string.Empty,
        };
        channel.State.LastCheckedVideoId = CheckedCursorVideoId;
        channel.State.PendingLives.Add(new PendingVideoEntry
        {
            VideoId        = UpcomingId,
            Title          = UpcomingTitle,
            ScheduledAt    = LocalNow.AddMinutes(-ScheduledMinutesAgo),
            GraceRemaining = MonitorService.GraceStateNotStarted,
        });
        return channel;
    }

    /// <summary>固定した時計を、チャンネルの次回確認時刻まで進める</summary>
    private void AdvanceToNextCheck(ChannelInfo channel)
    {
        _timeProvider.Advance(channel.State.NextCheckAt - channel.State.LastCheckedAt);
    }

    /// <summary>最新動画の確認で、新着も待機中の動画の変化もない結果を返すように偽の YouTube 応答を設定する</summary>
    private void SetEmptyScanResult()
    {
        SetScanResult();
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
