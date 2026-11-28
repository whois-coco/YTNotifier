using YTNotifier.Models;

namespace YTNotifier.Services;

/// <summary>
/// チャンネルの休眠リストと監視リストの間の移動を受け持つ。
/// 画面側はこのサービスの呼び出しと一覧の更新・空カテゴリの確認だけを行う。
/// </summary>
internal static class ChannelDormancyService
{
    /// <summary>チャンネルを休眠へ移す。監視状態を消去して保存し、ログを出す。移動前のカテゴリIDを返す</summary>
    public static string? MoveToDormant(ChannelInfo channel, SettingsService settingsService)
    {
        var oldCategoryId = channel.CategoryId;
        if (!string.IsNullOrEmpty(channel.CategoryId))
        {
            var monitorCategory = settingsService.Channels.Categories
                .FirstOrDefault(c => c.CategoryId == channel.CategoryId);
            if (monitorCategory != null)
                channel.CategoryId = settingsService.Channels.EnsureDormantCategory(monitorCategory.CategoryId, monitorCategory.CategoryName);
        }
        channel.IsDormant = true;

        // 休眠中は一切のチェックを許容しない（015修正）：通知種別トグル・時間指定スロットを強制OFF
        channel.NotifyVideo = false;
        channel.NotifyShort = false;
        channel.NotifyLive  = false;
        foreach (var slot in channel.FocusSlots) slot.IsEnabled = false;

        // 休眠移動時、これまでの動画チェック情報を全て破棄する（015修正）
        channel.State.LastCheckedVideoId          = string.Empty;
        channel.State.LastCheckedVideoPublishedAt = null;
        MonitorStateStore.RunUnderPendingListLock(() =>
        {
            channel.State.PendingLives.Clear();
            channel.State.PendingPremieres.Clear();
            channel.State.ActiveLives.Clear();
            channel.State.ActivePremieres.Clear();
        });
        channel.State.LastLiveNotifiedId          = string.Empty;
        channel.State.LastPremiereNotifiedId      = string.Empty;
        channel.State.LastLiveId                  = string.Empty;
        channel.State.LastPremiereId              = string.Empty;
        channel.State.NextLiveCheckAt             = null;
        channel.State.LiveGraceRemaining          = 0;
        channel.State.NextPremiereCheckAt         = null;
        channel.State.LastVideoTitle              = string.Empty;
        channel.State.LastVideoNotifiedAt         = null;
        channel.State.LastShortNotifiedId         = string.Empty;
        channel.State.LastShortTitle              = string.Empty;
        channel.State.LastShortNotifiedAt         = null;
        channel.State.LastLiveNotifiedTitle       = string.Empty;
        channel.State.LastLiveNotifiedAt          = null;
        channel.State.LastPremiereNotifiedTitle   = string.Empty;
        channel.State.LastPremiereNotifiedAt      = null;
        channel.State.LatestTitle                 = null;
        channel.State.LatestKind                  = null;
        channel.State.LatestVideoId               = null;
        channel.State.LatestDuration              = null;
        channel.State.LatestThumbnailUrl          = null;
        channel.State.LatestPublishedAt           = null;
        channel.State.RecentUploads.Clear();
        channel.State.VideoKindCache.Clear();
        channel.State.LatestVideoDeleted          = false;
        channel.State.NoVideosFound               = false;
        channel.HasUnread                         = false;

        settingsService.Channels.MoveChannelToCategoryEnd(channel);
        settingsService.Channels.UpdateChannel(channel);
        AppLogger.Log(LogMsg.MovedToDormant, null, channel.ChannelName);
        return oldCategoryId;
    }

    /// <summary>休眠中のチャンネルを監視へ戻して保存し、ログを出す。移動前のカテゴリIDを返す</summary>
    public static string? MoveToActive(ChannelInfo channel, SettingsService settingsService)
    {
        var oldCategoryId = channel.CategoryId;
        if (!string.IsNullOrEmpty(channel.CategoryId))
        {
            var dormantCategory = settingsService.Channels.DormantCategories
                .FirstOrDefault(c => c.CategoryId == channel.CategoryId);
            if (dormantCategory != null)
                channel.CategoryId = settingsService.Channels.EnsureCategory(dormantCategory.CategoryId, dormantCategory.CategoryName);
        }
        channel.IsDormant   = false;
        channel.NotifyVideo = false;
        channel.NotifyShort = false;
        channel.NotifyLive  = false;
        foreach (var slot in channel.FocusSlots) slot.IsEnabled = false;

        settingsService.Channels.MoveChannelToCategoryEnd(channel);
        settingsService.Channels.UpdateChannel(channel);
        AppLogger.Log(LogMsg.MovedToActive, null, channel.ChannelName);
        return oldCategoryId;
    }
}
