using Timer = System.Threading.Timer;
using YTNotifier.Constants;
using YTNotifier.Models;

namespace YTNotifier.Services;

// 部分クラス: 起動・停止・タイマー・一括巡回・クォータ超過
public partial class MonitorService
{
    /// <summary>登録前に使われたときの例外の文言</summary>
    private const string NotRegisteredMessage = "監視サービスは起動処理で登録される前に使われました";

    /// <summary>2回目の登録をしようとしたときの例外の文言</summary>
    private const string AlreadyRegisteredMessage = "監視サービスはすでに登録されています";

    private static MonitorService? _instance;

    /// <summary>アプリ全体で使う監視サービス。起動処理で登録される</summary>
    public static MonitorService Instance
        => _instance ?? throw new InvalidOperationException(NotRegisteredMessage);

    /// <summary>起動処理から1回だけ呼び、アプリ全体で使う監視サービスを登録する</summary>
    internal static void RegisterInstance(MonitorService instance)
    {
        if (_instance != null) throw new InvalidOperationException(AlreadyRegisteredMessage);
        _instance = instance;
    }

    /// <summary>1分の秒数</summary>
    private const int SecondsPerMinute = 60;

    /// <summary>
    /// ライブ/プレミアの開始予定時刻から行う集中確認の長さ（分）。
    /// 開始が予定より遅れる配信者を考慮した長さ。集中確認を終えた後は通常間隔で追跡を続ける
    /// </summary>
    internal const int GracePeriodMinutes = 15;

    /// <summary>
    /// ライブ/プレミアの開始予定時刻から行う集中確認の回数。
    /// 集中確認の長さ（GracePeriodMinutes）を集中確認の間隔（GracePeriodIntervalSeconds）で割って求める
    /// </summary>
    internal const int GracePeriodAttempts = GracePeriodMinutes * SecondsPerMinute / GracePeriodIntervalSeconds;

    /// <summary>クォータ超過による監視停止・再開予定時刻のログ表示フォーマット</summary>
    private const string QuotaResumeTimeFormat = "M/d HH:mm";

    /// <summary>次のタイマー起動を何秒に合わせるか（:01 秒・:31 秒。:00 秒ちょうどを避ける）</summary>
    private const int AlignedTickSecond = 1;

    /// <summary>タイマーの発火間隔（秒）。時間指定スロットの最短間隔（30秒）に合わせる</summary>
    private const int TickIntervalSeconds = 30;

    /// <summary>
    /// 次回チェック予定時刻をこの秒数だけ手前まで「到来済み」とみなす。
    /// 予定時刻はチェック開始時刻＋間隔で決まり、タイマー発火時刻とは1秒未満ずれるため、
    /// わずかに間に合わず1回分（TickIntervalSeconds）余計に待たされるのを防ぐ
    /// </summary>
    private const int DueCheckToleranceSeconds = 5;

    /// <summary>クォータリセットから何分後に定時全巡回を始めるか</summary>
    private const int DailyFullScanDelayMinutes = 1;

    private readonly IYouTubeApiClient _youtubeClient;
    private readonly SettingsService _settingsService;
    private readonly NotifiedRecordService _notifiedRecordService;

    /// <summary>通知・音の送り口。アプリ本体は実際の通知を出す実装（NotificationSender）、テストでは記録するだけの偽物を渡す</summary>
    private readonly INotificationSender _notificationSender;

    /// <summary>現在時刻の取得元。アプリ本体は実際の時刻（TimeProvider.System）、テストでは固定した時計を渡す</summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 現在のローカル時刻。実際の時刻を直接読んでいたときと同じく、ローカル時刻の印（DateTimeKind.Local）を付けて返す
    /// （印が変わると設定ファイルへの日時の書き出し形式が変わるため）
    /// </summary>
    private DateTime LocalNow => DateTime.SpecifyKind(_timeProvider.GetLocalNow().DateTime, DateTimeKind.Local);

    /// <summary>現在の UTC 時刻（DateTimeKind.Utc）</summary>
    private DateTime UtcNow => _timeProvider.GetUtcNow().UtcDateTime;

    private Timer? _timer;
    private volatile bool _isRunning      = false;
    private int           _isChecking     = 0;
    private volatile bool _isStartupCheck = true;
    private volatile bool _startupIsNewDay = false;
    private readonly object _quotaLock = new();
    private DateTime?       _quotaSuspendedUntil = null;

    // 待機リスト用ロック。実体は実行状態の保存担当（MonitorStateStore）の鍵で、監視・状態保存・休眠移動で共有する。
    // 注意: このロックを保持したまま SettingsService のロックを取るメソッド（Save系/UpdateChannel系）を呼ばないこと
    private static readonly object _pendingListLock = MonitorStateStore.PendingListLock;

