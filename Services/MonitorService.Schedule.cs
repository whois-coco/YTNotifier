using YTNotifier.Constants;
using YTNotifier.Models;

namespace YTNotifier.Services;

// 部分クラス: 次回時刻・カード状態・猶予期限の計算
public partial class MonitorService
{
    /// <summary>チャンネルカードに「配信予定」を表示する開始予定時刻までの上限（分）</summary>
    internal const int UpcomingDisplayWindowMinutes = 30;

    /// <summary>ライブ配信中・プレミア公開中の終了検知チェック間隔（分）</summary>
    internal const int ActiveLiveCheckIntervalMinutes = 15;

    /// <summary>時間指定スロットで間隔0＝30秒を意味する</summary>
    internal const int FocusSlotFastIntervalSeconds = 30;

    /// <summary>次の時間指定枠を今日から何日先まで探すか</summary>
    private const int NextFocusWindowSearchDays = 8;

    /// <summary>0時をまたぐ時間指定枠の判定で、前日に始まった枠を見るための日数オフセット</summary>
    private const int PreviousDayOffsetDays = -1;

    /// <summary>待機所の集中確認の状態：未開始</summary>
    internal const int GraceStateNotStarted = 0;

    /// <summary>待機所の集中確認の状態：終了済み（通常間隔で追跡を継続）</summary>
    internal const int GraceStateExpired = -1;

    /// <summary>
    /// 猶予カウンタを1回分進める。猶予中だったエントリが1件以上あった場合 true を返す。
    /// CheckChannelAsync の finally で CalcNextCheckAt より先に呼ぶこと。
    /// </summary>
    private static bool TickGracePeriods(ChannelInfo ch)
    {
        bool anyGrace = false;
        lock (_pendingListLock)
        {
            foreach (var entry in ch.State.PendingLives.Concat(ch.State.PendingPremieres))
            {
                if (entry.GraceRemaining <= 0) continue;
                anyGrace = true;
                entry.GraceRemaining--;
                if (entry.GraceRemaining == 0)
                {
                    // 集中確認は終了するが、追跡リストには残して通常間隔で確認を続ける
                    entry.GraceRemaining = GraceStateExpired;
                    AppLogger.Log(LogMsg.PendingWindowExpired, ch.ChannelName, entry.VideoId);
                }
            }
        }
        return anyGrace;
    }

    // ===== 次回チェック時刻を計算（副作用なし）=====
    public DateTime CalcNextCheckAt(ChannelInfo ch, DateTime? baseTime = null)
    {
        var now        = baseTime ?? LocalNow;
        var globalMins = _settingsService.Settings.CheckIntervalMinutes;

        if (ch.State.ActiveLives.Count > 0 || ch.State.ActivePremieres.Count > 0)
            return now.AddMinutes(ActiveLiveCheckIntervalMinutes);

        switch (ch.MonitorMode)
        {
            case MonitorMode.LowFreq:
                return now.AddMinutes(ch.LowFreqIntervalMinutes);

            case MonitorMode.Focus:
            {
                var slots = ch.FocusSlots.Where(s => s.IsEnabled).ToList();
                if (slots.Count == 0) return now.AddMinutes(globalMins);

                DateTime? earliest = null;
                foreach (var slot in slots)
                {
                    DateTime slotNext;
                    switch (slot.SlotMode)
                    {
                        case MonitorMode.Normal:
                            var normalMins = slot.SlotNormalIntervalMinutes > 0
                                ? slot.SlotNormalIntervalMinutes : globalMins;
                            slotNext = now.AddMinutes(normalMins);
                            break;
                        case MonitorMode.LowFreq:
                            slotNext = now.AddMinutes(Math.Max(1, slot.SlotLowFreqIntervalMinutes));
                            break;
                        default: // Focus（時間指定）
                        {
                            if (IsWithinSlotWindow(slot, now))
                            {
                                // IntervalMinutes == 0 は30秒間隔を意味する
                                slotNext = slot.IntervalMinutes == AppConstants.FocusSlotThirtySecondIntervalMinutes
                                    ? now.AddSeconds(FocusSlotFastIntervalSeconds)
                                    : now.AddMinutes(slot.IntervalMinutes);
                                if (earliest == null || slotNext < earliest) earliest = slotNext;
                                continue;
                            }
                            DateTime? nextWindow = null;
                            for (int dayOffset = 0; dayOffset < NextFocusWindowSearchDays; dayOffset++)
                            {
                                var date  = now.Date.AddDays(dayOffset);
                                if (!IsSlotDayMatch(slot.Days, date)) continue;
                                var start = date.AddHours(slot.Hour).AddMinutes(slot.Minute);
                                if (start <= now) continue;
                                if (nextWindow == null || start < nextWindow) nextWindow = start;
                                break;
                            }
                            slotNext = nextWindow ?? now.AddMinutes(globalMins);
                            break;
                        }
                    }
                    if (earliest == null || slotNext < earliest) earliest = slotNext;
                }
                return earliest ?? now.AddMinutes(globalMins);
            }

            default: // Normal
                return now.AddMinutes(globalMins);
        }
    }

