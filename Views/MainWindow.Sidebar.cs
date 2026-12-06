using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using YTNotifier.Constants;
using YTNotifier.Models;
using YTNotifier.Services;
using Application      = System.Windows.Application;
using Brush            = System.Windows.Media.Brush;
using Brushes          = System.Windows.Media.Brushes;
using Button           = System.Windows.Controls.Button;
using Cursors          = System.Windows.Input.Cursors;
using DataObject       = System.Windows.DataObject;
using DragDropEffects  = System.Windows.DragDropEffects;
using DragEventArgs    = System.Windows.DragEventArgs;
using Geometry         = System.Windows.Media.Geometry;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using KeyEventArgs     = System.Windows.Input.KeyEventArgs;
using Orientation      = System.Windows.Controls.Orientation;
using Path             = System.Windows.Shapes.Path;
using TextBox          = System.Windows.Controls.TextBox;

namespace YTNotifier.Views;

public partial class MainWindow : System.Windows.Window
{
    private const int    ExpandedTotalWidth      = SidebarExpandedWidth  + ContentWidthNormal;  // 515
    private const int    WindowMinHeight         = 500;

    /// <summary>現在ページを表す文字列（レポートページ）</summary>
    private const string CurrentNavReport        = "Report";

    /// <summary>チャンネル一覧ページのタイトルバー表示名</summary>
    private const string WatchPageTitle          = "YouTubeCh一覧";

    // 監視ステータス表示のラベル（文字表示とツールチップの両方で使用）
    private const string StatusLabelRunning       = "監視中";
    private const string StatusLabelStopped       = "停止中";
    private const string StatusLabelOffline       = "オフライン";
    private const string StatusLabelQuotaExceeded = "クォータ超過";

    private bool _isOffline             = false;

    // ===== 監視ステータス =====
    private void UpdateMonitorStatus(bool isRunning)
    {
        var quotaUntil   = _monitorService.QuotaSuspendedUntil;
        var quotaSuspend = quotaUntil.HasValue;

        // クォータ停止中は強制的に停止扱い
        var effectiveRunning = !quotaSuspend && isRunning;

        IconRunning.Visibility  = (!_isOffline && effectiveRunning) ? Visibility.Visible : Visibility.Collapsed;
        IconStopped.Visibility  = (!_isOffline && !effectiveRunning) ? Visibility.Visible : Visibility.Collapsed;
        IconOffline.Visibility  = _isOffline ? Visibility.Visible : Visibility.Collapsed;

        StatusText.Text = _isOffline ? StatusLabelOffline
            : quotaSuspend ? StatusLabelQuotaExceeded
            : effectiveRunning ? StatusLabelRunning : StatusLabelStopped;
        StatusText.Foreground = _isOffline
            ? (System.Windows.Media.Brush)Application.Current.Resources["ErrorBrush"]
            : quotaSuspend
                ? (System.Windows.Media.Brush)Application.Current.Resources["WarningBrush"]
                : effectiveRunning
                    ? (System.Windows.Media.Brush)Application.Current.Resources["SuccessBrush"]
                    : (System.Windows.Media.Brush)Application.Current.Resources["SidebarTextBrush"];
        StatusText.Visibility = _sidebarCollapsed ? Visibility.Collapsed : Visibility.Visible;

        StatusBadge.ToolTip = _isOffline ? StatusLabelOffline
            : quotaSuspend ? $"クォータ超過のため停止中({quotaUntil!.Value:HH:mm} に再開)"
            : effectiveRunning ? StatusLabelRunning : StatusLabelStopped;

        if (_sidebarCollapsed) UpdateToggleIconColor(effectiveRunning);
    }

    /// <summary>NIC状態・HTTP疎通・pingの順でネットワーク接続を確認する</summary>
    internal async void CheckNetworkState()
    {
        var isAvailable = await NetworkStatusService.IsOnlineAsync();

        if (isAvailable == _isOffline)
            UpdateNetworkState(isAvailable);
    }

    internal void UpdateNetworkState(bool isAvailable)
    {
        _isOffline = !isAvailable;

        // チャンネルリスト表示切替
        ChannelList.Visibility   = isAvailable ? Visibility.Visible   : Visibility.Collapsed;
        OfflinePanel.Visibility  = isAvailable ? Visibility.Collapsed : Visibility.Visible;

        // 監視ステータスアイコン更新
        UpdateMonitorStatus(_monitorService.IsRunning);

        if (_isOffline)
        {
            if (_monitorService.IsRunning) _monitorService.Stop();
            AppLogger.Log(LogMsg.NetworkDisconnected);
        }
        else
        {
            AppLogger.Log(LogMsg.NetworkRestored);
            if (!string.IsNullOrEmpty(_settingsService.Settings.ApiKey))
            {
                _monitorService.Start();
                UpdateMonitorStatus(true);
            }
        }
    }

