namespace YTNotifier.Services;

/// <summary>Windows 起動時の自動起動の登録・解除（現在の利用者のレジストリの Run キー）を行う。</summary>
internal static class StartupRegistrationService
{
    /// <summary>自動起動の登録先のレジストリのキーのパス（現在の利用者の配下）</summary>
    private const string RunRegistryKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";

    private const string StartupRegistryKey = "YTNotifier";

    /// <summary>enable が true なら自動起動を登録し、false なら登録を外す。失敗時は記録だけ残す。</summary>
    public static void SetEnabled(bool enable)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunRegistryKeyPath, true);
            if (key == null) return;
            var exe = Environment.ProcessPath ?? GetMainModulePath();
            if (enable) key.SetValue(StartupRegistryKey, $"\"{exe}\"");
            else        key.DeleteValue(StartupRegistryKey, false);
        }
        catch (Exception ex) { AppLogger.Log(LogMsg.StartupRegistrationFailed, null, ex.Message); }
    }

    /// <summary>Environment.ProcessPath が取れない場合の予備。実行中プロセスの本体ファイルのパスを返す。</summary>
    private static string GetMainModulePath()
    {
        using var currentProcess = System.Diagnostics.Process.GetCurrentProcess();
        return currentProcess.MainModule?.FileName ?? string.Empty;
    }
}
