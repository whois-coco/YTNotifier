using YTNotifier.Constants;
using YTNotifier.Models;

namespace YTNotifier.Services;

/// <summary>
/// チャンネル詳細画面の設定編集（開いた時点の控え・種別ごとのスロット組み立て・取り消し・保存・変更ログ）を受け持つ。
/// 画面側は入力値の読み取り・確認ダイアログ・閉じる処理・メイン画面への更新依頼だけを行う。
/// </summary>
internal static class ChannelSettingsEditService
{
    /// <summary>種別ごとのスロット一覧における動画の位置（AppConstants.KindSlotKinds の並び順）</summary>
    private const int VideoKindSlotIndex = 0;

    /// <summary>種別ごとのスロット一覧における Short の位置（AppConstants.KindSlotKinds の並び順）</summary>
    private const int ShortKindSlotIndex = 1;

    /// <summary>種別ごとのスロット一覧におけるライブの位置（AppConstants.KindSlotKinds の並び順）</summary>
    private const int LiveKindSlotIndex = 2;

    /// <summary>種別ごとのスロットのうち、種別の ON/OFF を代表する先頭スロットの位置</summary>
    private const int RepresentativeSlotIndex = 0;

    // ===== 時間指定スロットの説明文（変更ログ用） =====
    /// <summary>全曜日が指定されているときの表記</summary>
    private const string FocusDescAllDaysLabel = "全曜日";

    /// <summary>間隔が30秒のときの表記</summary>
    private const string FocusDescFastIntervalLabel = "30秒";

    /// <summary>間隔（分）の表記。{0}=分</summary>
    private const string FocusDescIntervalMinutesFormat = "{0}分";

    /// <summary>時間指定スロットの説明文。{0}=曜日 {1}=時 {2}=分 {3}=投稿確認（分） {4}=間隔の表記</summary>
    private const string FocusDescFormat = "時間指定 [{0}] {1:D2}:{2:D2}〜{3}分 / {4}間隔";

    /// <summary>曜日ビットマスクの1ビット目（日曜）</summary>
    private const int FocusDescDayBit = 1;

    // ===== upcoming（プレミア／ライブ）通知方法の変更ログ =====
    private const string UpcomingKindLabelPremiere = "プレミア";
    private const string UpcomingKindLabelLive     = "ライブ";

    /// <summary>チャンネル詳細画面を開いた時点の設定を控える（取り消し・変更ログの比較元）</summary>
    public static ChannelSettingsSnapshot CaptureSnapshot(ChannelInfo channel)
    {
        return new ChannelSettingsSnapshot
        {
            NotifyVideo                       = channel.NotifyVideo,
            NotifyShort                       = channel.NotifyShort,
            NotifyLive                        = channel.NotifyLive,
            PremiereUpcomingNotifyMode        = channel.PremiereUpcomingNotifyMode,
            PremiereUpcomingNotifyLeadMinutes = channel.PremiereUpcomingNotifyLeadMinutes,
            LiveUpcomingNotifyMode            = channel.LiveUpcomingNotifyMode,
            LiveUpcomingNotifyLeadMinutes     = channel.LiveUpcomingNotifyLeadMinutes,
            FocusSlots = channel.FocusSlots.Select(s => new FocusSlot
            {
                NotifyKind                 = s.NotifyKind,
                Days                       = s.Days,
                Hour                       = s.Hour,
                Minute                     = s.Minute,
                WindowMinutes              = s.WindowMinutes,
                IntervalMinutes            = s.IntervalMinutes,
                IsEnabled                  = s.IsEnabled,
                SlotMode                   = s.SlotMode,
                SlotNormalIntervalMinutes  = s.SlotNormalIntervalMinutes,
                SlotLowFreqIntervalMinutes = s.SlotLowFreqIntervalMinutes,
            }).ToList(),
        };
    }