    public event Action<bool>? StatusChanged;
    public event Action? ChannelUpdated;
    public event Action? QuotaUpdated;
    public event Action? NetworkCheckRequested;

    /// <summary>
    /// 動画を通知した（トースト・音だけ・ミュート中のいずれの経路でも、通知済みとして記録した）ときに、チャンネルと動画を渡して発火する。
    /// 通知済みの重複として弾いた場合は発火しない。並列のチャンネルチェックから呼び出し元のスレッドで発火する
    /// </summary>
    public event Action<ChannelInfo, VideoInfo>? VideoNotified;

    public void NotifyQuotaUpdated() => QuotaUpdated?.Invoke();
    public bool IsRunning => _isRunning;
    public DateTime? QuotaSuspendedUntil { get { lock (_quotaLock) return _quotaSuspendedUntil; } }

    /// <summary>手動チェック（一括・1件）を実行してよいか。当日の実使用量が無効化の閾値未満で、かつクォータ超過による停止中でないとき true</summary>
    public bool IsManualCheckAllowed()
    {
        var appState    = _settingsService.MonitorState.AppState;
        var quotaKey    = AppConstants.GetQuotaDayKey(UtcNow);
        var actualUnits = appState.TodayApiDate == quotaKey ? appState.TodayApiUnits : 0;
        var actualPct   = actualUnits * 100.0 / ApiQuotaHelper.DailyLimit;
        return actualPct < ApiQuotaHelper.QuotaDisableThresholdPct
            && !QuotaSuspendedUntil.HasValue;
    }

    internal MonitorService(IYouTubeApiClient youtubeClient, SettingsService settingsService, NotifiedRecordService notifiedRecordService, INotificationSender notificationSender, TimeProvider timeProvider)
    {
        _youtubeClient         = youtubeClient;
        _settingsService       = settingsService;
        _notifiedRecordService = notifiedRecordService;
        _notificationSender    = notificationSender;
        _timeProvider          = timeProvider;
        _settingsService.UsageStats.UsageUpdated += NotifyQuotaUpdated;
    }

    /// <summary>通知クリックの受け付けを始める。アプリの起動処理から1回だけ呼ぶ（テストでは呼ばない）</summary>
    internal void StartToastActivation()
    {
        NotificationService.RegisterToastActivation(_settingsService, () => ChannelUpdated?.Invoke());
    }

    /// <summary>
    /// 次の :01 秒または :31 秒までの遅延を計算する（最大30秒・遅延最小化）。
    /// 実際のタイマーの発火に使うため、差し替え可能な時計（_timeProvider）ではなく実際の時刻を使う
    /// </summary>
    private static TimeSpan CalcAlignedDelay()
    {
        var sec = TickIntervalSeconds + AlignedTickSecond - (DateTime.Now.Second % TickIntervalSeconds);
        if (sec > TickIntervalSeconds) sec -= TickIntervalSeconds;
        return TimeSpan.FromSeconds(sec);
    }

    /// <summary>次の :01 秒または :31 秒にタイマーを再スケジュールする</summary>
    private void ScheduleNextTick()
    {
        if (!_isRunning) return;
        try { _timer?.Change(CalcAlignedDelay(), Timeout.InfiniteTimeSpan); }
        catch (ObjectDisposedException) { }
    }

    public void Start()
    {
        if (_isRunning) return;
        _isRunning      = true;
        _isStartupCheck = true;

        var now      = LocalNow;
        var today    = now.ToString("yyyy-MM-dd");
        var settings = _settingsService.Settings;
        var isNewDay = settings.LastStartupCheckDate != today;
        _startupIsNewDay = isNewDay;

        // クォータ超過による監視停止を再起動後も維持する（007）
        var quotaResumeAt  = _settingsService.MonitorState.AppState.QuotaSuspendedUntil;
        var quotaSuspended = quotaResumeAt.HasValue && now < quotaResumeAt.Value;
        if (quotaSuspended)
        {
            lock (_quotaLock) _quotaSuspendedUntil = quotaResumeAt;
        }
        else if (quotaResumeAt.HasValue)
        {
            _settingsService.MonitorState.PersistQuotaSuspension(null); // 期限切れ → 破棄
        }

        foreach (var ch in _settingsService.Channels.GetEnabledChannelsSnapshot())
        {
            if (quotaSuspended)
                ch.State.NextCheckAt = quotaResumeAt!.Value;
            else if (isNewDay)
                ch.State.NextCheckAt = DateTime.MinValue;
            else if (ch.State.NextCheckAt == DateTime.MinValue)
                ch.State.NextCheckAt = CalcNextCheckAt(ch);
        }

        if (isNewDay)
        {
            settings.LastStartupCheckDate = today;
            _settingsService.SaveSettings();
        }

        _timer = new Timer(async _ =>
        {
            try { await CheckAllChannelsAsync(); }
            catch (Exception ex) { AppLogger.Log(LogMsg.CheckFailed, null, ex.Message); }
            finally { ScheduleNextTick(); }
        }, null, TimeSpan.Zero, Timeout.InfiniteTimeSpan);
        // 前回の待機処理が起こされた時点で終了できるよう、回数を先に増やしてから取り消す
        var schedulerGeneration = Interlocked.Increment(ref _schedulerGeneration);
        ReplaceSchedulerCancellation();
        _schedulerTask = Task.Run(() => RunUpcomingSchedulerAsync(schedulerGeneration));
        AppLogger.Log(LogMsg.MonitorStarted, null, AppConstants.AppVersion);
        if (quotaSuspended)
            AppLogger.Log(LogMsg.QuotaStillSuspended, null, quotaResumeAt!.Value.ToString(QuotaResumeTimeFormat));
        StatusChanged?.Invoke(!quotaSuspended);
    }

