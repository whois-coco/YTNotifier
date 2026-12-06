using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using YTNotifier.Constants;
using YTNotifier.Models;
using YTNotifier.Services;
using Application  = System.Windows.Application;
using Brush        = System.Windows.Media.Brush;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace YTNotifier.Views;

public partial class SettingsWindow : Window
{
    /// <summary>設定コントロールの初期化中はイベントハンドラを黙らせるためのフラグ（MainWindow と同じ考え方の独立フィールド）。</summary>
    private bool _loadingSettings = false;

    /// <summary>設定画面を開いた時点の拡大率。閉じた時にこの値と比較し、変化していればメイン画面へ反映する。</summary>
    private readonly int _scalePercentAtOpen;

    private readonly SettingsService _settingsService;
    private readonly MonitorService  _monitorService;
    private readonly LoggerService   _loggerService;
    private readonly PluginBridge    _pluginBridge;

    public SettingsWindow(Window owner, SettingsService settingsService, MonitorService monitorService,
        LoggerService loggerService, PluginBridge pluginBridge)
    {
        _settingsService = settingsService;
        _monitorService  = monitorService;
        _loggerService   = loggerService;
        _pluginBridge    = pluginBridge;
        InitializeComponent();
        WindowScaleService.ApplyToNewWindow(this);
        Owner   = owner;
        WindowCornerHelper.ApplyOnLoaded(this);

        _scalePercentAtOpen = _settingsService.Settings.WindowScalePercent;

        LoadSettings();
        SelectCategory(CategoryNavBasic);

        Closed += SettingsWindow_Closed;
    }

    private void SettingsWindow_Closed(object? sender, EventArgs eventArgs)
    {
        if (_settingsService.Settings.WindowScalePercent != _scalePercentAtOpen
            && Owner is MainWindow mainWindow)
        {
            mainWindow.ApplyWindowScaleChange();
        }
    }

    // ===== タイトルバー =====

    private void TitleBar_MouseDown(object sender, MouseButtonEventArgs eventArgs)
        => WindowTitleBarHelper.DragMoveOnPress(this, eventArgs);

    private void CloseButton_Click(object sender, RoutedEventArgs eventArgs) => Close();

    private void SettingsWindow_KeyDown(object sender, KeyEventArgs eventArgs)
    {
        if (eventArgs.Key == Key.Escape) Close();
    }

    // ===== カテゴリナビゲーション（縦） =====

    private Dictionary<object, UIElement> BuildCategoryPages() => new()
    {
        [CategoryNavBasic]        = CategoryPageBasic,
        [CategoryNavDisplay]      = CategoryPageDisplay,
        [CategoryNavNotification] = CategoryPageNotification,
        [CategoryNavLog]          = CategoryPageLog,
        [CategoryNavData]         = CategoryPageData,
        [CategoryNavPlugins]      = CategoryPagePlugins,
        [CategoryNavAbout]        = CategoryPageAbout,
    };

    private Dictionary<object, string> BuildCategoryNames() => new()
    {
        [CategoryNavBasic]        = "基本設定",
        [CategoryNavDisplay]      = "デザイン",
        [CategoryNavNotification] = "通知",
        [CategoryNavLog]          = "ログ",
        [CategoryNavData]         = "データ管理",
        [CategoryNavPlugins]      = "プラグイン",
        [CategoryNavAbout]        = "ABOUT",
    };

    private void CategoryNav_Click(object sender, MouseButtonEventArgs eventArgs) => SelectCategory(sender);

    private const string SelectedCategoryBrushKey = "PrimaryBrush";

    private void SelectCategory(object sender)
    {
        var pages = BuildCategoryPages();
        var names = BuildCategoryNames();

        if (names.TryGetValue(sender, out var categoryName))
            AppLogger.Log(LogMsg.SettingsSubNavSwitched, null, categoryName);

        foreach (var (nav, page) in pages)
        {
            page.Visibility = Visibility.Collapsed;
            if (nav is Border navBorder)
            {
                navBorder.BorderBrush = new SolidColorBrush(Colors.Transparent);
                if (navBorder.Child is StackPanel navPanel)
                    foreach (var child in navPanel.Children.OfType<TextBlock>())
                        MainWindow.SetDynamicBrush(child, TextBlock.ForegroundProperty, "TextMutedBrush");
            }
        }

        if (sender is Border active && pages.TryGetValue(active, out var activePage))
        {
            activePage.Visibility = Visibility.Visible;
            MainWindow.SetDynamicBrush(active, Border.BorderBrushProperty, SelectedCategoryBrushKey);
            if (active.Child is StackPanel activeSp)
                foreach (var child in activeSp.Children.OfType<TextBlock>())
                    MainWindow.SetDynamicBrush(child, TextBlock.ForegroundProperty, SelectedCategoryBrushKey);

            if (active == CategoryNavPlugins)
                RefreshPluginSettings();
        }
    }

