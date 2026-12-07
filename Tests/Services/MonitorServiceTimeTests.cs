using YTNotifier.Constants;
using YTNotifier.Models;
using YTNotifier.Services;
using YTNotifier.Tests.Support;

namespace YTNotifier.Tests.Services;

/// <summary>
/// 監視サービスの、現在時刻で変わる判断のテスト。
/// 時刻は固定した時計（日本時間）で与え、次回確認時刻（CalcNextCheckAt）と手動確認の可否（IsManualCheckAllowed）を確かめる。
/// 監視サービスはテスト用の一時フォルダの設定サービス・通知記録サービスと偽の YouTube 応答で組み立て、
/// 通知クリックの受け付け（StartToastActivation）と監視の開始（Start）は呼ばない。
/// </summary>
public class MonitorServiceTimeTests : IDisposable
{
    /// <summary>テストで設定する全体の監視間隔（分）。既定値と区別できる値にする</summary>
    private const int GlobalIntervalMinutes = 7;

    /// <summary>テストで設定する低頻度の間隔（分）。全体の監視間隔と区別できる値にする</summary>
    private const int LowFreqIntervalMinutes = 120;

    /// <summary>時間指定の枠の開始（時）</summary>
    private const int SlotStartHour = 20;

    /// <summary>時間指定の枠の開始（分）</summary>
    private const int SlotStartMinute = 0;

    /// <summary>時間指定の枠の長さ（分）。20:00〜21:00</summary>
    private const int SlotWindowMinutes = 60;

    /// <summary>時間指定の枠の中の確認間隔（分）</summary>
    private const int SlotIntervalMinutes = 3;

    /// <summary>時間指定の枠の中で「30秒間隔」を表す間隔の値</summary>
    private const int SlotFastIntervalValue = 0;

    /// <summary>枠の中の時刻を作るための、基準日の時（20:30 は 20:00〜21:00 の中）</summary>
    private const int InsideSlotHour = 20;

    /// <summary>枠の中の時刻を作るための、基準日の分</summary>
    private const int InsideSlotMinute = 30;

    /// <summary>枠の外（枠の終了後）の時刻を作るための、基準日の時（21:30 は 20:00〜21:00 の外）</summary>
    private const int AfterSlotHour = 21;

    /// <summary>枠の外（枠の終了後）の時刻を作るための、基準日の分</summary>
    private const int AfterSlotMinute = 30;

    /// <summary>0時をまたぐ枠の開始（時）。23:30〜翌0:30</summary>
    private const int MidnightSlotStartHour = 23;

    /// <summary>0時をまたぐ枠の開始（分）</summary>
    private const int MidnightSlotStartMinute = 30;

    /// <summary>0時をまたぐ枠の長さ（分）</summary>
    private const int MidnightSlotWindowMinutes = 60;

    /// <summary>0時をまたぐ枠の中にいる、基準日（水曜）の時刻の時（0:15）</summary>
    private const int AfterMidnightHour = 0;

    /// <summary>0時をまたぐ枠の中にいる、基準日（水曜）の時刻の分</summary>
    private const int AfterMidnightMinute = 15;

    /// <summary>通常の時刻を作るための、基準日の時（10:00。どの枠にも入らない）</summary>
    private const int MorningHour = 10;

    /// <summary>基準日（水曜）から次の木曜までの日数</summary>
    private const int DaysToNextThursday = 1;

    /// <summary>基準日（水曜）から次の月曜までの日数</summary>
    private const int DaysToNextMonday = 5;

    /// <summary>百分率から件数に戻すときの割る数</summary>
    private const int PercentBase = 100;

    /// <summary>境界の前後を作るときにずらすユニット数</summary>
    private const int BoundaryStepUnits = 1;

    /// <summary>
    /// 手動確認の可否を見る時刻の、基準日の時（日本時間 10:00 = UTC 1:00 = 太平洋時間で前日 17:00）。
    /// 日本時間と太平洋時間で日付が異なる時刻にして、太平洋時間で判定していることを確かめる
    /// </summary>
    private const int QuotaCheckHour = 10;

    /// <summary>クォータ日付キーの書式（AppConstants.GetQuotaDayKey と同じ書式）</summary>
    private const string QuotaDayKeyFormat = "yyyy-MM-dd";

