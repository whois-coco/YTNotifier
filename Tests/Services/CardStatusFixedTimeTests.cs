using YTNotifier.Models;
using YTNotifier.Services;

namespace YTNotifier.Tests.Services;

/// <summary>
/// チャンネルカードの状態判定（MonitorService.ResolveCardStatus）の、現在時刻を指定する版のテスト。
/// 予定の表示範囲（開始予定の30分前から）の境界を確かめる。
/// </summary>
public class CardStatusFixedTimeTests
{
    /// <summary>境界の直前を作るときにずらす秒数</summary>
    private const int BoundaryStepSeconds = 1;

    private const string TestChannelId          = "UC_card_status_fixed_time_test";
    private const string PendingLiveVideoId     = "pending_live_video";
    private const string PendingPremiereVideoId = "pending_premiere_video";

    /// <summary>開始予定時刻（2026-11-25 20:00）</summary>
    private static readonly DateTime ScheduledAt = new(2026, 11, 25, 20, 0, 0);

    [Fact]
    public void 予定時刻のちょうど表示範囲前は表示される()
    {
        var channel = CreateChannelWithPendingEntries();
        var now     = ScheduledAt.AddMinutes(-MonitorService.UpcomingDisplayWindowMinutes);

        var status = MonitorService.ResolveCardStatus(channel, now);

        Assert.NotNull(status.PendingLiveDisplay);
        Assert.Equal(PendingLiveVideoId, status.PendingLiveDisplay!.VideoId);
        Assert.NotNull(status.PendingPremiereDisplay);
        Assert.Equal(PendingPremiereVideoId, status.PendingPremiereDisplay!.VideoId);
    }

    [Fact]
    public void 予定時刻の表示範囲前のさらに1秒前は表示されない()
    {
        var channel = CreateChannelWithPendingEntries();
        var now     = ScheduledAt.AddMinutes(-MonitorService.UpcomingDisplayWindowMinutes).AddSeconds(-BoundaryStepSeconds);

        var status = MonitorService.ResolveCardStatus(channel, now);

        Assert.Null(status.PendingLiveDisplay);
        Assert.Null(status.PendingPremiereDisplay);
        Assert.Null(status.ClickTargetVideoId);
    }

    /// <summary>全種別の通知がオンで、同じ開始予定時刻のライブとプレミアの予定を持つチャンネルを作る</summary>
    private static ChannelInfo CreateChannelWithPendingEntries()
    {
        var channel = new ChannelInfo
        {
            ChannelId   = TestChannelId,
            NotifyVideo = true,
            NotifyShort = true,
            NotifyLive  = true,
        };
        channel.State.PendingLives.Add(CreatePendingEntry(PendingLiveVideoId));
        channel.State.PendingPremieres.Add(CreatePendingEntry(PendingPremiereVideoId));
        return channel;
    }

    /// <summary>集中確認が未開始の予定（待機所）のエントリを作る</summary>
    private static PendingVideoEntry CreatePendingEntry(string videoId)
    {
        return new PendingVideoEntry
        {
            VideoId        = videoId,
            ScheduledAt    = ScheduledAt,
            GraceRemaining = MonitorService.GraceStateNotStarted,
        };
    }
}
