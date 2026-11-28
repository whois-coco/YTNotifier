using Application = System.Windows.Application;
using YTNotifier.Models;

namespace YTNotifier.Services;

/// <summary>
/// 監視サービスの送り口の本物の実装。NotificationService の同名の静的メソッドをそのまま呼ぶ。
/// </summary>
internal sealed class NotificationSender : INotificationSender
{
    private readonly SettingsService _settingsService;

    internal NotificationSender(SettingsService settingsService)
    {
        _settingsService = settingsService;
    }

    public Task ShowVideoNotificationAsync(
        string channelName, string videoTitle, string kindLabel, string videoUrl,
        string channelId, VideoKind kind, string? channelThumbnailUrl, string? videoThumbnailUrl)
        => NotificationService.ShowVideoNotificationAsync(
            _settingsService, channelName, videoTitle, kindLabel, videoUrl,
            channelId, kind, channelThumbnailUrl, videoThumbnailUrl);

    public void PlaySound(VideoKind kind) => NotificationService.PlaySound(_settingsService, kind);

    /// <summary>
    /// クォータ超過の通知を画面のスレッドへ回して出す。
    /// 画面（Application.Current）がなければ出さない
    /// </summary>
    public void ShowQuotaExceededNotification(DateTime resumeAt)
    {
        Application.Current?.Dispatcher.InvokeAsync(() =>
            NotificationService.ShowQuotaExceededNotification(resumeAt));
    }

    public void ShowChannelRecoveredNotification(string channelName, string channelId)
        => NotificationService.ShowChannelRecoveredNotification(channelName, channelId);

    public void ShowTestNotification() => NotificationService.ShowTestNotification(_settingsService);
}