    /// <summary>
    /// 種別（NotifyKind）ごとにスロットを集める。並び順は AppConstants.KindSlotKinds と同じ。
    /// 種別のスロットが1件もない場合はチャンネル本来のモードを引き継ぐ既定値を生成する。
    /// 各スロットの IsEnabled には、チャンネル一覧の種別ON/OFFを反映する（チャンネルが持つスロットそのものを書き換える。
    /// 取り消し時は控えで元に戻す）。
    /// </summary>
    public static List<List<FocusSlot>> BuildKindSlotGroups(ChannelInfo channel)
    {
        var kindSlotGroups = new List<List<FocusSlot>>();
        bool[] kindEnabled = { channel.NotifyVideo, channel.NotifyShort, channel.NotifyLive };
        for (int kindSlotIndex = 0; kindSlotIndex < AppConstants.KindSlotCount; kindSlotIndex++)
        {
            var tabKind   = AppConstants.KindSlotKinds[kindSlotIndex];
            var kindSlots = channel.FocusSlots.Where(s => s.NotifyKind == tabKind).ToList();
            if (kindSlots.Count == 0)
                kindSlots.Add(channel.CreateDefaultFocusSlot(tabKind));
            foreach (var kindSlot in kindSlots)
                kindSlot.IsEnabled = kindEnabled[kindSlotIndex]; //チャンネル一覧の種別ON/OFFを反映
            kindSlotGroups.Add(kindSlots);
        }
        return kindSlotGroups;
    }

    /// <summary>編集内容を取り消して実データを控えの値に戻し、保存・ログを行う（一覧更新の依頼は呼び出し元で行う）</summary>
    public static void RestoreSnapshot(ChannelInfo channel, ChannelSettingsSnapshot snapshot, SettingsService settingsService)
    {
        channel.NotifyVideo                       = snapshot.NotifyVideo;
        channel.NotifyShort                       = snapshot.NotifyShort;
        channel.NotifyLive                        = snapshot.NotifyLive;
        channel.PremiereUpcomingNotifyMode        = snapshot.PremiereUpcomingNotifyMode;
        channel.PremiereUpcomingNotifyLeadMinutes = snapshot.PremiereUpcomingNotifyLeadMinutes;
        channel.LiveUpcomingNotifyMode            = snapshot.LiveUpcomingNotifyMode;
        channel.LiveUpcomingNotifyLeadMinutes     = snapshot.LiveUpcomingNotifyLeadMinutes;
        channel.FocusSlots                        = snapshot.FocusSlots;
        settingsService.Channels.UpdateChannel(channel);
        AppLogger.Log(LogMsg.ChannelDetailCancelled, channel.ChannelName);
    }

