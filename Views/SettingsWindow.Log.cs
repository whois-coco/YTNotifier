using System.Windows;
using System.Windows.Controls;
using YTNotifier.Constants;
using YTNotifier.Services;

namespace YTNotifier.Views;

// 部分クラス: ログ
public partial class SettingsWindow : Window
{
    /// <summary>ログ保存期間の「無制限」の記録・表示用の文字</summary>
    private const string UnlimitedLogRetentionLabel = "無制限";

    private void ShowActivityLog_Click(object sender, RoutedEventArgs eventArgs)
    {
        AppLogger.Log(LogMsg.ActivityLogWindowOpened);
        var win = new ActivityLogWindow(_loggerService, _settingsService) { Owner = this };
        win.Show();
    }

    private void RefreshLogStats()
    {
        var (count, bytes, oldest, newest) = _loggerService.GetLogStats();
        if (count == 0) { LogStatsText.Text = "ログファイルはありません"; return; }
        var sizeMegabytes = bytes / 1024.0 / 1024.0;
        var sizeStr = sizeMegabytes >= 1 ? $"{sizeMegabytes:F1} MB" : $"{bytes / 1024.0:F0} KB";
        LogStatsText.Text = $"ファイル数: {count} 件  合計サイズ: {sizeStr}\n最古: {oldest:yyyy/MM/dd}  最新: {newest:yyyy/MM/dd}";
    }

    private void TraceLogToggle_Changed(object sender, RoutedEventArgs eventArgs)
        => ApplyToggleSetting(TraceLogToggle, (settings, enabled) => settings.TraceLogEnabled = enabled, LogMsg.SettingTraceLogEnabled);

    private void AutoCleanLogsToggle_Changed(object sender, RoutedEventArgs eventArgs)
        => ApplyToggleSetting(AutoCleanLogsToggle, (settings, enabled) => settings.AutoCleanLogs = enabled, LogMsg.SettingAutoCleanLogs);

    private void LogRetentionComboBox_Changed(object sender, SelectionChangedEventArgs eventArgs)
    {
        if (_loadingSettings) return;
        if (LogRetentionComboBox.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out var days))
        {
            SettingsChangeService.Apply(_settingsService, settings => settings.LogRetentionDays = days,
                LogMsg.SettingLogRetention, days == AppConstants.LogRetentionUnlimitedDays ? UnlimitedLogRetentionLabel : days.ToString());
        }
    }

    private void CleanLogsNow_Click(object sender, RoutedEventArgs eventArgs)
    {
        var days = _settingsService.Settings.LogRetentionDays;
        if (days == AppConstants.LogRetentionUnlimitedDays) { LogCleanResultText.Text = $"保存期間が「{UnlimitedLogRetentionLabel}」のため削除しません"; return; }
        var (deleted, freed) = _loggerService.CleanOldLogs(days);
        var freedMegabytes = freed / 1024.0 / 1024.0;
        var sizeStr = freedMegabytes >= 1 ? $"{freedMegabytes:F1} MB" : $"{freed / 1024.0:F0} KB";
        LogCleanResultText.Text = deleted > 0 ? $"✅ {deleted} 件削除({sizeStr} 解放)" : "削除対象のログファイルはありませんでした";
        AppLogger.Log(LogMsg.LogManualDeleted, null, deleted, sizeStr);
        RefreshLogStats();
    }
}
