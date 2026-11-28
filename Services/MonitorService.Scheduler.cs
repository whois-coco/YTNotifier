using YTNotifier.Models;

namespace YTNotifier.Services;

// 部分クラス: 待機所・開始通知スケジューラー
public partial class MonitorService
{
    /// <summary>待機所通知タイミングのデフォルト（leadMinutes=0 の既存データ向けフォールバック）</summary>
    private const int DefaultUpcomingLeadMinutes = 5;

    /// <summary>スケジューラーで想定外エラーが発生した際の再試行待機時間（秒）</summary>
    private const int SchedulerErrorRetryDelaySeconds = 30;

    /// <summary>スケジューラーが1回に待つ最大時間（時間）。Task.Delay の上限（約49.7日）より十分短くし、超える場合は待った後に再計算する</summary>
    private const int SchedulerMaxWaitHours = 24;

    // ===== 待機所・開始通知スケジューラー =====
    private readonly object              _schedulerLock = new();
    private CancellationTokenSource      _schedulerCts  = new();
    private Task?                        _schedulerTask;

    /// <summary>今の監視開始の回数。停止と再開が重なったとき、前回の待機処理を終わらせる目印にする</summary>
    private int                          _schedulerGeneration;

    /// <summary>スケジューラーを起こして次アクションを再計算させる（新規キュー追加時に呼ぶ）</summary>
    public void WakeUpScheduler(string? channelName = null)
    {
        ReplaceSchedulerCancellation();
        AppLogger.Log(LogMsg.SchedulerWakeUp, channelName);
    }

    /// <summary>待機の取り消し用部品を新しいものへ差し替え、古いものを取り消して破棄する</summary>
    private void ReplaceSchedulerCancellation()
    {
        CancellationTokenSource previousCts;
        lock (_schedulerLock)
        {
            previousCts   = _schedulerCts;
            _schedulerCts = new CancellationTokenSource();
        }
        previousCts.Cancel();
        previousCts.Dispose();
    }

    /// <summary>監視中で、かつ指定の回の監視開始が最新であるとき true（待機処理を続けてよい）</summary>
    private bool IsSchedulerGenerationActive(int generation)
    {
        return _isRunning && Volatile.Read(ref _schedulerGeneration) == generation;
    }

    private async Task RunUpcomingSchedulerAsync(int generation)
    {
        while (IsSchedulerGenerationActive(generation))
        {
            CancellationToken token;
            lock (_schedulerLock) token = _schedulerCts.Token;

            try
            {
                var action = FindNextSchedulerAction();

                if (action == null)
                {
                    try { await Task.Delay(Timeout.Infinite, token); }
                    catch (OperationCanceledException) { }
                    continue;
                }

                var delay = action.ActionAt - LocalNow;
                var maxWait = TimeSpan.FromHours(SchedulerMaxWaitHours);
                if (delay > maxWait)
                {
                    // 上限だけ待ってから、動作を実行せずに次の動作を計算し直す
                    try { await Task.Delay(maxWait, token); }
                    catch (OperationCanceledException) { }
                    continue;
                }
                if (delay > TimeSpan.Zero)
                {
                    try { await Task.Delay(delay, token); }
                    catch (OperationCanceledException) { continue; }
                }

                if (!IsSchedulerGenerationActive(generation)) break;
                await ExecuteSchedulerActionAsync(action);
            }
            catch (Exception ex)
            {
                AppLogger.Log(LogMsg.SchedulerError, null, ex.Message);
                try { await Task.Delay(TimeSpan.FromSeconds(SchedulerErrorRetryDelaySeconds), token); }
                catch (OperationCanceledException) { }
            }
        }
    }

