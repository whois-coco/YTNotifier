using YTNotifier.Constants;
using YTNotifier.Services;
using YTNotifier.Tests.Support;

namespace YTNotifier.Tests.Services;

/// <summary>
/// 使用量の記録（UsageStatsStore）の、日付の切り替わりと古い記録の整理のテスト。
/// 時刻は固定した時計（日本時間）で与え、日付をまたぐときはテストから時計を進める。
/// 設定サービスはテスト用の一時フォルダを保存先にして、同じ時計を渡して作る。
/// 期待する日付キーは本体の計算（AppConstants.GetQuotaDayKey・ReportStatsHelper.ToDateKey）から求める。
/// </summary>
public class UsageStatsStoreTests : IDisposable
{
    /// <summary>1回目に加算するユニット数</summary>
    private const int FirstUnits = 5;

    /// <summary>2回目に加算するユニット数（1回目と区別できる値にする）</summary>
    private const int SecondUnits = 3;

    /// <summary>太平洋時間の0時をまたぐために時計を進める時間（時）</summary>
    private const int CrossPacificMidnightHours = 1;

    /// <summary>1日分進めるときの日数</summary>
    private const int OneDay = 1;

    /// <summary>日付をまたぐ前に要約（Gemini）を呼び出す回数</summary>
    private const int GeminiRequestsBeforeMidnight = 2;

    /// <summary>日付をまたいだ後の要約（Gemini）の呼び出し回数</summary>
    private const int GeminiRequestsAfterMidnight = 1;

    /// <summary>通知件数を加算する回数</summary>
    private const int NotificationAddCount = 2;

    /// <summary>
    /// テストの開始時刻（日本時間 2026-11-25 16:30 = UTC 7:30 = 太平洋標準時で前日 23:30）。
    /// 太平洋時間の0時の少し前で、日本時間（ローカル日付）とクォータ日付が異なる時刻にする
    /// </summary>
    private static readonly DateTime TokyoStart = new(2026, 11, 25, 16, 30, 0);

    private readonly TestTempDirectory _tempDirectory = new();
    private readonly FixedTimeProvider _timeProvider  = FixedTimeProvider.FromTokyoLocal(TokyoStart);
    private readonly SettingsService   _settingsService;

    public UsageStatsStoreTests()
    {
        // 設定の読み込みや保存の途中でログが出ても落ちないよう、共有の呼び口を登録しておく
        SharedServiceRegistration.EnsureRegistered();

        _settingsService = new SettingsService(_tempDirectory.Path, _timeProvider);
        _settingsService.Load();
    }

    public void Dispose() => _tempDirectory.Dispose();

    [Fact]
    public void 同じ日に加算すると当日の使用量に積み上がる()
    {
        _settingsService.UsageStats.AddApiUnits(FirstUnits);
        _settingsService.UsageStats.AddApiUnits(SecondUnits);

        var appState = _settingsService.MonitorState.AppState;
        Assert.Equal(FirstUnits + SecondUnits, appState.TodayApiUnits);
        Assert.Equal(CurrentQuotaDayKey(), appState.TodayApiDate);
    }

    [Fact]
    public void 太平洋時間の0時をまたいでから加算すると前日分が履歴に残り当日分は新しい加算分だけになる()
    {
        var previousQuotaDayKey = CurrentQuotaDayKey();
        _settingsService.UsageStats.AddApiUnits(FirstUnits);

        AdvanceAcrossPacificMidnight();
        _settingsService.UsageStats.AddApiUnits(SecondUnits);

        var appState = _settingsService.MonitorState.AppState;
        Assert.Equal(SecondUnits, appState.TodayApiUnits);
        Assert.Equal(CurrentQuotaDayKey(), appState.TodayApiDate);

        var previousRecord = Assert.Single(_settingsService.UsageStats.GetReportHistorySnapshot().ApiUsage);
        Assert.Equal(previousQuotaDayKey, previousRecord.Date);
        Assert.Equal(FirstUnits, previousRecord.NormalUnits);
    }