    /// <summary>
    /// 編集結果をチャンネルへ反映して保存し、変更ログを出す。
    /// 変更ログの比較元は控え（snapshot）の値。クォータの警告と自動調整の依頼は呼び出し元で行う。
    /// </summary>
    public static void ApplyEdit(ChannelInfo channel, ChannelSettingsSnapshot snapshot, ChannelSettingsEdit edit, int globalIntervalMinutes, SettingsService settingsService)
    {
        channel.NotifyVideo                       = edit.KindSlots[VideoKindSlotIndex][RepresentativeSlotIndex].IsEnabled;
        channel.NotifyShort                       = edit.KindSlots[ShortKindSlotIndex][RepresentativeSlotIndex].IsEnabled;
        channel.NotifyLive                        = edit.KindSlots[LiveKindSlotIndex][RepresentativeSlotIndex].IsEnabled;
        channel.PremiereUpcomingNotifyMode        = edit.PremiereUpcomingNotifyMode;
        channel.PremiereUpcomingNotifyLeadMinutes = edit.PremiereUpcomingNotifyLeadMinutes;
        channel.LiveUpcomingNotifyMode            = edit.LiveUpcomingNotifyMode;
        channel.LiveUpcomingNotifyLeadMinutes     = edit.LiveUpcomingNotifyLeadMinutes;

        // 常にスロットベースで保存
        channel.MonitorMode = MonitorMode.Focus;
        channel.FocusSlots  = edit.KindSlots.SelectMany(kindSlots => kindSlots).ToList();

        // 後方互換: 先頭有効スロットのうちFocusモードのものを旧フィールドに反映
        var first = channel.FocusSlots
            .FirstOrDefault(s => s.IsEnabled && s.SlotMode == MonitorMode.Focus)
            ?? channel.FocusSlots.FirstOrDefault(s => s.IsEnabled);
        if (first != null && first.SlotMode == MonitorMode.Focus)
        {
            channel.FocusHour            = first.Hour;
            channel.FocusMinute          = first.Minute;
            channel.FocusWindowMinutes   = first.WindowMinutes;
            channel.FocusIntervalMinutes = first.IntervalMinutes;
            channel.FocusDays            = first.Days;
        }

        channel.State.NextCheckAt = DateTime.MinValue;
        settingsService.Channels.UpdateChannel(channel);
        AppLogger.Log(LogMsg.ChannelDetailSaved, null, channel.ChannelName);

        bool[] origEnabled = { snapshot.NotifyVideo, snapshot.NotifyShort, snapshot.NotifyLive };
        for (int kindSlotIndex = 0; kindSlotIndex < edit.KindSlots.Count; kindSlotIndex++)
        {
            var kindSlots          = edit.KindSlots[kindSlotIndex];
            var representativeSlot = kindSlots[RepresentativeSlotIndex];
            if (representativeSlot.IsEnabled != origEnabled[kindSlotIndex])
            {
                var statusLabel = representativeSlot.IsEnabled
                    ? $"{AppConstants.LogOnText} ({DescribeSlotInterval(representativeSlot, globalIntervalMinutes)})"
                    : AppConstants.LogOffText;
                AppLogger.Log(LogMsg.ChannelDetailEnabledChanged, channel.ChannelName,
                    channel.ChannelName, AppConstants.KindSlotLabels[kindSlotIndex], statusLabel);
            }
            if (!representativeSlot.IsEnabled) continue;
            foreach (var kindSlot in kindSlots)
            {
                var intervalDesc = DescribeSlotInterval(kindSlot, globalIntervalMinutes);
                AppLogger.Log(LogMsg.ChannelDetailSlotInterval, channel.ChannelName, AppConstants.KindSlotLabels[kindSlotIndex], intervalDesc);
            }
        }

        LogUpcomingChange(channel.ChannelName, UpcomingKindLabelPremiere,
            snapshot.PremiereUpcomingNotifyMode, snapshot.PremiereUpcomingNotifyLeadMinutes,
            channel.PremiereUpcomingNotifyMode, channel.PremiereUpcomingNotifyLeadMinutes);
        LogUpcomingChange(channel.ChannelName, UpcomingKindLabelLive,
            snapshot.LiveUpcomingNotifyMode, snapshot.LiveUpcomingNotifyLeadMinutes,
            channel.LiveUpcomingNotifyMode, channel.LiveUpcomingNotifyLeadMinutes);
    }

    // ===== ユーティリティ =====
    private static string DescribeSlotInterval(FocusSlot slot, int globalIntervalMinutes)
    {
        return slot.SlotMode switch
        {
            MonitorMode.LowFreq => $"低頻度 {slot.SlotLowFreqIntervalMinutes}分",
            MonitorMode.Focus   => BuildFocusDesc(slot),
            _ => slot.SlotNormalIntervalMinutes > 0
                ? $"通常 {slot.SlotNormalIntervalMinutes}分"
                : $"通常 {globalIntervalMinutes}分(グローバル)",
        };
    }

    private static string BuildFocusDesc(FocusSlot slot)
    {
        var daysStr = slot.Days == AppConstants.AllDaysMask
            ? FocusDescAllDaysLabel
            : string.Concat(AppConstants.WeekdayChars.Where((_, dayIndex) => (slot.Days & (FocusDescDayBit << dayIndex)) != 0));
        var intervalLabel = slot.IntervalMinutes == AppConstants.FocusSlotThirtySecondIntervalMinutes
            ? FocusDescFastIntervalLabel
            : string.Format(FocusDescIntervalMinutesFormat, slot.IntervalMinutes);
        return string.Format(FocusDescFormat, daysStr, slot.Hour, slot.Minute, slot.WindowMinutes, intervalLabel);
    }

    private static string UpcomingModeLabel(UpcomingNotifyMode mode) => mode switch
    {
        UpcomingNotifyMode.LiveStartOnly => "開始時のみ",
        UpcomingNotifyMode.Both          => "両方",
        _                                => "待機所のみ",
    };

    private static void LogUpcomingChange(string channelName, string kindLabel, UpcomingNotifyMode origMode, int origLead,
        UpcomingNotifyMode newMode, int newLead)
    {
        if (newMode != origMode)
            AppLogger.Log(LogMsg.ChannelDetailUpcomingModeChanged, channelName, kindLabel, UpcomingModeLabel(newMode));
        if (newLead != origLead)
            AppLogger.Log(LogMsg.ChannelDetailUpcomingLeadChanged, channelName, kindLabel, newLead);
    }
}