    public void Stop()
    {
        if (!_isRunning) return;
        _timer?.Dispose();
        _timer = null;
        _isRunning = false;
        // 同時に差し替えられた古い部品（破棄済み）を取り消さないよう、ロックの中で取り消す。
        // 部品は差し替えない（差し替えると、停止直後に待機へ入る処理が起こされなくなる）
        lock (_schedulerLock)
        {
            _schedulerCts.Cancel();
        }
        AppLogger.Log(LogMsg.MonitorStopped);
        StatusChanged?.Invoke(false);
    }

    public void RestartWithNewInterval()
    {
        if (!_isRunning) return;
        try { _timer?.Change(CalcAlignedDelay(), Timeout.InfiniteTimeSpan); }
        catch (ObjectDisposedException) { }
    }

    // ===== チャンネル一括チェック =====
    private async Task<bool> CheckAllChannelsAsync(bool forceAll = false)
    {
        if (Interlocked.CompareExchange(ref _isChecking, 1, 0) != 0) return false;
        try
        {
            var now = LocalNow;

            // クォータ停止中はスキップ（16:00 リセット後は自動解除）
            if (!TryResumeFromQuotaSuspension(now)) return false;
            var allChannels = _settingsService.Channels.GetEnabledChannelsSnapshot();

            // 定時全巡回（クォータリセット＋1分以降の最初のチェックで実行、起動時チェック中を除く、太平洋時間基準で1日1回）
            var utcNow          = UtcNow;
            var pacificDayKey   = AppConstants.GetQuotaDayKey(utcNow);
            var isDailyFullScan = TryBeginDailyFullScan(now, utcNow, pacificDayKey, allChannels);

            // BAN／自主削除判定のトリガー：定時全チェック、当日初回の起動時チェック（この2つはどちらか早い方で1日1回）、手動の一括チェック
            var runBanScan = isDailyFullScan || forceAll || (_isStartupCheck && _startupIsNewDay);
            if (!isDailyFullScan && _isStartupCheck && _startupIsNewDay)
            {
                // 起動時トリガー経由の場合、同日の定時全チェック（太平洋時間トリガー）での二重実行を防ぐ
                _settingsService.Settings.LastDailyFullScanDate = pacificDayKey;
                _settingsService.SaveSettings();
            }

            await RunBanScanOrRecheckAsync(runBanScan, allChannels, now);

            var dueThreshold = now.AddSeconds(DueCheckToleranceSeconds);
            var channels = allChannels
                .Where(c => !c.State.IsBanned && (forceAll || c.State.NextCheckAt <= dueThreshold))
                .ToList();

            if (channels.Count == 0)
            {
                // 巡回対象0件でも起動時チェックを終えたものとし、存在確認（BAN判定）が繰り返されないようにする
                _isStartupCheck = false;
                return true;
            }

            var label = isDailyFullScan ? "定時全チェック" : _isStartupCheck ? "起動時チェック" : "定期チェック";
            AppLogger.Log(LogMsg.CheckStarted, null, label, channels.Count, allChannels.Count);

            var tasks = channels.Select(ch => CheckChannelAsync(ch)).ToList();
            await Task.WhenAll(tasks);

            _isStartupCheck = false;
            AppLogger.Log(LogMsg.CheckCompleted, null, label);
        }
        finally
        {
            Interlocked.Exchange(ref _isChecking, 0);
        }
        return true;
    }

