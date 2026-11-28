using System.Windows;
using System.Windows.Controls;
using YTNotifier.Constants;
using YTNotifier.Services;

namespace YTNotifier.Views;

// 部分クラス: バックアップ / インポート
public partial class SettingsWindow : Window
{
    private const string BackupFileFilterSave = "YTNotifierバックアップ (*.ytbk)|*.ytbk";
    private const string BackupFilePrefix     = "YTNotifier_";

    /// <summary>取り込み前に巡回処理の終了を待ちきれなかった場合の表示文言</summary>
    private const string ImportAbortedCheckBusyMessage = "巡回処理の終了を待てなかったため、インポートを中止しました。しばらくしてから再度お試しください。";

    /// <summary>エラー表示に使うブラシのキー</summary>
    private const string ErrorBrushKey = "ErrorBrush";

    private void ExportBackup_Click(object sender, RoutedEventArgs eventArgs)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "バックアップの保存先を選択",
            Filter = BackupFileFilterSave,
            FileName = $"{BackupFilePrefix}{DateTime.Now:yyyyMMdd}.ytbk",
            DefaultExt = ".ytbk",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            var path = _settingsService.Backup.ExportBackup(dlg.FileName, includeState: true);
            BackupStatusText.Text = $"✅ エクスポート完了: {System.IO.Path.GetFileName(path)}";
            MainWindow.SetDynamicBrush(BackupStatusText, TextBlock.ForegroundProperty, "SuccessBrush");
            AppLogger.Log(LogMsg.SettingBackupExported, null, System.IO.Path.GetFileName(path));
        }
        catch (Exception ex)
        {
            BackupStatusText.Text = $"❌ エラー: {ex.Message}";
            MainWindow.SetDynamicBrush(BackupStatusText, TextBlock.ForegroundProperty, "ErrorBrush");
        }
    }

    private async void ImportBackup_Click(object sender, RoutedEventArgs eventArgs)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "復元するバックアップファイルを選択",
            Filter = AppConstants.BackupFileFilter,
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
        };
        if (dlg.ShowDialog() != true) return;

        if (ConfirmDialog.Show(this, "復元の確認", "現在の設定がバックアップで上書きされます。\n続行しますか？", "上書きする") != true) return;

        // 巡回中の古いデータで取り込み内容が上書きされないよう、取り込み中は監視を止める
        var wasMonitorRunning = _monitorService.IsRunning;
        if (wasMonitorRunning) _monitorService.Stop();
        try
        {
            if (!await _monitorService.WaitForCheckIdleAsync())
            {
                BackupStatusText.Text = ImportAbortedCheckBusyMessage;
                MainWindow.SetDynamicBrush(BackupStatusText, TextBlock.ForegroundProperty, ErrorBrushKey);
                return;
            }

            var currentTraceLogEnabled = _settingsService.Settings.TraceLogEnabled;
            var (success, message) = _settingsService.Backup.ImportBackup(dlg.FileName);
            BackupStatusText.Text = success ? $"✅ {message}" : $"❌ {message}";
            MainWindow.SetDynamicBrush(BackupStatusText, TextBlock.ForegroundProperty, success ? "SuccessBrush" : "ErrorBrush");
            if (success)
            {
                SettingsChangeService.RestoreTraceLogSetting(currentTraceLogEnabled, _settingsService);
                AppLogger.Log(LogMsg.SettingBackupImported, null, System.IO.Path.GetFileName(dlg.FileName));
                LoadSettings();
                App.ApplyTheme(_settingsService.Settings.Theme, _settingsService.Settings.AccentColorOverride);
            }
        }
        finally
        {
            // 取り込みの成否・中止にかかわらず、止める前に動いていた場合は再開する
            if (wasMonitorRunning) _monitorService.Start();
        }
    }
}
