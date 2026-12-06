using Application = System.Windows.Application;
using YTNotifier.Models;

namespace YTNotifier.Services;

/// <summary>
/// 監視サービスの送り口の本物の実装。設定の「通知方法」に応じて、
/// トースト（NotificationService の同名の静的メソッド）か YTNotifier の通知ウィンドウ（AppNotificationPresenter）へ振り分ける。
/// </summary>
internal sealed class NotificationSender : INotificationSender
{
    private readonly SettingsService _settingsService;

    internal NotificationSender(SettingsService settingsService)
    {
        _settingsService = settingsService;
    }

    /// <summary>通知方法がトーストか（毎回その時点の設定を読む）</summary>
    private bool UsesToast => _settingsService.Settings.NotificationDisplayMode == NotificationDisplayMode.Toast;

    public Task ShowVideoNotificationAsync(
        string channelName, string videoTitle, string kindLabel, string videoUrl,
        string channelId, VideoKind kind, string? channelThumbnailUrl, string? videoThumbnailUrl)
    {
        if (UsesToast)
        {
            return NotificationService.ShowVideoNotificationAsync(
                _settingsService, channelName, videoTitle, kindLabel, videoUrl,
                channelId, kind, channelThumbnailUrl, videoThumbnailUrl);
        }

        return AppNotificationPresenter.Instance.ShowVideoNotificationAsync(
            _settingsService, channelName, videoTitle, kindLabel, videoUrl,
            channelId, kind, channelThumbnailUrl, videoThumbnailUrl);
    }

    public void PlaySound(VideoKind kind) => NotificationService.PlaySound(_settingsService, kind);

    /// <summary>
    /// クォータ超過の通知を画面のスレッドへ回して出す。
    /// 画面（Application.Current）がなければ出さない
    /// </summary>
    public void ShowQuotaExceededNotification(DateTime resumeAt)
    {
        Application.Current?.Dispatcher.InvokeAsync(() =>
        {
            if (UsesToast)
                NotificationService.ShowQuotaExceededNotification(resumeAt);
            else
                AppNotificationPresenter.Instance.ShowQuotaExceededNotification(resumeAt);
        });
    }

    public void ShowChannelRecoveredNotification(string channelName, string channelId)
    {
        if (UsesToast)
            NotificationService.ShowChannelRecoveredNotification(channelName, channelId);
        else
            AppNotificationPresenter.Instance.ShowChannelRecoveredNotification(channelName, channelId);
    }

    public void ShowTestNotification()
    {
        if (UsesToast)
            NotificationService.ShowTestNotification(_settingsService);
        else
            AppNotificationPresenter.Instance.ShowTestNotification(_settingsService);
    }
}
