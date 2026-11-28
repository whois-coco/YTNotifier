using YTNotifier.Models;

namespace YTNotifier.Services;

/// <summary>
/// 監視サービスが出す通知・音の送り口。
/// アプリ本体は実際の通知を出す実装（NotificationSender）、テストでは送ろうとした内容を記録するだけの偽物を渡す。
/// 通知クリックの受け付け（NotificationService.RegisterToastActivation）は含めない。
/// </summary>
internal interface INotificationSender
{
    /// <summary>新着動画の通知を出す（NotificationService.ShowVideoNotificationAsync に相当）</summary>
    Task ShowVideoNotificationAsync(
        string channelName, string videoTitle, string kindLabel, string videoUrl,
        string channelId, VideoKind kind, string? channelThumbnailUrl, string? videoThumbnailUrl);

    /// <summary>通知を出さずに音だけ鳴らす（NotificationService.PlaySound に相当）</summary>
    void PlaySound(VideoKind kind);

    /// <summary>クォータ超過の通知を出す（NotificationService.ShowQuotaExceededNotification に相当）</summary>
    void ShowQuotaExceededNotification(DateTime resumeAt);

    /// <summary>BAN解除の通知を出す（NotificationService.ShowChannelRecoveredNotification に相当）</summary>
    void ShowChannelRecoveredNotification(string channelName, string channelId);

    /// <summary>テスト通知を出す（NotificationService.ShowTestNotification に相当）</summary>
    void ShowTestNotification();
}
