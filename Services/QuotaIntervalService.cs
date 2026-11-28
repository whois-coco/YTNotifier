namespace YTNotifier.Services;

/// <summary>
/// API使用量の見込みに応じた監視間隔の自動調整を受け持つ。
/// </summary>
internal static class QuotaIntervalService
{
    /// <summary>現在の監視間隔が1日の上限を超える場合、推奨間隔へ変更して保存し、監視へ反映する。変更対象のチャンネルは次回チェック時刻を維持する。変更したら true</summary>
    public static bool AdjustIntervalIfOverLimit(ChannelInfo changedChannel, SettingsService settingsService, MonitorService monitorService)
    {
        var settings        = settingsService.Settings;
        var channels        = settingsService.Channels.GetChannelsSnapshot();
        if (channels.Count == 0) return false;

        var (safe, recommended) = ApiQuotaHelper.ValidateInterval(settings.CheckIntervalMinutes, channels);
        if (safe || settings.CheckIntervalMinutes == recommended) return false;

        // 設定画面で監視間隔を変更したときと同じ流れで保存し、次回チェック時刻とタイマーへ反映する
        // 追加・保存した直後のチャンネルは次の巡回でチェックするため、次回チェック時刻を維持する
        SettingsChangeService.ChangeCheckInterval(recommended, settingsService, monitorService, LogMsg.QuotaRiskAdjusted, keepNextCheckOf: changedChannel);
        return true;
    }
}
