using System.Windows;
using YTNotifier.Controls;
using YTNotifier.Models;
using YTNotifier.Services;

namespace YTNotifier.Views;

// 部分クラス: 通知ウィンドウのメイン画面内の表示（受け口とアニメーションのみ。出す・出さない／メイン画面内に出せるか／順番待ちの判断は AppNotificationPresenter 側）
public partial class MainWindow
{
    /// <summary>メイン画面内に通知を表示している間か（表示中は「新着 ○件」の帯を隠す）</summary>
    private bool IsNotificationOverlayShowing => NotificationOverlayPanel.Children.Count > 0;

    /// <summary>通知ウィンドウの表示する側（メイン画面内）を登録する。起動時（MainWindow_Loaded）、監視開始より前に呼ぶ</summary>
    private void InitNotificationOverlay()
    {
        AppNotificationPresenter.Instance.AttachHosts(
            _settingsService,
            new NotificationOverlayHost(this),
            GetMainWindowDisplayState);
    }

    /// <summary>メイン画面内に出せるかの判定に使う、今のメイン画面の状態（表示中か・最小化されているか）</summary>
    private MainWindowDisplayState GetMainWindowDisplayState()
        => new(IsVisible, WindowState == System.Windows.WindowState.Minimized);

    /// <summary>通知1件をメイン画面の下端に加えてせり上げる。表示中は「新着 ○件」の帯を隠す</summary>
    private void ShowNotificationOverlayCard(AppNotificationContent content, Action<AppNotificationContent> clicked, Action closed)
    {
        var card = new NotificationCard(content);
        card.Clicked += clicked;
        card.Closed  += closedCard =>
        {
            NotificationOverlayPanel.Children.Remove(closedCard);
            // すべて消えたら帯を戻す（未確認の件数に従う）
            if (!IsNotificationOverlayShowing)
                RefreshNotificationHistoryBanner();
            closed();
        };

        NotificationOverlayPanel.Children.Add(card);
        NotificationHistoryBanner.Visibility = Visibility.Collapsed;
    }

    /// <summary>メイン画面内の表示する側（受け口をメイン画面へ渡すだけ）</summary>
    private sealed class NotificationOverlayHost : IAppNotificationHost
    {
        private readonly MainWindow _mainWindow;

        internal NotificationOverlayHost(MainWindow mainWindow)
        {
            _mainWindow = mainWindow;
        }

        public void ShowCard(AppNotificationContent content, Action<AppNotificationContent> clicked, Action closed)
            => _mainWindow.ShowNotificationOverlayCard(content, clicked, closed);
    }
}