    // ===== 設定読み込み（開いた時点の値を読み直して表示するだけ。リアルタイム同期は行わない） =====

    private void LoadSettings()
    {
        var settings = _settingsService.Settings;

        InitApiKeySlotComboBox();
        InitNotificationSoundSetComboBox();
        _actualApiKey  = settings.ApiKey;
        ApiKeyBox.Text = _actualApiKey;
        UpdateApiKeyState(!string.IsNullOrEmpty(_actualApiKey));

        _loadingSettings = true;
        var windowColorOptions = BuildWindowColorOptions();
        WindowColorComboBox.ItemsSource  = windowColorOptions;
        WindowColorComboBox.SelectedItem = windowColorOptions.FirstOrDefault(o => o.Theme == settings.Theme);
        BuildAccentColorSwatches();
        NoCategoryModeToggle.IsChecked          = settings.NoCategoryMode;
        NotificationToggle.IsChecked            = settings.ShowDesktopNotification;
        NotificationSoundToggle.IsChecked       = settings.NotificationSound;
        FlashTaskbarToggle.IsChecked            = settings.FlashTaskbar;
        TrayToggle.IsChecked                    = settings.MinimizeToTray;
        StartupToggle.IsChecked                 = settings.StartWithWindows;
        // 通知スタイル（_loadingSettings内で設定しないとSelectionChangedで上書きされる）
        foreach (ComboBoxItem item in ToastStyleComboBox.Items)
            if (item.Tag?.ToString() == settings.ToastStyle.ToString())
            { ToastStyleComboBox.SelectedItem = item; break; }
        if (ToastStyleComboBox.SelectedItem == null) ToastStyleComboBox.SelectedIndex = 0;
        SetControlEnabled(ToastStyleComboBox, settings.ShowDesktopNotification);
        // 通知方法（通知スタイルと同じく、デスクトップ通知OFFのときは無効表示）
        foreach (ComboBoxItem item in NotificationDisplayModeComboBox.Items)
            if (item.Tag?.ToString() == settings.NotificationDisplayMode.ToString())
            { NotificationDisplayModeComboBox.SelectedItem = item; break; }
        if (NotificationDisplayModeComboBox.SelectedItem == null)
        {
            // 保存値に一致する選択肢がなければ、既定値（AppSettings の初期値）の選択肢を選ぶ
            var defaultDisplayModeTag = new AppSettings().NotificationDisplayMode.ToString();
            NotificationDisplayModeComboBox.SelectedItem = NotificationDisplayModeComboBox.Items
                .Cast<ComboBoxItem>()
                .FirstOrDefault(option => option.Tag?.ToString() == defaultDisplayModeTag);
        }
        SetControlEnabled(NotificationDisplayModeComboBox, settings.ShowDesktopNotification);
        SetControlEnabled(NotificationSoundSetComboBox, settings.NotificationSound);
        _loadingSettings = false;

        _loadingSettings = true;
        var items = IntervalComboBox.Items.Cast<ComboBoxItem>().ToList();
        IntervalComboBox.SelectedItem = items.FirstOrDefault(
            i => i.Tag?.ToString() == settings.CheckIntervalMinutes.ToString()) ?? items[1];
        _loadingSettings = false;

        _loadingSettings = true;
        var scaleItems = WindowScaleComboBox.Items.Cast<ComboBoxItem>().ToList();
        WindowScaleComboBox.SelectedItem = scaleItems.FirstOrDefault(
            i => i.Tag?.ToString() == settings.WindowScalePercent.ToString()) ?? scaleItems[2];
        _loadingSettings = false;

        UpdateIntervalAvailability();

        _loadingSettings = true;
        AutoCleanLogsToggle.IsChecked = settings.AutoCleanLogs;
        TraceLogToggle.IsChecked      = settings.TraceLogEnabled;
        var retItems = LogRetentionComboBox.Items.Cast<ComboBoxItem>().ToList();
        LogRetentionComboBox.SelectedItem =
            retItems.FirstOrDefault(i => i.Tag?.ToString() == settings.LogRetentionDays.ToString())
            ?? retItems[2];
        _loadingSettings = false;
        RefreshLogStats();

        AboutVersionText.Text = $"v{AppConstants.AppVersion}";
        AboutGeminiApiText.Text = $"Gemini API({AppConstants.GeminiModelName})使用";

        if (Owner is MainWindow mainWindow && mainWindow.UpdateAvailableBtn.Visibility == Visibility.Visible)
            CheckForUpdateBtn.IsEnabled = false;
    }

