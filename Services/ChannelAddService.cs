using YTNotifier.Models;

namespace YTNotifier.Services;

/// <summary>
/// チャンネル追加（設定の反映・使用量の見込み計算・登録）を受け持つ。
/// 画面側は入力値の読み取り・確認ダイアログ・追加後の画面制御だけを行う。
/// </summary>
internal static class ChannelAddService
{
    /// <summary>追加画面の設定をチャンネルへ反映する</summary>
    public static void ApplySettings(ChannelInfo channel, ChannelAddSettings settings)
    {
        // カテゴリ設定（未選択または未設定 → null）
        channel.CategoryId = settings.CategoryId;

        // チェック対象設定
        if (settings.IsDormant)
        {
            channel.NotifyVideo = false;
            channel.NotifyShort = false;
            channel.NotifyLive  = false;
        }
        else
        {
            channel.NotifyVideo = settings.NotifyVideo;
            channel.NotifyShort = settings.NotifyShort;
            channel.NotifyLive  = settings.NotifyLive;
        }

        // スロット設定を適用（Expander 開閉にかかわらず常に設定）
        if (settings.FocusSlots != null)
        {
            channel.MonitorMode = MonitorMode.Focus;
            channel.FocusSlots  = settings.FocusSlots;
            if (settings.IsDormant)
            {
                foreach (var slot in channel.FocusSlots) slot.IsEnabled = false;
            }
            else
            {
                // スロットの IsEnabled を種別（NotifyKind）ごとのチェック対象フラグと同期
                foreach (var kindSlot in channel.FocusSlots)
                {
                    kindSlot.IsEnabled = kindSlot.NotifyKind switch
                    {
                        VideoKind.Short => channel.NotifyShort,
                        VideoKind.Live  => channel.NotifyLive,
                        _               => channel.NotifyVideo
                    };
                }
            }
        }
    }

    /// <summary>このチャンネルを追加した場合の使用量の見込みを求める</summary>
    public static ChannelAddQuotaEstimate EstimateQuotaAfterAdd(ChannelInfo channel, SettingsService settingsService)
    {
        var currentInterval = settingsService.Settings.CheckIntervalMinutes;
        var allChannels     = settingsService.Channels.GetChannelsSnapshot();
        allChannels.Add(channel);

        var daily             = ApiQuotaHelper.EstimateTotalDailyUnits(currentInterval, allChannels);
        var quotaWarningLevel = ApiQuotaHelper.EvaluateQuotaWarning(daily);

        var recommendedInterval = currentInterval;
        if (quotaWarningLevel == QuotaWarningLevel.Exceeded)
        {
            (_, recommendedInterval) = ApiQuotaHelper.ValidateInterval(currentInterval, allChannels);
        }

        return new ChannelAddQuotaEstimate
        {
            DailyUnits                 = daily,
            Percent                    = ApiQuotaHelper.ToDailyLimitPercent(daily),
            WarningLevel               = quotaWarningLevel,
            RecommendedIntervalMinutes = recommendedInterval,
        };
    }

    /// <summary>チャンネルを登録する。adjustInterval が true なら登録後に監視間隔を調整する</summary>
    public static async Task AddAsync(ChannelInfo channel, bool isDormant, bool adjustInterval, IYouTubeApiClient youtubeClient, SettingsService settingsService, MonitorService monitorService)
    {
        if (isDormant) channel.IsDormant = true;

        // UploadsPlaylistIdをAPIから取得（トピックチャンネル対応）
        try
        {
            var uploadsPlaylistId = await youtubeClient.GetUploadsPlaylistIdAsync(channel.ChannelId);
            if (!string.IsNullOrEmpty(uploadsPlaylistId))
                channel.State.UploadsPlaylistId = uploadsPlaylistId;
        }
        catch { /* 取得失敗時はUC→UU変換でフォールバック */ }

        settingsService.Channels.AddChannel(channel);
        AppLogger.Log(LogMsg.ChannelAdded, channel.ChannelName);

        if (adjustInterval) QuotaIntervalService.AdjustIntervalIfOverLimit(channel, settingsService, monitorService);
    }
}
