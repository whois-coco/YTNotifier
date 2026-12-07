using YTNotifier.Models;
using YTNotifier.Services;

namespace YTNotifier.Tests.Services;

/// <summary>
/// チャンネルカードのクリック先の決め方（MonitorService.ResolveCardStatus）のテスト。
/// 進行中 → 表示範囲内の予定 → 種別ごとの最新 の優先順と、予定同士・進行中同士の選び方を確かめる。
/// </summary>
public class CardStatusClickTargetTests
{
    /// <summary>早い方の予定を作るときに、開始予定時刻から前へずらす分数</summary>
    private const int EarlierScheduleOffsetMinutes = 10;

    /// <summary>開始が新しい方の進行中を作るときに、開始時刻から後ろへずらす分数</summary>
    private const int LaterStartOffsetMinutes = 5;

    private const string TestChannelId          = "UC_card_status_click_target_test";
    private const string PendingLiveVideoId     = "pending_live_video";
    private const string PendingPremiereVideoId = "pending_premiere_video";
    private const string ActiveLiveVideoId      = "active_live_video";
    private const string ActivePremiereVideoId  = "active_premiere_video";
    private const string LatestVideoId          = "latest_video";

    /// <summary>テストの現在時刻（2026-11-25 19:50）</summary>
    private static readonly DateTime Now = new(2026, 11, 25, 19, 50, 0);

    /// <summary>表示範囲内の開始予定時刻（2026-11-25 20:00）</summary>
    private static readonly DateTime ScheduledAt = new(2026, 11, 25, 20, 0, 0);

    /// <summary>進行中の開始時刻（2026-11-25 19:00）</summary>
    private static readonly DateTime ActualStartAt = new(2026, 11, 25, 19, 0, 0);

    [Fact]
    public void 同じ開始予定時刻のライブとプレミアならライブがクリック先になる()
    {
        var channel = CreateChannel();
        channel.State.PendingLives.Add(CreatePendingEntry(PendingLiveVideoId, ScheduledAt));
        channel.State.PendingPremieres.Add(CreatePendingEntry(PendingPremiereVideoId, ScheduledAt));

        var status = MonitorService.ResolveCardStatus(channel, Now);

        Assert.Equal(PendingLiveVideoId, status.ClickTargetVideoId);
        Assert.Equal(VideoKind.Live, status.ClickTargetKind);
    }

    [Fact]
    public void プレミアの開始予定がライブより早ければプレミアがクリック先になる()
    {
        var channel = CreateChannel();
        channel.State.PendingLives.Add(CreatePendingEntry(PendingLiveVideoId, ScheduledAt));
        channel.State.PendingPremieres.Add(CreatePendingEntry(PendingPremiereVideoId, ScheduledAt.AddMinutes(-EarlierScheduleOffsetMinutes)));

        var status = MonitorService.ResolveCardStatus(channel, Now);

        Assert.Equal(PendingPremiereVideoId, status.ClickTargetVideoId);
        Assert.Equal(VideoKind.Premiere, status.ClickTargetKind);
    }

    [Fact]
    public void プレミアの予定だけならプレミアがクリック先になる()
    {
        var channel = CreateChannel();
        channel.State.PendingPremieres.Add(CreatePendingEntry(PendingPremiereVideoId, ScheduledAt));

        var status = MonitorService.ResolveCardStatus(channel, Now);

        Assert.Equal(PendingPremiereVideoId, status.ClickTargetVideoId);
        Assert.Equal(VideoKind.Premiere, status.ClickTargetKind);
    }

    [Fact]
    public void 進行中のライブとプレミアがあれば開始が新しい方がクリック先になる()
    {
        var channel = CreateChannel();
        channel.State.ActiveLives.Add(CreateActiveEntry(ActiveLiveVideoId, ActualStartAt));
        channel.State.ActivePremieres.Add(CreateActiveEntry(ActivePremiereVideoId, ActualStartAt.AddMinutes(LaterStartOffsetMinutes)));
        channel.State.PendingLives.Add(CreatePendingEntry(PendingLiveVideoId, ScheduledAt));

        var status = MonitorService.ResolveCardStatus(channel, Now);

        Assert.Equal(ActivePremiereVideoId, status.ClickTargetVideoId);
        Assert.Equal(VideoKind.Premiere, status.ClickTargetKind);
    }

    [Fact]
    public void 進行中も予定もなければ最新の動画がクリック先になる()
    {
        var channel = CreateChannel();
        channel.State.LatestVideoId = LatestVideoId;
        channel.State.LatestKind    = VideoKind.Short;

        var status = MonitorService.ResolveCardStatus(channel, Now);

        Assert.Equal(LatestVideoId, status.ClickTargetVideoId);
        Assert.Equal(VideoKind.Short, status.ClickTargetKind);
    }

    [Fact]
    public void 最新の動画が削除済みならクリック先はない()
    {
        var channel = CreateChannel();
        channel.State.LatestVideoId      = LatestVideoId;
        channel.State.LatestKind         = VideoKind.Video;
        channel.State.LatestVideoDeleted = true;

        var status = MonitorService.ResolveCardStatus(channel, Now);

        Assert.Null(status.ClickTargetVideoId);
        Assert.Null(status.ClickTargetKind);
    }

    /// <summary>全種別の通知がオンのチャンネルを作る</summary>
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

    /// <summary>集中確認が未開始の予定（待機所）のエントリを作る</summary>
    private static PendingVideoEntry CreatePendingEntry(string videoId, DateTime scheduledAt)
    {
        return new PendingVideoEntry
        {
            VideoId        = videoId,
            ScheduledAt    = scheduledAt,
            GraceRemaining = MonitorService.GraceStateNotStarted,
        };
    }

    /// <summary>進行中（配信中・公開中）のエントリを作る</summary>
    private static PendingVideoEntry CreateActiveEntry(string videoId, DateTime actualStartTime)
    {
        return new PendingVideoEntry
        {
            VideoId         = videoId,
            ActualStartTime = actualStartTime,
        };
    }
}