    /// <summary>
    /// クォータ超過による停止中かを確かめる。停止期限前なら false（巡回しない）。
    /// 期限を過ぎていれば停止を解除し、保存・記録・画面への再開通知を行って true を返す。停止中でなければそのまま true
    /// </summary>
    private bool TryResumeFromQuotaSuspension(DateTime now)
    {
        bool resumed = false;
        lock (_quotaLock)
        {
            if (_quotaSuspendedUntil.HasValue)
            {
                if (now < _quotaSuspendedUntil.Value) return false;
                _quotaSuspendedUntil = null;
                resumed = true;
            }
        }
        if (resumed)
        {
            _settingsService.MonitorState.PersistQuotaSuspension(null);
            AppLogger.Log(LogMsg.QuotaResumed);
            StatusChanged?.Invoke(true); // 再開を UI に通知
        }
        return true;
    }

    /// <summary>
    /// 定時全巡回の開始条件（クォータリセット＋1分以降・起動時チェック中でない・当日未実施）を満たせば、
    /// 実施日を保存して全チャンネルの次回チェック時刻を即時にし、true を返す
    /// </summary>
    private bool TryBeginDailyFullScan(DateTime now, DateTime utcNow, string pacificDayKey, List<ChannelInfo> allChannels)
    {
        var triggerTime = QuotaResetTimeHelper.GetTodayQuotaResetTime(utcNow).AddMinutes(DailyFullScanDelayMinutes);
        if (now >= triggerTime
            && !_isStartupCheck
            && _settingsService.Settings.LastDailyFullScanDate != pacificDayKey)
        {
            _settingsService.Settings.LastDailyFullScanDate = pacificDayKey;
            _settingsService.SaveSettings();
            foreach (var ch in allChannels)
                ch.State.NextCheckAt = DateTime.MinValue;
            return true;
        }
        return false;
    }

    /// <summary>
    /// BAN／自主削除判定を行う。判定のきっかけがあれば監視中・休眠中の全チャンネルを判定し、
    /// なければ判定済みチャンネルの解除確認だけを行う
    /// </summary>
    private async Task RunBanScanOrRecheckAsync(bool runBanScan, List<ChannelInfo> allChannels, DateTime now)
    {
        if (runBanScan)
        {
            await CheckChannelsAliveAsync(allChannels, LogMsg.ChannelListBanCheckStarted, LogMsg.ChannelListBanCheckCompleted, LogMsg.ChannelListAllAlive);
            await CheckChannelsAliveAsync(_settingsService.Channels.GetChannelsSnapshot().Where(c => c.IsDormant).ToList(), LogMsg.DormantListBanCheckStarted, LogMsg.DormantListBanCheckCompleted, LogMsg.DormantListAllAlive);
            _lastBannedRecheckAt = now;
        }
        else
        {
            await RecheckBannedChannelsAsync(allChannels, now);
        }
    }

    public void ResetNormalChannels(int newIntervalMinutes)
    {
        var nextCheckAt = LocalNow.AddMinutes(newIntervalMinutes);
        foreach (var ch in _settingsService.Channels.GetEnabledChannelsSnapshot())
        {
            var hasNormal = ch.MonitorMode == MonitorMode.Normal
                || (ch.MonitorMode == MonitorMode.Focus
                    && ch.FocusSlots.Any(s => s.IsEnabled && s.SlotMode == MonitorMode.Normal));
            if (hasNormal) ch.State.NextCheckAt = nextCheckAt;
        }
    }

    private void HandleQuotaExceeded()
    {
        DateTime resumeAt;
        lock (_quotaLock)
        {
            if (_quotaSuspendedUntil.HasValue) return; // 既に処理済み（複数並列タスクの重複呼び出し防止）

            resumeAt             = QuotaResetTimeHelper.GetNextQuotaResetTime(UtcNow);
            _quotaSuspendedUntil = resumeAt;
        }

        // ロック外で副作用を実行（デッドロック防止）
        foreach (var ch in _settingsService.Channels.GetEnabledChannelsSnapshot())
        {
            ch.State.NextCheckAt = resumeAt;
            _settingsService.Channels.UpdateChannelSilent(ch);
        }

        _settingsService.MonitorState.PersistQuotaSuspension(resumeAt);

        AppLogger.Log(LogMsg.QuotaExceeded, null, resumeAt.ToString(QuotaResumeTimeFormat));

        // UI に停止状態を通知（IsRunning は true のままなので明示的に false を送る）
        StatusChanged?.Invoke(false);

        // 画面のスレッドへ回す処理は送り口（NotificationSender）側で行う
        _notificationSender.ShowQuotaExceededNotification(resumeAt);
    }

    public void SendTestNotification() => _notificationSender.ShowTestNotification();
}