    // 設定画面の ON／OFF スイッチ1件分の共通処理。読み込み中は何もしない。
    // 設定へ反映し、未保存の印とログを記録したあと、必要なら続きの処理を実行する。
    private void ApplyToggleSetting(System.Windows.Controls.CheckBox toggle, Action<AppSettings, bool> assign, LogMsg logMessage, Action<bool>? afterApplied = null)
    {
        if (_loadingSettings) return;
        var enabled = toggle.IsChecked == true;
        SettingsChangeService.Apply(_settingsService, settings => assign(settings, enabled), logMessage, AppLogger.OnOffText(enabled));
        afterApplied?.Invoke(enabled);
    }

    // 操作の有効・無効に合わせて、薄さも切り替える。
    private static void SetControlEnabled(UIElement control, bool isEnabled)
    {
        control.IsEnabled = isEnabled;
        control.Opacity   = isEnabled ? 1.0 : AppConstants.DisabledControlOpacity;
    }

    private void NoCategoryModeToggle_Changed(object sender, RoutedEventArgs eventArgs)
        => ApplyToggleSetting(NoCategoryModeToggle, (settings, enabled) => settings.NoCategoryMode = enabled, LogMsg.SettingNoCategoryMode);

    private void NotificationToggle_Changed(object sender, RoutedEventArgs eventArgs)
        => ApplyToggleSetting(NotificationToggle, (settings, enabled) => settings.ShowDesktopNotification = enabled, LogMsg.SettingDesktopNotification,
            enabled =>
            {
                SetControlEnabled(ToastStyleComboBox, enabled);
                SetControlEnabled(NotificationDisplayModeComboBox, enabled);
            });

    private void ToastStyleComboBox_Changed(object sender, SelectionChangedEventArgs eventArgs)
    {
        if (_loadingSettings) return;
        if (ToastStyleComboBox.SelectedItem is not ComboBoxItem item) return;
        if (Enum.TryParse<YTNotifier.Models.ToastStyle>(item.Tag?.ToString(), out var style))
        {
            SettingsChangeService.Apply(_settingsService, settings => settings.ToastStyle = style,
                LogMsg.SettingToastStyle, item.Content?.ToString() ?? style.ToString());
        }
    }

    private void NotificationDisplayModeComboBox_Changed(object sender, SelectionChangedEventArgs eventArgs)
    {
        if (_loadingSettings) return;
        if (NotificationDisplayModeComboBox.SelectedItem is not ComboBoxItem item) return;
        if (Enum.TryParse<NotificationDisplayMode>(item.Tag?.ToString(), out var displayMode))
        {
            SettingsChangeService.Apply(_settingsService, settings => settings.NotificationDisplayMode = displayMode,
                LogMsg.SettingNotificationDisplayMode, item.Content?.ToString() ?? displayMode.ToString());
        }
    }

    private void NotificationSoundToggle_Changed(object sender, RoutedEventArgs eventArgs)
        => ApplyToggleSetting(NotificationSoundToggle, (settings, enabled) => settings.NotificationSound = enabled, LogMsg.SettingNotificationSound,
            enabled => SetControlEnabled(NotificationSoundSetComboBox, enabled));

    private void FlashTaskbarToggle_Changed(object sender, RoutedEventArgs eventArgs)
        => ApplyToggleSetting(FlashTaskbarToggle, (settings, enabled) => settings.FlashTaskbar = enabled, LogMsg.SettingFlashTaskbar);

    private void TrayToggle_Changed(object sender, RoutedEventArgs eventArgs)
        => ApplyToggleSetting(TrayToggle, (settings, enabled) => settings.MinimizeToTray = enabled, LogMsg.SettingMinimizeToTray);

    private void StartupToggle_Changed(object sender, RoutedEventArgs eventArgs)
        => ApplyToggleSetting(StartupToggle, (settings, enabled) => settings.StartWithWindows = enabled, LogMsg.SettingStartWithWindows,
            enabled => StartupRegistrationService.SetEnabled(enabled));

    // ===== チェック間隔 =====
    private void IntervalComboBox_SelectionChanged(object sender, SelectionChangedEventArgs eventArgs)
    {
        if (_loadingSettings) return;
        if (IntervalComboBox.SelectedItem is not ComboBoxItem item) return;
        if (!int.TryParse(item.Tag?.ToString(), out var minutes)) return;

        var channels = _settingsService.Channels.GetChannelsSnapshot();
        var (safe, recommended) = ApiQuotaHelper.ValidateInterval(minutes, channels);
        if (!safe)
        {
            var recItem = IntervalComboBox.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Tag?.ToString() == recommended.ToString());
            if (recItem != null && recItem != item)
            {
                IntervalComboBox.SelectedItem = recItem;
                ConfirmDialog.Show(this, "API クォータ超過防止", $"チャンネル数 {channels.Count} 件では {minutes} 分間隔だと\n1日のAPIクォータ({ApiQuotaHelper.DailyLimit:N0}ユニット)を超過します。\n\n自動的に {recommended} 分間隔に調整しました。", "OK", showCancel: false);
                return;
            }
        }

