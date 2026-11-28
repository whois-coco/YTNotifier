using System.Linq;
using YTNotifier.Constants;

namespace YTNotifier.Services;

/// <summary>
/// YouTube Data API v3 クォータ計算ヘルパー
/// 無料枠: 10,000 ユニット/日
/// チェック1回あたりのコスト:
///   playlistItems.list = 1ユニット（毎回）
///   videos.list        = 1ユニット（新着検知時、および待機中・配信中の動画があるチャンネルのチェックごと）
///   playlistItems.list（UUSH Short判定） = 1ユニット（再生時間180秒以下で、種別が確定していない動画のみ）
/// 1チャンネルが1日に「新着検知」を起こす回数には想定上限があり、その値が
/// DailyUploadLimitPerChannel である。最大値見積もりのため、
/// 新着検知した動画はすべてUUSH判定（+1ユニット）が発生すると仮定する。よって
///   1チャンネルの1日の推定消費量 = チェック回数 + 2 * min(チェック回数, DailyUploadLimitPerChannel)
/// 待機中・配信中の動画による追加の取得は見積もりに含めない。
/// </summary>
public static class ApiQuotaHelper
{
    public const int    DailyLimit                 = 10_000; // ユニット/日
    public const int    DailyUploadLimitPerChannel  = 10;     // 1チャンネルが1日に新着を出すと想定する上限本数（動画+Short合計）。見積もり用の想定値
    public const double QuotaDisableThresholdPct    = 95.0;   // この%以上で手動チェックボタンを無効化
    public const int    QuotaWarnHighThresholdPct   = 90;     // この%以上で高警告色
    public const int    QuotaWarnLowThresholdPct    = 85;     // この%以上で低警告色
    public const int    MinutesPerDay               = 1_440;

    /// <summary>新着1件を検知したときに追加で消費するユニット数
    /// （videos.list + UUSH プレイリスト照会の2回分）</summary>
    private const int UnitsPerDetectedUpload = 2;

    /// <summary>推奨間隔候補が尽きたときの最終フォールバック値（分）</summary>
    private const int FallbackIntervalMinutes = 60;

    /// <summary>時間指定スロットの IntervalMinutes = 0 が意味する実間隔（30秒＝0.5分）</summary>
    private const double FocusSlotFastIntervalMinutes = 0.5;

    /// <summary>チェック間隔の推奨候補（分）</summary>
    private static readonly int[] CheckIntervalCandidates = { 1, 5, 10, 30, 60 };

    /// <summary>
    /// チャンネルリストと間隔指定がクォータ内に収まるか検証し、
    /// 収まらない場合は推奨間隔を返す。
    /// 監視モード（集中/低頻度）を正確に反映する。
    /// </summary>
    public static (bool safe, int recommendedMinutes) ValidateInterval(
        int intervalMinutes,
        IEnumerable<YTNotifier.Models.ChannelInfo> channels)
    {
        var channelList = channels.ToList();
        if (channelList.Count == 0) return (true, intervalMinutes);

        var daily = EstimateTotalDailyUnits(intervalMinutes, channelList);
        if (daily <= DailyLimit) return (true, intervalMinutes);

        // 推奨間隔を候補から探す（小さい順に試して収まる最小値を返す）
        var candidates = CheckIntervalCandidates;
        foreach (var candidate in candidates)
        {
            if (EstimateTotalDailyUnits(candidate, channelList) <= DailyLimit)
                return (false, candidate);
        }
        return (false, FallbackIntervalMinutes);
    }

    /// <summary>
    /// 1チャンネル分の1日推定消費ユニット数を、監視モード別パラメータから計算する。
    /// 全チャンネル合算（EstimateDailyUnitsForChannels）で、スロットを使わないチャンネルの計算に使う。
    /// </summary>
    public static int EstimateDailyUnitsForMode(
        YTNotifier.Models.MonitorMode mode,
        int globalIntervalMinutes,
        int focusWindowMinutes,
        int focusIntervalMinutes,
        int lowFreqIntervalMinutes)
    {
        int checks;
        switch (mode)
        {
            case YTNotifier.Models.MonitorMode.LowFreq:
            {
                var lowInterval = Math.Max(1, lowFreqIntervalMinutes);
                checks = MinutesPerDay / lowInterval;
                break;
            }
            case YTNotifier.Models.MonitorMode.Focus:
            {
                var window   = focusWindowMinutes;
                var interval = Math.Max(1, focusIntervalMinutes);
                checks = window / interval;
                break;
            }
            default: // Normal
            {
                var globalInterval = Math.Max(1, globalIntervalMinutes);
                checks = MinutesPerDay / globalInterval;
                break;
            }
        }
        // videos.list（新着検知）+ UUSH判定playlistItems.list（新着すべてがShort候補と仮定した最大値見積もり）
        return checks + UnitsPerDetectedUpload * Math.Min(checks, DailyUploadLimitPerChannel);
    }

