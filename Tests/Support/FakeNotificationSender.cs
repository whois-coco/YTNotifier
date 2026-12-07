using YTNotifier.Models;
using YTNotifier.Services;

namespace YTNotifier.Tests.Support;

/// <summary>送り口に送ろうとした内容の種類</summary>
internal enum SentNotificationType
{
    /// <summary>新着動画の通知</summary>
    Video,

    /// <summary>音だけ</summary>
    Sound,

    /// <summary>クォータ超過の通知</summary>
    QuotaExceeded,

    /// <summary>BAN解除の通知</summary>
    ChannelRecovered,

    /// <summary>テスト通知</summary>
    Test,
}

/// <summary>送り口に送ろうとした内容1件分。その種類で受け取らない項目は null</summary>
internal sealed record SentNotification(
    SentNotificationType Type,
    string?    ChannelName = null,
    string?    VideoTitle = null,
    string?    KindLabel = null,
    string?    VideoUrl = null,
    string?    ChannelId = null,
    VideoKind? Kind = null,
    DateTime?  ResumeAt = null);

/// <summary>
/// 偽の通知の送り口。送ろうとした内容を順番に記録するだけで、画面には何も出さず音も鳴らさない。
/// </summary>
internal sealed class FakeNotificationSender : INotificationSender
{
    private readonly object _recordLock = new();
    private readonly List<SentNotification> _sentNotifications = new();

    /// <summary>記録した内容（送ろうとした順）の写し</summary>
    public IReadOnlyList<SentNotification> SentNotifications
    {
        get
        {
            lock (_recordLock)
            {
                return _sentNotifications.ToList();
            }
        }
    }

    public Task ShowVideoNotificationAsync(
        string channelName, string videoTitle, string kindLabel, string videoUrl,
        string channelId, VideoKind kind, string? channelThumbnailUrl, string? videoThumbnailUrl)
    {
        Add(new SentNotification(
            SentNotificationType.Video,
            ChannelName: channelName,
            VideoTitle:  videoTitle,
            KindLabel:   kindLabel,
            VideoUrl:    videoUrl,
            ChannelId:   channelId,
            Kind:        kind));
        return Task.CompletedTask;
    }

    public void PlaySound(VideoKind kind)
        => Add(new SentNotification(SentNotificationType.Sound, Kind: kind));

    public void ShowQuotaExceededNotification(DateTime resumeAt)
        => Add(new SentNotification(SentNotificationType.QuotaExceeded, ResumeAt: resumeAt));

    public void ShowChannelRecoveredNotification(string channelName, string channelId)
        => Add(new SentNotification(SentNotificationType.ChannelRecovered, ChannelName: channelName, ChannelId: channelId));

    public void ShowTestNotification()
        => Add(new SentNotification(SentNotificationType.Test));

    private void Add(SentNotification sentNotification)
    {
        lock (_recordLock)
        {
            _sentNotifications.Add(sentNotification);
        }
    }
}