    private const string TestChannelId = "UC_monitor_time_test";
    private const string ActiveVideoId = "active_video";

    /// <summary>基準日（2026-11-25・水曜日）</summary>
    private static readonly DateTime BaseWednesday = new(2026, 11, 25);

    /// <summary>基準日の前日（2026-11-24・火曜日）</summary>
    private static readonly DateTime PreviousTuesday = BaseWednesday.AddDays(-1);

    private readonly TestTempDirectory _tempDirectory = new();

    public MonitorServiceTimeTests()
    {
        // 設定の読み込みや保存の途中でログが出ても落ちないよう、共有の呼び口を登録しておく
        SharedServiceRegistration.EnsureRegistered();
    }

    public void Dispose() => _tempDirectory.Dispose();

    // ===== (1) 次回確認時刻（CalcNextCheckAt）=====

    [Fact]
    public void CalcNextCheckAt_通常は全体の監視間隔だけ先()
    {
        var now     = BaseWednesday.AddHours(MorningHour);
        var monitor = CreateMonitorService(now);
        var channel = CreateChannel(MonitorMode.Normal);

        Assert.Equal(now.AddMinutes(GlobalIntervalMinutes), monitor.CalcNextCheckAt(channel));
    }

    [Fact]
    public void CalcNextCheckAt_低頻度はチャンネルの低頻度間隔だけ先()
    {
        var now     = BaseWednesday.AddHours(MorningHour);
        var monitor = CreateMonitorService(now);
        var channel = CreateChannel(MonitorMode.LowFreq);
        channel.LowFreqIntervalMinutes = LowFreqIntervalMinutes;

        Assert.Equal(now.AddMinutes(LowFreqIntervalMinutes), monitor.CalcNextCheckAt(channel));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CalcNextCheckAt_配信中のライブや公開中のプレミアがあればライブ終了確認の間隔が優先される(bool isLive)
    {
        // 時間指定の枠の中（本来は3分先）でも、ライブ終了確認の間隔が優先されることを確かめる
        var now     = BaseWednesday.AddHours(InsideSlotHour).AddMinutes(InsideSlotMinute);
        var monitor = CreateMonitorService(now);
        var channel = CreateChannel(MonitorMode.Focus);
        channel.FocusSlots.Add(CreateFocusSlot(AppConstants.AllDaysMask, SlotStartHour, SlotStartMinute, SlotWindowMinutes, SlotIntervalMinutes));
        var activeEntry = new PendingVideoEntry { VideoId = ActiveVideoId, ActualStartTime = now };
        if (isLive)
        {
            channel.State.ActiveLives.Add(activeEntry);
        }
        else
        {
            channel.State.ActivePremieres.Add(activeEntry);
        }

        Assert.Equal(now.AddMinutes(MonitorService.ActiveLiveCheckIntervalMinutes), monitor.CalcNextCheckAt(channel));
    }

    [Fact]
    public void CalcNextCheckAt_時間指定の枠の中は枠の間隔だけ先()
    {
        var now     = BaseWednesday.AddHours(InsideSlotHour).AddMinutes(InsideSlotMinute);
        var monitor = CreateMonitorService(now);
        var channel = CreateChannel(MonitorMode.Focus);
        channel.FocusSlots.Add(CreateFocusSlot(AppConstants.AllDaysMask, SlotStartHour, SlotStartMinute, SlotWindowMinutes, SlotIntervalMinutes));

        Assert.Equal(now.AddMinutes(SlotIntervalMinutes), monitor.CalcNextCheckAt(channel));
    }

    [Fact]
    public void CalcNextCheckAt_時間指定の枠の中で間隔0なら30秒先()
    {
        var now     = BaseWednesday.AddHours(InsideSlotHour).AddMinutes(InsideSlotMinute);
        var monitor = CreateMonitorService(now);
        var channel = CreateChannel(MonitorMode.Focus);
        channel.FocusSlots.Add(CreateFocusSlot(AppConstants.AllDaysMask, SlotStartHour, SlotStartMinute, SlotWindowMinutes, SlotFastIntervalValue));

        Assert.Equal(now.AddSeconds(MonitorService.FocusSlotFastIntervalSeconds), monitor.CalcNextCheckAt(channel));
    }

    [Fact]
    public void CalcNextCheckAt_時間指定の枠の外は翌日の枠の開始時刻()
    {
        var now     = BaseWednesday.AddHours(AfterSlotHour).AddMinutes(AfterSlotMinute);
        var monitor = CreateMonitorService(now);
        var channel = CreateChannel(MonitorMode.Focus);
        channel.FocusSlots.Add(CreateFocusSlot(AppConstants.AllDaysMask, SlotStartHour, SlotStartMinute, SlotWindowMinutes, SlotIntervalMinutes));

        var expected = BaseWednesday.AddDays(DaysToNextThursday).AddHours(SlotStartHour).AddMinutes(SlotStartMinute);
        Assert.Equal(expected, monitor.CalcNextCheckAt(channel));
    }

    [Fact]
    public void CalcNextCheckAt_時間指定の枠の外で曜日指定なら数日先の枠の開始時刻()
    {
        var now     = BaseWednesday.AddHours(AfterSlotHour).AddMinutes(AfterSlotMinute);
        var monitor = CreateMonitorService(now);
        var channel = CreateChannel(MonitorMode.Focus);
        channel.FocusSlots.Add(CreateFocusSlot(ToDayMask(DayOfWeek.Monday), SlotStartHour, SlotStartMinute, SlotWindowMinutes, SlotIntervalMinutes));

        var expected = BaseWednesday.AddDays(DaysToNextMonday).AddHours(SlotStartHour).AddMinutes(SlotStartMinute);
        Assert.Equal(DayOfWeek.Monday, expected.DayOfWeek);
        Assert.Equal(expected, monitor.CalcNextCheckAt(channel));
    }

    [Fact]
    public void CalcNextCheckAt_0時をまたぐ枠は前日に始まった枠の中と判定される()
    {
        // 枠は火曜のみ・23:30〜翌0:30。水曜 0:15 は「火曜に始まった枠」の中にいる
        // （水曜は曜日指定に含まれないため、前日に始まった枠として判定されないと枠の外になる）
        var now     = BaseWednesday.AddHours(AfterMidnightHour).AddMinutes(AfterMidnightMinute);
        var monitor = CreateMonitorService(now);
        var channel = CreateChannel(MonitorMode.Focus);
        channel.FocusSlots.Add(CreateFocusSlot(ToDayMask(PreviousTuesday.DayOfWeek), MidnightSlotStartHour, MidnightSlotStartMinute, MidnightSlotWindowMinutes, SlotIntervalMinutes));

        Assert.Equal(DayOfWeek.Tuesday, PreviousTuesday.DayOfWeek);
        Assert.Equal(now.AddMinutes(SlotIntervalMinutes), monitor.CalcNextCheckAt(channel));
    }

    [Fact]
    public void CalcNextCheckAt_有効な枠がなければ全体の監視間隔だけ先()
    {
        var now     = BaseWednesday.AddHours(InsideSlotHour).AddMinutes(InsideSlotMinute);
        var monitor = CreateMonitorService(now);
        var channel = CreateChannel(MonitorMode.Focus);
        var disabledSlot = CreateFocusSlot(AppConstants.AllDaysMask, SlotStartHour, SlotStartMinute, SlotWindowMinutes, SlotIntervalMinutes);
        disabledSlot.IsEnabled = false;
        channel.FocusSlots.Add(disabledSlot);

        Assert.Equal(now.AddMinutes(GlobalIntervalMinutes), monitor.CalcNextCheckAt(channel));
    }

    // ===== (4) 手動確認の可否（IsManualCheckAllowed）=====

    [Fact]
    public void IsManualCheckAllowed_当日の使用量が閾値未満なら可()
    {
        var timeProvider = FixedTimeProvider.FromTokyoLocal(BaseWednesday.AddHours(QuotaCheckHour));
        var (monitor, settingsService) = CreateMonitorServiceWithSettings(timeProvider);
        var appState = settingsService.MonitorState.AppState;
        appState.TodayApiDate  = AppConstants.GetQuotaDayKey(timeProvider.GetUtcNow().UtcDateTime);
        appState.TodayApiUnits = CalcDisableThresholdUnits() - BoundaryStepUnits;

        Assert.True(monitor.IsManualCheckAllowed());
    }

    [Fact]
    public void IsManualCheckAllowed_当日の使用量が閾値以上なら不可()
    {
        var timeProvider = FixedTimeProvider.FromTokyoLocal(BaseWednesday.AddHours(QuotaCheckHour));
        var (monitor, settingsService) = CreateMonitorServiceWithSettings(timeProvider);
        var appState = settingsService.MonitorState.AppState;
        appState.TodayApiDate  = AppConstants.GetQuotaDayKey(timeProvider.GetUtcNow().UtcDateTime);
        appState.TodayApiUnits = CalcDisableThresholdUnits();

        Assert.False(monitor.IsManualCheckAllowed());
    }

    [Fact]
    public void IsManualCheckAllowed_記録の日付が太平洋時間の今日でなければ使用量0とみなされて可()
    {
        // 日本時間の今日（2026-11-25）の日付で上限まで記録されていても、太平洋時間ではまだ前日（2026-11-24）なので今日の記録ではない
        var timeProvider = FixedTimeProvider.FromTokyoLocal(BaseWednesday.AddHours(QuotaCheckHour));
        var (monitor, settingsService) = CreateMonitorServiceWithSettings(timeProvider);
        var tokyoTodayKey   = BaseWednesday.ToString(QuotaDayKeyFormat);
        var pacificTodayKey = AppConstants.GetQuotaDayKey(timeProvider.GetUtcNow().UtcDateTime);
        var appState = settingsService.MonitorState.AppState;
        appState.TodayApiDate  = tokyoTodayKey;
        appState.TodayApiUnits = ApiQuotaHelper.DailyLimit;

        // 前提：日本時間と太平洋時間で日付が異なる時刻であること
        Assert.Equal(PreviousTuesday.ToString(QuotaDayKeyFormat), pacificTodayKey);
        Assert.True(monitor.IsManualCheckAllowed());
    }

    /// <summary>手動確認が不可になり始める最小のユニット数を、実際の定数から求める</summary>
    private static int CalcDisableThresholdUnits()
        => (int)(ApiQuotaHelper.DailyLimit * ApiQuotaHelper.QuotaDisableThresholdPct / PercentBase);

    /// <summary>日本時間の指定時刻に固定した時計で監視サービスを作る（全体の監視間隔はテスト用の値にする）</summary>
    private MonitorService CreateMonitorService(DateTime tokyoLocalNow)
    {
        var (monitor, _) = CreateMonitorServiceWithSettings(FixedTimeProvider.FromTokyoLocal(tokyoLocalNow));
        return monitor;
    }

    /// <summary>テスト用の一時フォルダの設定で監視サービスを作り、設定サービスとあわせて返す</summary>
    private (MonitorService Monitor, SettingsService Settings) CreateMonitorServiceWithSettings(TimeProvider timeProvider)
    {
        // 設定サービス・通知記録サービスにも監視サービスと同じ時計を渡し、テストの「今」をそろえる
        var settingsService = new SettingsService(_tempDirectory.Path, timeProvider);
        settingsService.Load();
        settingsService.Settings.CheckIntervalMinutes = GlobalIntervalMinutes;
        var notifiedRecordService = new NotifiedRecordService(settingsService, timeProvider);
        var monitor = new MonitorService(new FakeYouTubeApiClient(), settingsService, notifiedRecordService, new FakeNotificationSender(), timeProvider);
        return (monitor, settingsService);
    }

    /// <summary>指定した監視モードのテスト用チャンネルを作る</summary>
    private static ChannelInfo CreateChannel(MonitorMode monitorMode)
    {
        return new ChannelInfo
        {
            ChannelId   = TestChannelId,
            MonitorMode = monitorMode,
            IsEnabled   = true,
        };
    }

    /// <summary>有効な時間指定（集中監視）の枠を作る</summary>
    private static FocusSlot CreateFocusSlot(int daysMask, int hour, int minute, int windowMinutes, int intervalMinutes)
    {
        return new FocusSlot
        {
            Days            = daysMask,
            Hour            = hour,
            Minute          = minute,
            WindowMinutes   = windowMinutes,
            IntervalMinutes = intervalMinutes,
            IsEnabled       = true,
            SlotMode        = MonitorMode.Focus,
        };
    }

    /// <summary>1つの曜日だけを含む曜日指定の値を作る（bit0=日曜〜bit6=土曜）</summary>
    private static int ToDayMask(DayOfWeek dayOfWeek) => 1 << (int)dayOfWeek;
}
