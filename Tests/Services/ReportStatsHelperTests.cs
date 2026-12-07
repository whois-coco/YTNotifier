using YTNotifier.Constants;
using YTNotifier.Models;
using YTNotifier.Services;

namespace YTNotifier.Tests.Services;

/// <summary>
/// レポートの集計の補助（ReportStatsHelper）のテスト。
/// 直近の活動の合計（SumRecentActivity）に今日の日付を渡し、合計に含まれる日の範囲を確かめる。
/// 範囲の端は実際の定数（AppConstants.ReportDays）から求める。
/// </summary>
public class ReportStatsHelperTests
{
    /// <summary>今日の記録の通知件数（各記録を2の累乗で区別し、どれが合計に入ったか分かるようにする）</summary>
    private const int TodayNotificationCount = 1;

    /// <summary>範囲の最も古い日（今日を含めて ReportDays 日目）の記録の通知件数</summary>
    private const int OldestIncludedNotificationCount = 2;

    /// <summary>範囲の1日前（ReportDays 日前）の記録の通知件数。合計に含まれない</summary>
    private const int ExcludedNotificationCount = 4;

    /// <summary>今日の記録の起動時間（秒）</summary>
    private const int TodayUptimeSeconds = 10;

    /// <summary>範囲の最も古い日の記録の起動時間（秒）</summary>
    private const int OldestIncludedUptimeSeconds = 20;

    /// <summary>範囲の1日前の記録の起動時間（秒）。合計に含まれない</summary>
    private const int ExcludedUptimeSeconds = 40;

    /// <summary>範囲の最も古い日が今日から何日前か（今日を含めて ReportDays 日分のため ReportDays - 1）</summary>
    private const int OldestIncludedDaysAgo = AppConstants.ReportDays - 1;

    /// <summary>テストで今日とする日付</summary>
    private static readonly DateTime LocalToday = new(2026, 11, 25);

    [Fact]
    public void SumRecentActivity_今日を含む直近の日数分だけが合計されそれより古い記録は含まれない()
    {
        var history = new List<DailyActivityRecord>
        {
            CreateRecord(LocalToday, TodayNotificationCount, TodayUptimeSeconds),
            CreateRecord(LocalToday.AddDays(-OldestIncludedDaysAgo), OldestIncludedNotificationCount, OldestIncludedUptimeSeconds),
            CreateRecord(LocalToday.AddDays(-AppConstants.ReportDays), ExcludedNotificationCount, ExcludedUptimeSeconds),
        };

        var (notificationCount, uptimeSeconds) = ReportStatsHelper.SumRecentActivity(history, LocalToday);

        Assert.Equal(TodayNotificationCount + OldestIncludedNotificationCount, notificationCount);
        Assert.Equal(TodayUptimeSeconds + OldestIncludedUptimeSeconds, uptimeSeconds);
    }

    /// <summary>指定した日付の活動記録を作る（日付キーは本体の変換で作る）</summary>
    private static DailyActivityRecord CreateRecord(DateTime date, int notificationCount, int uptimeSeconds)
    {
        return new DailyActivityRecord
        {
            Date              = ReportStatsHelper.ToDateKey(date),
            NotificationCount = notificationCount,
            UptimeSeconds     = uptimeSeconds,
        };
    }
}
