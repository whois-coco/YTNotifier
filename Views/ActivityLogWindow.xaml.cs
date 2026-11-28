using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using YTNotifier.Constants;
using YTNotifier.Models;
using YTNotifier.Services;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace YTNotifier.Views;

public partial class ActivityLogWindow : Window
{
    private const string WindowsExplorer = "explorer.exe";
    private const string DefaultLogFilterTag = "Info";

    private System.Collections.Specialized.NotifyCollectionChangedEventHandler? _handler;
    private ICollectionView? _logView;

    private readonly LoggerService   _loggerService;
    private readonly SettingsService _settingsService;

    public ActivityLogWindow(LoggerService loggerService, SettingsService settingsService)
    {
        _loggerService   = loggerService;
        _settingsService = settingsService;
        InitializeComponent();
        WindowScaleService.ApplyToNewWindow(this);
        Loaded  += OnLoaded;
        Closed  += OnClosed;
    }

    private void ScrollToBottom()
    {
        if (LogList.Items.Count > 0)
            LogList.ScrollIntoView(LogList.Items[LogList.Items.Count - 1]);
    }

    private void OnLoaded(object sender, RoutedEventArgs eventArgs)
    {
        WindowCornerHelper.Apply(this);

        _logView = CollectionViewSource.GetDefaultView(_loggerService.TodayEntries);
        LogList.ItemsSource = _logView;
        LogFilterComboBox.SelectedIndex = 0;   // "情報"。SelectionChangedでApplyLogFilterが呼ばれる

        _handler = (_, _) =>
            Dispatcher.BeginInvoke(ScrollToBottom,
                System.Windows.Threading.DispatcherPriority.Background);
        _loggerService.TodayEntries.CollectionChanged += _handler;

        Dispatcher.BeginInvoke(ScrollToBottom,
            System.Windows.Threading.DispatcherPriority.Background);
    }

    private void OnClosed(object? sender, EventArgs eventArgs)
    {
        if (_handler != null)
            _loggerService.TodayEntries.CollectionChanged -= _handler;
    }

    private void LogFilterComboBox_Changed(object sender, SelectionChangedEventArgs eventArgs)
    {
        if (LogFilterComboBox.SelectedItem is ComboBoxItem item)
            ApplyLogFilter(item.Tag?.ToString() ?? DefaultLogFilterTag);
    }

    private void ApplyLogFilter(string tag)
    {
        if (_logView == null) return;
        _logView.Filter = obj => obj is LogEntry entry && IsVisibleForFilter(entry.Level, tag);
        _logView.Refresh();
    }

    private static bool IsVisibleForFilter(LogLevel level, string tag)
    {
        return tag switch
        {
            "Warning" => level is LogLevel.Warning or LogLevel.Error,
            "Error"   => level == LogLevel.Error,
            _         => level is LogLevel.System or LogLevel.Info or LogLevel.Warning or LogLevel.Error
        };
    }

    private void SaveLogToFile_Click(object sender, RoutedEventArgs eventArgs)
    {
        var count = _loggerService.SaveTodayLogToFile();
        AppLogger.Log(LogMsg.ActivityLogSavedToFile, null, count);
    }

    private void ClearLog_Click(object sender, RoutedEventArgs eventArgs)
    {
        _loggerService.ClearTodayLog();
        AppLogger.Log(LogMsg.ActivityLogCleared);
    }

    private void OpenLogFolder_Click(object sender, RoutedEventArgs eventArgs)
    {
        AppLogger.Log(LogMsg.LogFolderOpened);
        var dir = Path.Combine(_settingsService.AppDataDir, AppConstants.DirLogs);
        Directory.CreateDirectory(dir);
        using var explorerProcess = Process.Start(new ProcessStartInfo(WindowsExplorer, dir) { UseShellExecute = true });
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs eventArgs)
        => WindowTitleBarHelper.CaptionDragOnPress(this, eventArgs);

    private void TitleBar_Close(object sender, RoutedEventArgs eventArgs)
        => Close();

    private void ActivityLogWindow_KeyDown(object sender, KeyEventArgs eventArgs)
    {
        if (eventArgs.Key == Key.Escape) Close();
    }
}