    [Fact]
    public void 要約の呼び出し回数は日付をまたぐと0から数え直す()
    {
        for (var requestIndex = 0; requestIndex < GeminiRequestsBeforeMidnight; requestIndex++)
        {
            _settingsService.UsageStats.AddGeminiRequest();
        }
        var appState = _settingsService.MonitorState.AppState;
        Assert.Equal(GeminiRequestsBeforeMidnight, appState.TodayGeminiRequests);

        AdvanceAcrossPacificMidnight();
        _settingsService.UsageStats.AddGeminiRequest();

        Assert.Equal(GeminiRequestsAfterMidnight, appState.TodayGeminiRequests);
        Assert.Equal(CurrentQuotaDayKey(), appState.TodayGeminiRequestDate);
    }

    [Fact]
    public void 通知件数はローカル日付の今日の記録に加算される()
    {
        var localTodayKey = CurrentLocalDateKey();
        // ローカル日付とクォータ日付が異なる時刻で、ローカル日付の方が使われることを確かめる
        Assert.NotEqual(CurrentQuotaDayKey(), localTodayKey);

        for (var addIndex = 0; addIndex < NotificationAddCount; addIndex++)
        {
            _settingsService.UsageStats.AddNotificationCount();
        }

        var todayRecord = Assert.Single(_settingsService.UsageStats.GetReportHistorySnapshot().Activity);
        Assert.Equal(localTodayKey, todayRecord.Date);
        Assert.Equal(NotificationAddCount, todayRecord.NotificationCount);
    }

    [Fact]
    public void API使用量の履歴の整理で保持日数より古い記録が消える()
    {
        // 1日目に加算し、2日目の加算で1日目が履歴に入る
        var firstDayKey = CurrentQuotaDayKey();
        _settingsService.UsageStats.AddApiUnits(FirstUnits);
        _timeProvider.Advance(TimeSpan.FromDays(OneDay));
        var secondDayKey = CurrentQuotaDayKey();
        _settingsService.UsageStats.AddApiUnits(SecondUnits);
        Assert.Contains(_settingsService.UsageStats.GetReportHistorySnapshot().ApiUsage, record => record.Date == firstDayKey);

        // 2日目から保持日数だけ進めて加算すると、2日目が履歴に入り、保持日数より古い1日目は消える
        _timeProvider.Advance(TimeSpan.FromDays(AppConstants.ReportDays));
        _settingsService.UsageStats.AddApiUnits(FirstUnits);

        var remainingRecord = Assert.Single(_settingsService.UsageStats.GetReportHistorySnapshot().ApiUsage);
        Assert.Equal(secondDayKey, remainingRecord.Date);
    }

    [Fact]
    public void 活動の履歴の整理で保持日数より古い記録が消える()
    {
        var firstDayKey = CurrentLocalDateKey();
        _settingsService.UsageStats.AddNotificationCount();
        _timeProvider.Advance(TimeSpan.FromDays(OneDay));
        var secondDayKey = CurrentLocalDateKey();
        _settingsService.UsageStats.AddNotificationCount();
        Assert.Contains(_settingsService.UsageStats.GetReportHistorySnapshot().Activity, record => record.Date == firstDayKey);

        // 2日目から保持日数だけ進めると、2日目はちょうど保持日数前で残り、1日目は消える
        _timeProvider.Advance(TimeSpan.FromDays(AppConstants.ReportDays));
        var lastDayKey = CurrentLocalDateKey();
        _settingsService.UsageStats.AddNotificationCount();

        var remainingKeys = _settingsService.UsageStats.GetReportHistorySnapshot().Activity
            .Select(record => record.Date)
            .OrderBy(dateKey => dateKey, StringComparer.Ordinal)
            .ToList();
        Assert.Equal(new[] { secondDayKey, lastDayKey }, remainingKeys);
    }

    /// <summary>太平洋時間の0時をまたぐまで時計を進める（またいだことも確かめる）</summary>
    private void AdvanceAcrossPacificMidnight()
    {
        var keyBefore = CurrentQuotaDayKey();
        _timeProvider.Advance(TimeSpan.FromHours(CrossPacificMidnightHours));
        Assert.NotEqual(keyBefore, CurrentQuotaDayKey());
    }

    /// <summary>時計の現在時刻でのクォータ日付キー（太平洋時間の日付）</summary>
    private string CurrentQuotaDayKey()
        => AppConstants.GetQuotaDayKey(_timeProvider.GetUtcNow().UtcDateTime);

    /// <summary>時計の現在時刻でのローカル日付の日付キー</summary>
    private string CurrentLocalDateKey()
        => ReportStatsHelper.ToDateKey(_timeProvider.GetLocalNow().DateTime);
}