    // ===== サイドバー =====
    private void SidebarToggle_Click(object sender, RoutedEventArgs eventArgs)
    {
        if (_sidebarCollapsed) { AppLogger.Log(LogMsg.SidebarToggled, null, AppConstants.LogExpandedText); ExpandSidebar(); }
        else                   { AppLogger.Log(LogMsg.SidebarToggled, null, AppConstants.LogCollapsedText); CollapseSidebar(); }
    }

    private void UpdateMinWidth() { MinHeight = WindowMinHeight * WindowScaleService.GetScaleFactor(); }

    private void SyncWindowWidth()
    {
        var scaleFactor = WindowScaleService.GetScaleFactor();

        if (_settingsService.Settings.CompactMode)
        {
            ContentColumn.Width    = new GridLength(ContentWidthCompact);
            ContentColumn.MinWidth = ContentWidthCompact;
            MaxWidth = MinWidth = Width = CompactTotalWidth * scaleFactor;
            return;
        }
        var target = (_sidebarCollapsed ? CollapsedTotalWidth : ExpandedTotalWidth) * scaleFactor;
        MaxWidth = MinWidth = target;
        if ((int)Width != (int)target) Width = target; // target は拡大率適用後の double のため整数丸めで比較する
    }

    private void UpdateToggleIcon(string direction)
    {
        Dispatcher.BeginInvoke(() =>
        {
            var collapse = SidebarToggleButton.Template?.FindName("CollapseIcon", SidebarToggleButton)
                as System.Windows.Shapes.Path;
            var expand   = SidebarToggleButton.Template?.FindName("ExpandToggleIcon", SidebarToggleButton)
                as System.Windows.Shapes.Path;
            var lbl      = SidebarToggleButton.Template?.FindName("LblSidebarToggleButton", SidebarToggleButton)
                as System.Windows.Controls.TextBlock;
            bool showCollapse = direction == "◀";
            if (collapse != null) collapse.Visibility = showCollapse ? Visibility.Visible   : Visibility.Collapsed;
            if (expand   != null) expand.Visibility   = showCollapse ? Visibility.Collapsed : Visibility.Visible;
            if (lbl      != null) lbl.Text            = showCollapse ? "折り畳む" : "展開する";
            SidebarToggleButton.ToolTip = showCollapse ? "折り畳む" : "展開する";
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void UpdateToggleIconColor(bool isRunning)
    {
        // 折り畳み時の色設定は不要（展開ボタンは常にSidebarTextBrush）
    }

    // ===== ナビゲーション =====
    private void UpdateTitleBar(object sender, bool logSwitch = true)
    {
        if (sender == NavWatch)
        {
            if (logSwitch) AppLogger.Log(LogMsg.NavPageSwitched, null, "チャンネル");
            TitleText.Text               = WatchPageTitle;
            TitleIconWatch.Visibility    = Visibility.Visible;
            TitleIconDormant.Visibility  = Visibility.Collapsed;
            TitleIconReport.Visibility   = Visibility.Collapsed;
            TitleIconSettings.Visibility = Visibility.Collapsed;
            TitleCountText.Visibility    = Visibility.Visible;
        }
        else if (sender == NavDormant)
        {
            if (logSwitch) AppLogger.Log(LogMsg.NavPageSwitched, null, "休眠");
            TitleText.Text               = "休眠リスト";
            TitleIconWatch.Visibility    = Visibility.Collapsed;
            TitleIconDormant.Visibility  = Visibility.Visible;
            TitleIconReport.Visibility   = Visibility.Collapsed;
            TitleIconSettings.Visibility = Visibility.Collapsed;
            TitleCountText.Visibility    = Visibility.Visible;
        }
        else if (sender == NavReport)
        {
            if (logSwitch) AppLogger.Log(LogMsg.NavPageSwitched, null, ReportPageName);
            TitleText.Text               = ReportPageName;
            TitleIconWatch.Visibility    = Visibility.Collapsed;
            TitleIconDormant.Visibility  = Visibility.Collapsed;
            TitleIconReport.Visibility   = Visibility.Visible;
            TitleIconSettings.Visibility = Visibility.Collapsed;
            TitleCountText.Visibility    = Visibility.Collapsed;
        }
    }

    private void Nav_Click(object sender, RoutedEventArgs eventArgs)
    {
        UpdateTitleBar(sender);

        // NavSettings はページ遷移ボタンではなく、ミュートワード設定ボタン等と同種の単発起動ボタン
        // （設定ウィンドウをモーダル表示するだけで、メイン画面のページ切り替えは行わない）
        if (sender == NavSettings)
        {
            new SettingsWindow(this, _settingsService, _monitorService, _loggerService, _pluginBridge).ShowDialog();
            RefreshChannelList();
            RefreshDormantChannelList();
            // チェック間隔の変更で見積りが変わるため、レポート表示中なら再描画する
            if (_currentNav == CurrentNavReport) RefreshReportPage();
            InvalidateVisual();
            UpdateLayout();
            return;
        }

        PageWatch.Visibility    = Visibility.Collapsed;
        PageDormant.Visibility  = Visibility.Collapsed;
        PageReport.Visibility   = Visibility.Collapsed;

        if (sender == NavDormant)
        {
            PageDormant.Visibility  = Visibility.Visible;
            _currentNav = "Dormant";
            RefreshDormantChannelList();
        }
        else if (sender == NavReport)
        {
            PageReport.Visibility   = Visibility.Visible;
            _currentNav             = CurrentNavReport;
            RefreshReportPage();
        }
        else if (sender == NavWatch)
        {
            PageWatch.Visibility = Visibility.Visible;
            _currentNav          = "Watch";
            RefreshChannelList();
        }

        // セレクターバー切り替え
        SetNavSelectorBar(NavWatch,   sender == NavWatch);
        SetNavSelectorBar(NavDormant, sender == NavDormant);
        SetNavSelectorBar(NavReport,  sender == NavReport);
    }

    // ===== ナビゲーション・ホットキー =====
    private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs eventArgs)
    {
        if (Keyboard.FocusedElement is TextBox) return;

        switch (eventArgs.Key)
        {
            case Key.D1: eventArgs.Handled = true; Nav_Click(NavWatch,    new RoutedEventArgs()); break;
            case Key.D2: eventArgs.Handled = true; Nav_Click(NavDormant,  new RoutedEventArgs()); break;
            case Key.D3: eventArgs.Handled = true; Nav_Click(NavReport,   new RoutedEventArgs()); break;
            case Key.D4: eventArgs.Handled = true; Nav_Click(NavSettings, new RoutedEventArgs()); break;
            case Key.D5: eventArgs.Handled = true; MuteButton_Click(MuteButton, new RoutedEventArgs()); break;
            case Key.D6: eventArgs.Handled = true; CompactModeButton_Click(CompactModeButton, new RoutedEventArgs()); break;
            case Key.D7: eventArgs.Handled = true; PinButton_Click(PinButton, new RoutedEventArgs()); break;
        }
    }

    private void NavWatch_RightClick(object sender, System.Windows.Input.MouseButtonEventArgs eventArgs)
    {
        eventArgs.Handled = true;
        var clearItem = new MenuItem { Header = "🔔 NEWバッジを全て消す" };
        clearItem.Click += (_, _) =>
        {
            var channels = _settingsService.Channels.GetChannelsSnapshot().Where(c => c.HasUnread).ToList();
            foreach (var unreadChannel in channels) unreadChannel.HasUnread = false;
            if (channels.Count > 0)
            {
                _settingsService.MarkDirty();
                RefreshChannelList();
            }
            AppLogger.Log(LogMsg.CategoryContextClearNew, null, "全チャンネル");
        };

        var hasUnread = _settingsService.Channels.GetChannelsSnapshot().Any(c => c.HasUnread);
        clearItem.IsEnabled = hasUnread;
        clearItem.Opacity   = hasUnread ? 1.0 : 0.4;

        var menu = new ContextMenu();
        WindowScaleService.ApplyScaleToContextMenu(menu, _scaleTransform);
        menu.Items.Add(clearItem);
        menu.IsOpen = true;
    }

    private void SetNavSelectorBar(Button btn, bool active)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (btn.Template?.FindName("SelectorBar", btn) is Border bar)
            {
                if (active)
                    SetDynamicBrush(bar, Border.BackgroundProperty, "SidebarActiveBrush");
                else
                    bar.Background = System.Windows.Media.Brushes.Transparent;
            }
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    // ===== タイトルバー =====
    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs eventArgs)
        => WindowTitleBarHelper.CaptionDragOnPress(this, eventArgs);

    private void TitleBar_Minimize(object sender, RoutedEventArgs eventArgs) => WindowState = System.Windows.WindowState.Minimized;

    private void TitleBar_Close(object sender, RoutedEventArgs eventArgs) => Close();

    // ===== ミュートボタン =====
    private void MuteButton_Click(object sender, RoutedEventArgs eventArgs)
    {
        _isMuted = !_isMuted;
        var settings = _settingsService.Settings;

        if (_isMuted)
        {
            _preMuteDesktopNotification      = settings.ShowDesktopNotification;
            _preMuteNotificationSound        = settings.NotificationSound;
            _preMuteFlashTaskbar             = settings.FlashTaskbar;
            settings.PreMuteDesktopNotification     = _preMuteDesktopNotification;
            settings.PreMuteNotificationSound       = _preMuteNotificationSound;
            settings.PreMuteFlashTaskbar            = _preMuteFlashTaskbar;
            settings.IsMuted                        = true;
            settings.ShowDesktopNotification        = false;
            settings.NotificationSound              = false;
            settings.FlashTaskbar                   = false;
        }
        else
        {
            settings.ShowDesktopNotification = _preMuteDesktopNotification;
            settings.NotificationSound       = _preMuteNotificationSound;
            settings.FlashTaskbar            = _preMuteFlashTaskbar;
            settings.IsMuted                 = false;
        }

        AppLogger.Log(LogMsg.SettingMute, null, AppLogger.OnOffText(_isMuted));
        UpdateMuteButton(_isMuted);
        _settingsService.MarkDirty();
    }

    private void UpdateMuteButton(bool muted)
    {
        var template = MuteButton.Template;
        if (template == null) return;

        foreach (var iconName in new[] { "BellIcon", "BellIcon2" })
            if (template.FindName(iconName, MuteButton) is System.Windows.Shapes.Path iconPath)
                iconPath.Visibility = muted ? Visibility.Collapsed : Visibility.Visible;

        foreach (var iconName in new[] { "BellOffIcon", "BellOffIcon2", "BellOffIcon3", "BellOffIcon4" })
            if (template.FindName(iconName, MuteButton) is System.Windows.Shapes.Path iconPath)
                iconPath.Visibility = muted ? Visibility.Visible : Visibility.Collapsed;

        MuteButton.ToolTip = muted ? "通知ミュート: ON(クリックで解除)" : "通知ミュート: OFF";
    }

    // ===== コンパクトモードボタン =====
    private void CompactModeButton_Click(object sender, RoutedEventArgs eventArgs)
    {
        var enabled = !_settingsService.Settings.CompactMode;
        AppLogger.Log(LogMsg.SettingCompactMode, null, AppLogger.OnOffText(enabled));
        ApplyCompactMode(enabled);
    }

    private void UpdateCompactModeButton(bool enabled)
    {
        if (CompactModeButton.Template?.FindName("ShrinkIcon", CompactModeButton) is System.Windows.Shapes.Path shrink)
            shrink.Visibility = enabled ? Visibility.Visible   : Visibility.Collapsed;
        if (CompactModeButton.Template?.FindName("ExpandIcon", CompactModeButton) is System.Windows.Shapes.Path expand)
            expand.Visibility = enabled ? Visibility.Collapsed : Visibility.Visible;
        CompactModeButton.ToolTip = enabled ? "コンパクトモード: ON(クリックで解除)" : "コンパクトモード: OFF";
    }

    // ===== ピンボタン =====
    private void PinButton_Click(object sender, RoutedEventArgs eventArgs)
    {
        SetAlwaysOnTop(!_settingsService.Settings.AlwaysOnTop);
    }

    private void UpdatePinButton(bool pinned)
    {
        if (PinButton.Template?.FindName("PinIcon", PinButton) is System.Windows.Shapes.Path icon)
            SetDynamicBrush(icon, System.Windows.Shapes.Path.StrokeProperty, pinned ? "ErrorBrush" : "SidebarTextBrush");
        PinButton.ToolTip = pinned ? "常に前面に表示: ON(クリックで解除)" : "常に前面に表示: OFF";
    }

}