        SettingsChangeService.ChangeCheckInterval(minutes, _settingsService, _monitorService, LogMsg.SettingCheckInterval);
        UpdateIntervalAvailability();
    }

    // ===== 拡大率 =====
    private void WindowScaleComboBox_SelectionChanged(object sender, SelectionChangedEventArgs eventArgs)
    {
        if (_loadingSettings) return;
        if (WindowScaleComboBox.SelectedItem is not ComboBoxItem item) return;
        if (!int.TryParse(item.Tag?.ToString(), out var percent)) return;

        SettingsChangeService.Apply(_settingsService, settings => settings.WindowScalePercent = percent, LogMsg.SettingWindowScale, percent);
    }

    // ===== 通知テスト =====
    private void TestNotification_Click(object sender, RoutedEventArgs eventArgs)
    {
        try   { _monitorService.SendTestNotification(); }
        catch (Exception ex) { AppLogger.Log(LogMsg.TestNotifyFailed, null, ex.Message); }
    }

    // ===== 通知音セット選択 =====

    private const string DefaultSoundSetLabel = "デフォルト";

    private void InitNotificationSoundSetComboBox()
    {
        _loadingSettings = true;
        NotificationSoundSetComboBox.Items.Clear();
        NotificationSoundSetComboBox.Items.Add(DefaultSoundSetLabel);
        foreach (var setName in NotificationService.GetAvailableSoundSets())
            NotificationSoundSetComboBox.Items.Add(setName);

        var current = _settingsService.Settings.NotificationSoundSet;
        var target = string.IsNullOrEmpty(current) || !NotificationSoundSetComboBox.Items.Contains(current)
            ? DefaultSoundSetLabel
            : current;
        NotificationSoundSetComboBox.SelectedItem = target;
        _loadingSettings = false;
    }

    private void NotificationSoundSetComboBox_Changed(object sender, SelectionChangedEventArgs eventArgs)
    {
        if (_loadingSettings) return;
        var selected = NotificationSoundSetComboBox.SelectedItem as string ?? DefaultSoundSetLabel;
        var value = selected == DefaultSoundSetLabel ? string.Empty : selected;
        SettingsChangeService.Apply(_settingsService, settings => settings.NotificationSoundSet = value, LogMsg.SettingNotificationSoundSet, selected);
    }

    // ===== チェック間隔の選択肢の有効・無効 =====

    private void UpdateIntervalAvailability()
    {
        try
        {
            var channels = _settingsService.Channels.GetChannelsSnapshot();
            UpdateIntervalComboBoxItems(channels, channels.Count);
        }
        catch (Exception ex) { AppLogger.Log(LogMsg.UiUpdateFailed, null, nameof(UpdateIntervalAvailability), ex.Message); }
    }

    private void UpdateIntervalComboBoxItems(List<ChannelInfo> channels, int channelCount)
    {
        if (IntervalComboBox == null) return;
        foreach (System.Windows.Controls.ComboBoxItem item in IntervalComboBox.Items)
        {
            if (item.Tag is string tagStr && int.TryParse(tagStr, out int mins))
            {
                var cost = ApiQuotaHelper.EstimateTotalDailyUnits(mins, channels);
                var over = cost > ApiQuotaHelper.DailyLimit;
                item.IsEnabled = !over;
                item.ToolTip   = over ? $"クォータ超過({cost:N0} / {ApiQuotaHelper.DailyLimit:N0} ユニット/日)" : $"{cost:N0} ユニット/日";
                item.Opacity   = over ? 0.4 : 1.0;
            }
        }

        // 現在の選択がクォータ超過なら最小有効間隔へ自動調整
        if (IntervalComboBox.SelectedItem is System.Windows.Controls.ComboBoxItem currentItem && !currentItem.IsEnabled)
        {
            var firstEnabled = IntervalComboBox.Items.OfType<System.Windows.Controls.ComboBoxItem>()
                .FirstOrDefault(i => i.IsEnabled && i.Tag is string t && int.TryParse(t, out _));
            if (firstEnabled != null && int.TryParse(firstEnabled.Tag?.ToString(), out var newMins))
            {
                _loadingSettings = true;
                IntervalComboBox.SelectedItem = firstEnabled;
                _loadingSettings = false;
                SettingsChangeService.ChangeCheckInterval(newMins, _settingsService, _monitorService, LogMsg.QuotaAutoIntervalAdjusted);
            }
        }
    }
}