    /// <summary>全チャンネルのキューを走査して最も早い次アクションを返す</summary>
    private SchedulerAction? FindNextSchedulerAction()
    {
        SchedulerAction? earliest = null;
        var now = LocalNow;

        foreach (var ch in _settingsService.Channels.GetEnabledChannelsSnapshot())
        {
            if (ch.State.IsBanned) continue;

            List<(PendingVideoEntry entry, bool isLive)> entries;
            lock (_pendingListLock)
                entries = ch.State.PendingLives.Select(e => (e, true))
                    .Concat(ch.State.PendingPremieres.Select(e => (e, false)))
                    .ToList();
            foreach (var (entry, isLive) in entries)
            {
                if (!entry.ScheduledAt.HasValue) continue;
                if (entry.GraceRemaining != 0) continue; // 集中監視中は除外

                var scheduledAt = entry.ScheduledAt.Value;
                var mode    = isLive ? ch.LiveUpcomingNotifyMode         : ch.PremiereUpcomingNotifyMode;
                var leadMin = isLive ? ch.LiveUpcomingNotifyLeadMinutes  : ch.PremiereUpcomingNotifyLeadMinutes;

                // 待機所通知アクション（LiveStartOnly 以外）
                if (!entry.UpcomingNotified && mode != UpcomingNotifyMode.LiveStartOnly)
                {
                    var effectiveLead = leadMin > 0 ? leadMin : DefaultUpcomingLeadMinutes;
                    var notifyAt = scheduledAt.AddMinutes(-effectiveLead);
                    if (notifyAt < now) notifyAt = now;
                    if (earliest == null || notifyAt < earliest.ActionAt)
                        earliest = new SchedulerAction(ch, entry, notifyAt, IsNotification: true);
                }

                // 集中監視起動アクション（開始時刻）
                var startAt = scheduledAt < now ? now : scheduledAt;
                if (earliest == null || startAt < earliest.ActionAt)
                    earliest = new SchedulerAction(ch, entry, startAt, IsNotification: false);
            }
        }

        return earliest;
    }

    /// <summary>スケジューラーアクションを実行する</summary>
    private async Task ExecuteSchedulerActionAsync(SchedulerAction action)
    {
        var ch    = action.Channel;
        if (ch.State.IsBanned) return;

        var entry = action.Entry;

        if (action.IsNotification)
        {
            bool isPendingLive, isPendingPremiere;
            lock (_pendingListLock)
            {
                isPendingLive     = ch.State.PendingLives.Any(p => p.VideoId == entry.VideoId);
                isPendingPremiere = ch.State.PendingPremieres.Any(p => p.VideoId == entry.VideoId);
            }
            if (!isPendingLive && !isPendingPremiere) return;
            if (entry.UpcomingNotified) return;

            if (entry.ScheduledAt.HasValue && entry.ScheduledAt.Value < LocalNow)
            {
                entry.UpcomingNotified = true;
                _settingsService.Channels.UpdateChannelSilent(ch);
                return;
            }

            entry.UpcomingNotified = true;
            _settingsService.Channels.UpdateChannelSilent(ch);

            var kind     = isPendingLive ? VideoKind.Live : VideoKind.Premiere;
            var notifyOn = kind == VideoKind.Live ? ch.NotifyLive : ch.NotifyVideo;
            if (!notifyOn) return;
            if (MatchesMuteWord(ch, entry.Title))
            {
                AppLogger.Log(LogMsg.MuteWordFilterSkipped, ch.ChannelName, entry.Title);
                return;
            }

            var videoInfo = new VideoInfo
            {
                VideoId            = entry.VideoId,
                Title              = entry.Title,
                ThumbnailUrl       = entry.ThumbnailUrl,
                Kind               = kind,
                IsUpcoming         = true,
                ScheduledStartTime = entry.ScheduledAt,
            };
            AppLogger.Log(LogMsg.SchedulerWaitingRoomNotify, ch.ChannelName, videoInfo.KindLabel, entry.Title);
            await NotifyAsync(ch, videoInfo);
        }
        else
        {
            bool proceed;
            lock (_pendingListLock)
            {
                var isPendingLive     = ch.State.PendingLives.Any(p => p.VideoId == entry.VideoId);
                var isPendingPremiere = ch.State.PendingPremieres.Any(p => p.VideoId == entry.VideoId);
                proceed = (isPendingLive || isPendingPremiere) && entry.GraceRemaining == 0;
                if (proceed) entry.GraceRemaining = GracePeriodAttempts;
            }
            if (!proceed) return;

            ch.State.NextCheckAt = LocalNow;
            _settingsService.Channels.UpdateChannelSilent(ch);
            AppLogger.Log(LogMsg.SchedulerGracePeriodStarted, ch.ChannelName, entry.VideoId);
        }
    }
}