    /// <summary>
    /// スロット単位（複数スロット）の1日推定ユニット数。
    /// 実際には1回のチェックで全種別を処理するため、
    /// Normal/LowFreq スロットの最小間隔をベースに算出し、
    /// Focus スロットはウィンドウ内でベースより高頻度な分だけ加算する。
    /// </summary>
    public static int EstimateDailyUnitsForFocusSlots(
        IEnumerable<YTNotifier.Models.FocusSlot> slots,
        int globalIntervalMinutes = 5)
    {
        var enabledSlots = slots.Where(s => s.IsEnabled).ToList();
        if (enabledSlots.Count == 0) return 0;

        // Normal/LowFreq スロットの最小間隔をベース間隔とする
        int baseInterval = int.MaxValue;
        foreach (var slot in enabledSlots)
        {
            switch (slot.SlotMode)
            {
                case YTNotifier.Models.MonitorMode.Normal:
                    var normalIntervalMinutes = slot.SlotNormalIntervalMinutes > 0
                        ? slot.SlotNormalIntervalMinutes
                        : Math.Max(1, globalIntervalMinutes);
                    if (normalIntervalMinutes < baseInterval) baseInterval = normalIntervalMinutes;
                    break;
                case YTNotifier.Models.MonitorMode.LowFreq:
                    var lowFrequencyIntervalMinutes = Math.Max(1, slot.SlotLowFreqIntervalMinutes);
                    if (lowFrequencyIntervalMinutes < baseInterval) baseInterval = lowFrequencyIntervalMinutes;
                    break;
            }
        }

        double totalChecks;
        if (baseInterval == int.MaxValue)
        {
            // Normal/LowFreq スロットなし（Focus スロットのみ）
            totalChecks = 0;
            foreach (var slot in enabledSlots.Where(s => s.SlotMode == YTNotifier.Models.MonitorMode.Focus))
            {
                var interval   = ToIntervalMinutes(slot.IntervalMinutes);
                int activeDays = slot.Days == AppConstants.LegacyAllDaysValue ? AppConstants.DaysPerWeek : CountBits(slot.Days);
                totalChecks += (slot.WindowMinutes / interval) * activeDays / (double)AppConstants.DaysPerWeek;
            }
        }
        else
        {
            // ベース: 1日中 baseInterval 間隔でチェック
            totalChecks = MinutesPerDay / baseInterval;

            // Focus スロット: ウィンドウ内でベースより高頻度な分のみ追加
            foreach (var slot in enabledSlots.Where(s => s.SlotMode == YTNotifier.Models.MonitorMode.Focus))
            {
                var focusInterval = ToIntervalMinutes(slot.IntervalMinutes);
                if (focusInterval >= baseInterval) continue;

                int activeDays        = slot.Days == AppConstants.LegacyAllDaysValue ? AppConstants.DaysPerWeek : CountBits(slot.Days);
                var additionalChecks  = slot.WindowMinutes / (double)focusInterval
                                       - slot.WindowMinutes / (double)baseInterval;
                totalChecks += additionalChecks * activeDays / (double)AppConstants.DaysPerWeek;
            }
        }

        var checks = (int)Math.Round(totalChecks);
        return checks + UnitsPerDetectedUpload * Math.Min(checks, DailyUploadLimitPerChannel);
    }

    /// <summary>IntervalMinutes == 0 は30秒（0.5分）を意味する</summary>
    private static double ToIntervalMinutes(int intervalMinutes)
        => intervalMinutes == AppConstants.FocusSlotThirtySecondIntervalMinutes ? FocusSlotFastIntervalMinutes : Math.Max(1, intervalMinutes);

