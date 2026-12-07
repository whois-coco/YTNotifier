using YTNotifier.Models;
using YTNotifier.Services;

namespace YTNotifier.Tests.Services;

/// <summary>
/// チャンネルカードの状態判定（MonitorService.ResolveCardStatus）のテスト。
/// 監視サービスは作らず、静的メソッドだけを使う。
/// 判定は現在時刻を直接読むため、時刻は表示範囲（開始予定の30分前から）の境界から十分離した値で作る。
/// </summary>
public class CardStatusTests
{
    /// <summary>表示範囲より十分先の予定にするための日数</summary>
    private const int FarFutureScheduleDays = 1;

    /// <summary>表示範囲内（すでに予定時刻を過ぎた）予定にするための時間数</summary>
    private const int PastScheduleHours = 1;

    private const string TestChannelId       = "UC_card_status_test";
    private const string ActiveLiveVideoId   = "active_live_video";
    private const string PendingLiveVideoId  = "pending_live_video";
    private const string ActivePremiereVideoId  = "active_premiere_video";
    private const string PendingPremiereVideoId = "pending_premiere_video";

    [Fact]
    public void 配信中のライブがあればそれがクリック先になる()
    {
        var channel = CreateChannel();
        channel.State.ActiveLives.Add(new PendingVideoEntry { VideoId = ActiveLiveVideoId, ActualStartTime = DateTime.Now });
        channel.State.PendingLives.Add(CreatePendingEntry(PendingLiveVideoId, DateTime.Now.AddHours(-PastScheduleHours), MonitorService.GraceStateNotStarted));

        var status = MonitorService.ResolveCardStatus(channel);

        Assert.Equal(ActiveLiveVideoId, status.ClickTargetVideoId);
        Assert.Equal(VideoKind.Live, status.ClickTargetKind);
        Assert.Single(status.ActiveLiveEntries);
    }

    [Fact]
    public void 表示範囲内の予定は表示されクリック先になる()
    {
        var channel = CreateChannel();
        channel.State.PendingLives.Add(CreatePendingEntry(PendingLiveVideoId, DateTime.Now.AddHours(-PastScheduleHours), MonitorService.GraceStateNotStarted));

        var status = MonitorService.ResolveCardStatus(channel);

        Assert.NotNull(status.PendingLiveDisplay);
        Assert.Equal(PendingLiveVideoId, status.PendingLiveDisplay!.VideoId);
        Assert.Equal(PendingLiveVideoId, status.ClickTargetVideoId);
        Assert.Equal(VideoKind.Live, status.ClickTargetKind);
    }

    [Fact]
    public void 表示範囲より先の予定は表示されない()
    {
        var channel = CreateChannel();
        channel.State.PendingLives.Add(CreatePendingEntry(PendingLiveVideoId, DateTime.Now.AddDays(FarFutureScheduleDays), MonitorService.GraceStateNotStarted));
        channel.State.PendingPremieres.Add(CreatePendingEntry(PendingPremiereVideoId, DateTime.Now.AddDays(FarFutureScheduleDays), MonitorService.GraceStateNotStarted));

        var status = MonitorService.ResolveCardStatus(channel);

        Assert.Null(status.PendingLiveDisplay);
        Assert.Null(status.PendingPremiereDisplay);
        Assert.Null(status.ClickTargetVideoId);
    }

    [Fact]
    public void 集中確認を終えた予定は表示されない()
    {
        var channel = CreateChannel();
        channel.State.PendingLives.Add(CreatePendingEntry(PendingLiveVideoId, DateTime.Now.AddHours(-PastScheduleHours), MonitorService.GraceStateExpired));
        channel.State.PendingPremieres.Add(CreatePendingEntry(PendingPremiereVideoId, DateTime.Now.AddHours(-PastScheduleHours), MonitorService.GraceStateExpired));

        var status = MonitorService.ResolveCardStatus(channel);

        Assert.Null(status.PendingLiveDisplay);
        Assert.Null(status.PendingPremiereDisplay);
        Assert.Null(status.ClickTargetVideoId);
    }

    [Fact]
    public void ライブの通知がオフならライブは表示されない()
    {
        var channel = CreateChannel();
        channel.NotifyLive = false;
        channel.State.ActiveLives.Add(new PendingVideoEntry { VideoId = ActiveLiveVideoId, ActualStartTime = DateTime.Now });
        channel.State.PendingLives.Add(CreatePendingEntry(PendingLiveVideoId, DateTime.Now.AddHours(-PastScheduleHours), MonitorService.GraceStateNotStarted));

        var status = MonitorService.ResolveCardStatus(channel);

        Assert.Empty(status.ActiveLiveEntries);
        Assert.Null(status.PendingLiveDisplay);
        Assert.Null(status.ClickTargetVideoId);
    }

    [Fact]
    public void 動画の通知がオフならプレミアは表示されない()
    {
        var channel = CreateChannel();
        channel.NotifyVideo = false;
        channel.State.ActivePremieres.Add(new PendingVideoEntry { VideoId = ActivePremiereVideoId, ActualStartTime = DateTime.Now });
        channel.State.PendingPremieres.Add(CreatePendingEntry(PendingPremiereVideoId, DateTime.Now.AddHours(-PastScheduleHours), MonitorService.GraceStateNotStarted));

        var status = MonitorService.ResolveCardStatus(channel);

        Assert.Empty(status.ActivePremiereEntries);
        Assert.Null(status.PendingPremiereDisplay);
        Assert.Null(status.ClickTargetVideoId);
    }

    [Fact]
    public void 配信中と同じ動画は予定側に出ない()
    {
        var channel = CreateChannel();
        channel.State.ActiveLives.Add(new PendingVideoEntry { VideoId = ActiveLiveVideoId, ActualStartTime = DateTime.Now });
        channel.State.PendingLives.Add(CreatePendingEntry(ActiveLiveVideoId, DateTime.Now.AddHours(-PastScheduleHours), MonitorService.GraceStateNotStarted));

        var status = MonitorService.ResolveCardStatus(channel);

        Assert.Null(status.PendingLiveDisplay);
        Assert.Equal(ActiveLiveVideoId, status.ClickTargetVideoId);
    }

    [Fact]
    public void 公開中と同じプレミアは予定側に出ない()
    {
        var channel = CreateChannel();
        channel.State.ActivePremieres.Add(new PendingVideoEntry { VideoId = ActivePremiereVideoId, ActualStartTime = DateTime.Now });
        channel.State.PendingPremieres.Add(CreatePendingEntry(ActivePremiereVideoId, DateTime.Now.AddHours(-PastScheduleHours), MonitorService.GraceStateNotStarted));

        var status = MonitorService.ResolveCardStatus(channel);

        Assert.Null(status.PendingPremiereDisplay);
        Assert.Equal(ActivePremiereVideoId, status.ClickTargetVideoId);
        Assert.Equal(VideoKind.Premiere, status.ClickTargetKind);
    }

    /// <summary>全種別の通知がオンのテスト用チャンネルを作る</summary>
    private static ChannelInfo CreateChannel()
    {
        return new ChannelInfo
        {
            ChannelId   = TestChannelId,
            NotifyVideo = true,
            NotifyShort = true,
            NotifyLive  = true,
        };
    }

    /// <summary>予定（待機所）のエントリを作る</summary>
    private static PendingVideoEntry CreatePendingEntry(string videoId, DateTime scheduledAt, int graceRemaining)
    {
        return new PendingVideoEntry
        {
            VideoId        = videoId,
            ScheduledAt    = scheduledAt,
            GraceRemaining = graceRemaining,
        };
    }
}