    // ===== チャンネルの「今表示・クリックで開くべき対象」を判定（副作用なし）=====
    /// <summary>実際の現在時刻で判定する（画面からの呼び出し用）</summary>
    public static ChannelCardStatus ResolveCardStatus(ChannelInfo ch)
        => ResolveCardStatus(ch, DateTime.Now);

    /// <summary>指定した現在時刻で判定する</summary>
    public static ChannelCardStatus ResolveCardStatus(ChannelInfo ch, DateTime now)
    {
        var statusWindow = now.AddMinutes(UpcomingDisplayWindowMinutes);

        List<YTNotifier.Models.PendingVideoEntry>  activeLiveEntries;
        List<YTNotifier.Models.PendingVideoEntry>  activePremiereEntries;
        YTNotifier.Models.PendingVideoEntry?       pendingLiveDisplay;
        YTNotifier.Models.PendingVideoEntry?       pendingPremiereDisplay;
        lock (_pendingListLock)
        {
            activeLiveEntries     = ch.NotifyLive  ? ch.State.ActiveLives.ToList()     : new List<YTNotifier.Models.PendingVideoEntry>();
            activePremiereEntries = ch.NotifyVideo ? ch.State.ActivePremieres.ToList() : new List<YTNotifier.Models.PendingVideoEntry>();

            pendingLiveDisplay = ch.NotifyLive
                ? SelectPendingDisplayLocked(ch.State.PendingLives, activeLiveEntries, statusWindow)
                : null;

            pendingPremiereDisplay = ch.NotifyVideo
                ? SelectPendingDisplayLocked(ch.State.PendingPremieres, activePremiereEntries, statusWindow)
                : null;
        }

        var result = new ChannelCardStatus
        {
            ActiveLiveEntries       = activeLiveEntries,
            ActivePremiereEntries   = activePremiereEntries,
            PendingLiveDisplay      = pendingLiveDisplay,
            PendingPremiereDisplay  = pendingPremiereDisplay,
        };

        var (clickTargetVideoId, clickTargetKind) = ResolveClickTarget(
            ch, activeLiveEntries, activePremiereEntries, pendingLiveDisplay, pendingPremiereDisplay);
        result.ClickTargetVideoId = clickTargetVideoId;
        result.ClickTargetKind    = clickTargetKind;
        return result;
    }

    /// <summary>
    /// 待機中の予定のうち、カードに表示する1件（表示上限時刻までに始まる予定で最も早いもの）を選ぶ。
    /// 集中確認を終えた待機所と、進行中に同じ動画があるものは除く。該当がなければ null。
    /// <see cref="_pendingListLock"/> の中で呼ぶこと
    /// </summary>
    private static YTNotifier.Models.PendingVideoEntry? SelectPendingDisplayLocked(
        IEnumerable<YTNotifier.Models.PendingVideoEntry> pendingEntries,
        List<YTNotifier.Models.PendingVideoEntry> activeEntries,
        DateTime statusWindow)
    {
        return pendingEntries
            .Where(p => p.ScheduledAt.HasValue && p.ScheduledAt.Value <= statusWindow)
            .Where(p => p.GraceRemaining != GraceStateExpired) // 集中確認を終えた待機所は追跡のみ続け、表示しない
            .Where(p => !activeEntries.Any(a => a.VideoId == p.VideoId)) // 012修正：進行中と同一動画は予定側に出さない
            .OrderBy(p => p.ScheduledAt)
            .FirstOrDefault();
    }

