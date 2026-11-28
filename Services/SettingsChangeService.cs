using YTNotifier.Models;

namespace YTNotifier.Services;

/// <summary>
/// 画面からの設定変更（値の変更・保存・監視への反映・記録）を受け持つ。
/// 画面側は入力値の読み取り・確認ダイアログ・画面への反映だけを行う。
/// </summary>
internal static class SettingsChangeService
{
    /// <summary>設定値を変更し、後でまとめて保存する印を付け、変更を記録する</summary>
    public static void Apply(SettingsService settingsService, Action<AppSettings> assign, LogMsg logMessage, params object[] logArgs)
    {
        assign(settingsService.Settings);
        settingsService.MarkDirty();
        AppLogger.Log(logMessage, null, logArgs);
    }

    /// <summary>
    /// 画面の状態として持つ設定値（コンパクト表示・サイドバーの折りたたみなど）を変更する。記録は残さない。
    /// markDirty が true のときだけ、後でまとめて保存する印を付ける
    /// </summary>
    public static void ApplyUiState(SettingsService settingsService, Action<AppSettings> assign, bool markDirty)
    {
        assign(settingsService.Settings);
        if (markDirty) settingsService.MarkDirty();
    }

    /// <summary>監視間隔を変更してすぐ保存し、通常監視のチャンネルの次回チェック時刻と監視のタイマーへ反映する</summary>
    /// <param name="keepNextCheckOf">次回チェック時刻を変更前のまま残すチャンネル（追加・保存した直後のチャンネルなど）。不要なら null</param>
    public static void ChangeCheckInterval(int minutes, SettingsService settingsService, MonitorService monitorService, LogMsg logMessage, ChannelInfo? keepNextCheckOf = null)
    {
        settingsService.Settings.CheckIntervalMinutes = minutes;
        settingsService.SaveSettings();

        // 追加・保存した直後のチャンネルは次の巡回でチェックするため、新しい間隔の分だけ先へ延ばさないよう時刻を戻す
        var keptNextCheckAt = keepNextCheckOf?.State.NextCheckAt;
        monitorService.ResetNormalChannels(minutes);
        if (keepNextCheckOf != null && keptNextCheckAt.HasValue)
        {
            keepNextCheckOf.State.NextCheckAt = keptNextCheckAt.Value;
        }
        monitorService.RestartWithNewInterval();

        AppLogger.Log(logMessage, null, minutes);
    }

    /// <summary>YouTube APIキーを設定に入れ、暗号化ファイルへ保存し、設定をすぐ保存する</summary>
    public static void SaveApiKey(string key, SettingsService settingsService)
    {
        settingsService.Settings.ApiKey = key;
        ApiKeyService.Save(settingsService.ConfDir, key);
        settingsService.SaveSettings();
    }

    /// <summary>バックアップの取り込み後に、「トレースログの取得」を取り込み前の値へ戻してすぐ保存する</summary>
    public static void RestoreTraceLogSetting(bool enabled, SettingsService settingsService)
    {
        settingsService.Settings.TraceLogEnabled = enabled;
        settingsService.SaveSettings();
    }
}