    private static int CountBits(int bitMask)
    {
        int bitCount = 0;
        for (int bitIndex = 0; bitIndex < AppConstants.DaysPerWeek; bitIndex++) if ((bitMask & (1 << bitIndex)) != 0) bitCount++;
        return bitCount;
    }

    /// <summary>全チャンネルの監視モードを考慮した1日の推定消費ユニット数を計算する</summary>
    public static int EstimateDailyUnitsForChannels(
        int globalIntervalMinutes,
        IEnumerable<YTNotifier.Models.ChannelInfo> channels)
    {
        int total = 0;
        foreach (var ch in channels.Where(c => c.IsEnabled && !c.IsDormant))
        {
            // 時間指定モードでFocusSlotsがあればスロット単位の計算を使用
            if (ch.MonitorMode == YTNotifier.Models.MonitorMode.Focus
                && ch.FocusSlots.Any(s => s.IsEnabled))
            {
                total += EstimateDailyUnitsForFocusSlots(ch.FocusSlots, globalIntervalMinutes);
                continue;
            }
            total += EstimateDailyUnitsForMode(
                ch.MonitorMode, globalIntervalMinutes,
                ch.FocusWindowMinutes, ch.FocusIntervalMinutes, ch.LowFreqIntervalMinutes);
        }
        return total;
    }

    /// <summary>
    /// スロット一覧の推定ユニット数をモード別（通常・低頻度・時間指定）に集計して返す。
    /// 全チャンネル集計（EstimateDailyUnitsByMode）とチャンネル詳細画面（編集中スロットのプレビュー）で
    /// 同じ計算式を共有するための単一ソース。
    /// </summary>
    public static (int normal, int lowFreq, int focus) EstimateDailyUnitsByModeForSlots(
        IEnumerable<YTNotifier.Models.FocusSlot> slots,
        int globalIntervalMinutes)
    {
        int normal = 0, lowFreq = 0, focus = 0;
        var globalInterval = Math.Max(1, globalIntervalMinutes);

        foreach (var slot in slots.Where(s => s.IsEnabled))
        {
            int checks;
            switch (slot.SlotMode)
            {
                case YTNotifier.Models.MonitorMode.Normal:
                    var normalIntervalMinutes = slot.SlotNormalIntervalMinutes > 0
                        ? slot.SlotNormalIntervalMinutes
                        : globalInterval;
                    checks  = MinutesPerDay / Math.Max(1, normalIntervalMinutes);
                    normal += checks + UnitsPerDetectedUpload * Math.Min(checks, DailyUploadLimitPerChannel);
                    break;

                case YTNotifier.Models.MonitorMode.LowFreq:
                    var lowFrequencyIntervalMinutes = Math.Max(1, slot.SlotLowFreqIntervalMinutes);
                    checks   = MinutesPerDay / lowFrequencyIntervalMinutes;
                    lowFreq += checks + UnitsPerDetectedUpload * Math.Min(checks, DailyUploadLimitPerChannel);
                    break;

                case YTNotifier.Models.MonitorMode.Focus:
                    var focusIntervalMinutes = ToIntervalMinutes(slot.IntervalMinutes);
                    int activeDays           = slot.Days == AppConstants.LegacyAllDaysValue ? AppConstants.DaysPerWeek : CountBits(slot.Days);
                    checks  = (int)Math.Round((slot.WindowMinutes / (double)focusIntervalMinutes) * activeDays / (double)AppConstants.DaysPerWeek);
                    focus  += checks + UnitsPerDetectedUpload * Math.Min(checks, DailyUploadLimitPerChannel);
                    break;
            }
        }

        return (normal, lowFreq, focus);
    }

    /// <summary>
    /// 全チャンネルの推定ユニット数をモード別（通常・低頻度・時間指定）に集計して返す。
    /// 各スロットを独立して計算した値の合計のため、EstimateDailyUnitsForChannels とは
    /// 若干異なる場合があるが、割合の算出（セグメントバー表示）用として使用する。
    /// </summary>
    public static (int normal, int lowFreq, int focus) EstimateDailyUnitsByMode(
        int globalIntervalMinutes,
        IEnumerable<YTNotifier.Models.ChannelInfo> channels)
    {
        int normal = 0, lowFreq = 0, focus = 0;
        foreach (var ch in channels.Where(c => c.IsEnabled && !c.IsDormant))
        {
            var (channelNormalUnits, channelLowFreqUnits, channelFocusUnits) = EstimateDailyUnitsByModeForSlots(ch.FocusSlots, globalIntervalMinutes);
            normal  += channelNormalUnits;
            lowFreq += channelLowFreqUnits;
            focus   += channelFocusUnits;
        }
        return (normal, lowFreq, focus);
    }