    /// <summary>カードのクリックで開く対象（動画IDと種別）を、①進行中 ②30分以内の予約 ③種別ごとの最新 の順に決める。該当なしは両方 null</summary>
    private static (string? VideoId, VideoKind? Kind) ResolveClickTarget(
        ChannelInfo ch,
        List<YTNotifier.Models.PendingVideoEntry> activeLiveEntries,
        List<YTNotifier.Models.PendingVideoEntry> activePremiereEntries,
        YTNotifier.Models.PendingVideoEntry? pendingLiveDisplay,
        YTNotifier.Models.PendingVideoEntry? pendingPremiereDisplay)
    {
        // ① 進行中（配信中ライブ／公開中プレミア）の中で開始時刻が最も新しいものを優先
        var activeCombined = activeLiveEntries
            .Select(e => (Entry: e, Kind: VideoKind.Live))
            .Concat(activePremiereEntries.Select(e => (Entry: e, Kind: VideoKind.Premiere)))
            .ToList();
        if (activeCombined.Count > 0)
        {
            var newest = activeCombined
                .OrderByDescending(x => x.Entry.ActualStartTime ?? DateTime.MinValue)
                .First();
            return (newest.Entry.VideoId, newest.Kind);
        }

        // ② 30分以内の予約（ライブ・プレミア）で、早い方（同時刻はライブ優先）
        if (pendingLiveDisplay != null || pendingPremiereDisplay != null)
            return SelectEarlierPendingTarget(pendingLiveDisplay, pendingPremiereDisplay);

        // ③ 種別ごとの最新（削除・非公開が確定しているものは対象外）
        if (!string.IsNullOrEmpty(ch.State.LatestVideoId) && ch.State.LatestKind.HasValue && !ch.State.LatestVideoDeleted && !ch.State.NoVideosFound)
            return (ch.State.LatestVideoId, ch.State.LatestKind);

        // ④ 該当なし
        return (null, null);
    }

    /// <summary>表示中の予約（ライブ・プレミアの少なくとも一方）から、開始予定が早い方を選ぶ（同時刻はライブ優先）</summary>
    private static (string? VideoId, VideoKind? Kind) SelectEarlierPendingTarget(
        YTNotifier.Models.PendingVideoEntry? pendingLiveDisplay,
        YTNotifier.Models.PendingVideoEntry? pendingPremiereDisplay)
    {
        if (pendingLiveDisplay != null && pendingPremiereDisplay != null)
        {
            if (pendingPremiereDisplay.ScheduledAt < pendingLiveDisplay.ScheduledAt)
                return (pendingPremiereDisplay.VideoId, VideoKind.Premiere);
            return (pendingLiveDisplay.VideoId, VideoKind.Live);
        }
        if (pendingLiveDisplay != null)
            return (pendingLiveDisplay.VideoId, VideoKind.Live);
        return (pendingPremiereDisplay!.VideoId, VideoKind.Premiere);
    }

    /// <summary>
    /// 時間指定枠の中にいるかを判定する。0時をまたぐ枠に対応するため、
    /// 今日始まった枠（今日の曜日で判定）と、前日に始まった枠（前日の曜日で判定）の両方を見る。
    /// </summary>
    private static bool IsWithinSlotWindow(FocusSlot slot, DateTime now)
    {
        foreach (var anchorDate in new[] { now.Date, now.Date.AddDays(PreviousDayOffsetDays) })
        {
            var anchor    = anchorDate.AddHours(slot.Hour).AddMinutes(slot.Minute);
            var windowEnd = anchor.AddMinutes(slot.WindowMinutes);
            if (now >= anchor && now <= windowEnd && IsSlotDayMatch(slot.Days, anchorDate))
                return true;
        }
        return false;
    }

    /// <summary>曜日ビットマスク判定 (bit0=Sun..bit6=Sat)</summary>
    private static bool IsSlotDayMatch(int daysMask, DateTime date)
        => (daysMask & (1 << (int)date.DayOfWeek)) != 0;
}
