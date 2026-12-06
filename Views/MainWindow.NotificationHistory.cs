using System.Windows;
using YTNotifier.Services;

namespace YTNotifier.Views;

// 部分クラス: 画面下部の「新着 ○件」の帯と新着履歴の一覧（受け口のみ。件数の計算・確認済みの管理は新着履歴サービス側）
public partial class MainWindow
{
    /// <summary>画面下部の帯の文言（{0}=未確認の件数）</summary>
    private const string NotificationHistoryBannerFormat = "新着 {0}件";

    /// <summary>新着履歴サービスの変更イベントのハンドラ（解除用に保持）</summary>
    private Action? _onNotificationHistoryChanged;

    /// <summary>新着履歴サービスの変更イベントを購読し、現在の件数を帯へ1回反映する。起動時（MainWindow_Loaded）に呼ぶ</summary>
    private void InitNotificationHistoryBanner()
    {
        _onNotificationHistoryChanged = () => Dispatcher.InvokeAsync(RefreshNotificationHistoryBanner);
        NotificationHistoryService.Instance.HistoryChanged += _onNotificationHistoryChanged;
        RefreshNotificationHistoryBanner();
    }

    /// <summary>新着履歴サービスの変更イベントの購読を解除する。ウィンドウを閉じて終了するときに呼ぶ</summary>
    private void UnsubscribeNotificationHistory()
    {
        if (_onNotificationHistoryChanged == null) return;
        NotificationHistoryService.Instance.HistoryChanged -= _onNotificationHistoryChanged;
        _onNotificationHistoryChanged = null;
    }

    /// <summary>
    /// 未確認の件数を帯へ反映し、1件以上なら表示・0件なら非表示にする。画面スレッドで呼ぶ。
    /// メイン画面内に通知ウィンドウを表示している間は、件数によらず非表示のままにする（すべて消えたらこの処理で戻す）
    /// </summary>
    private void RefreshNotificationHistoryBanner()
    {
        var unconfirmedCount = NotificationHistoryService.Instance.GetUnconfirmedCount();
        NotificationHistoryBannerText.Text = string.Format(NotificationHistoryBannerFormat, unconfirmedCount);
        NotificationHistoryBanner.Visibility = unconfirmedCount > 0 && !IsNotificationOverlayShowing
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    /// <summary>
    /// 帯のクリック。全件を確認済みにして帯を消してから新着履歴の一覧を開き、閉じたら表示した分（確認済みの履歴）を消去する。
    /// 一覧を開いている間に届いた新着は未確認のため消さない
    /// </summary>
    private void NotificationHistoryBanner_Click(object sender, RoutedEventArgs eventArgs)
    {
        var notificationHistoryService = NotificationHistoryService.Instance;
        notificationHistoryService.MarkAllConfirmed();
        RefreshNotificationHistoryBanner();

        var historyEntries = notificationHistoryService.GetSnapshot();
        new VideoListPopupWindow(this, historyEntries, _settingsService, _pluginBridge).ShowDialog();

        var removedCount = notificationHistoryService.RemoveConfirmed();
        AppLogger.Log(LogMsg.NotificationHistoryCleared, null, removedCount);
    }
}