    /// <summary>
    /// チャンネル生存確認バッチ（channels.list）の1日の消費量。
    /// 50件ごとに1ユニット（BanCheckChunkSize）。チャンネル一覧・休眠リストは別々に区切られるため、
    /// それぞれ独立して切り上げ計算してから合算する。チェック間隔・監視モードに関係なく1日1回発生する固定コスト。
    /// </summary>
    public static int EstimateDailyUnitsForBanCheck(int activeChannelCount, int dormantChannelCount)
    {
        int Chunks(int count) => count <= 0 ? 0 : (int)Math.Ceiling(count / (double)YouTubeConstants.BanCheckChunkSize);
        return Chunks(activeChannelCount) + Chunks(dormantChannelCount);
    }

    /// <summary>
    /// 全チャンネルの1日の推定消費ユニット数（監視分＋チャンネル生存確認の固定分）。
    /// 画面に出す見込み・警告・監視間隔の判定は、すべてこの値を使う。
    /// </summary>
    public static int EstimateTotalDailyUnits(
        int globalIntervalMinutes,
        IEnumerable<YTNotifier.Models.ChannelInfo> channels)
    {
        var channelList   = channels.ToList();
        var monitorUnits  = EstimateDailyUnitsForChannels(globalIntervalMinutes, channelList);
        var banCheckUnits = EstimateBanCheckUnitsForChannels(channelList);
        return monitorUnits + banCheckUnits;
    }

    /// <summary>
    /// 1チャンネルの時間指定スロットを編集中の値に置き換えた場合の、全体の1日の推定消費ユニット数
    /// （監視分＋チャンネル生存確認の固定分）。チャンネル詳細画面の表示と保存時の警告で使う。
    /// </summary>
    public static int EstimateTotalDailyUnitsWithEditedSlots(
        int globalIntervalMinutes,
        IEnumerable<YTNotifier.Models.ChannelInfo> channels,
        string editedChannelId,
        IEnumerable<YTNotifier.Models.FocusSlot> editedSlots)
    {
        var channelList        = channels.ToList();
        var otherChannelUnits  = EstimateDailyUnitsForChannels(
            globalIntervalMinutes,
            channelList.Where(c => c.ChannelId != editedChannelId));
        var editedChannelUnits = EstimateDailyUnitsForFocusSlots(editedSlots, globalIntervalMinutes);
        var banCheckUnits      = EstimateBanCheckUnitsForChannels(channelList);
        return otherChannelUnits + editedChannelUnits + banCheckUnits;
    }

    /// <summary>推定消費ユニット数を、1日の上限に対する%に換算する（上限なしの場合は 0）。</summary>
    public static double ToDailyLimitPercent(int units)
        => DailyLimit > 0 ? units * 100.0 / DailyLimit : 0;

    /// <summary>1日の推定消費ユニット数から、警告の段階を判定する</summary>
    public static YTNotifier.Models.QuotaWarningLevel EvaluateQuotaWarning(int dailyUnits)
    {
        if (dailyUnits > DailyLimit) return YTNotifier.Models.QuotaWarningLevel.Exceeded;
        if (ToDailyLimitPercent(dailyUnits) >= QuotaWarnLowThresholdPct) return YTNotifier.Models.QuotaWarningLevel.Caution;
        return YTNotifier.Models.QuotaWarningLevel.None;
    }

    /// <summary>
    /// チャンネル一覧から生存確認の固定分を求める。
    /// 有効かつ休眠でない件数と休眠の件数を数えて EstimateDailyUnitsForBanCheck に渡す。
    /// </summary>
    private static int EstimateBanCheckUnitsForChannels(IReadOnlyCollection<YTNotifier.Models.ChannelInfo> channelList)
        => EstimateDailyUnitsForBanCheck(
            channelList.Count(c => c.IsEnabled && !c.IsDormant),
            channelList.Count(c => c.IsDormant));
}
