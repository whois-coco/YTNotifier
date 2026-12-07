using YTNotifier.Constants;
using YTNotifier.Services;

namespace YTNotifier.Tests.Services;

/// <summary>
/// クォータのリセット時刻（QuotaResetTimeHelper）とクォータの日付（AppConstants.GetQuotaDayKey）のテスト。
/// 現在時刻は UTC で指定し、太平洋時間の0時（夏時間・冬時間）を基準に切り替わることを確かめる。
/// </summary>
public class QuotaResetTimeTests
{
    /// <summary>太平洋時間のタイムゾーンID（Windows の名前）</summary>
    private const string PacificTimeZoneId = "Pacific Standard Time";

    /// <summary>クォータ日付キーの書式（AppConstants.GetQuotaDayKey と同じ書式）</summary>
    private const string QuotaDayKeyFormat = "yyyy-MM-dd";

    /// <summary>夏時間（PDT）の UTC との差（時間）。太平洋時間の0時は UTC 7:00</summary>
    private const int DaylightUtcOffsetHours = 7;

    /// <summary>冬時間（PST）の UTC との差（時間）。太平洋時間の0時は UTC 8:00</summary>
    private const int StandardUtcOffsetHours = 8;

    /// <summary>「今」とする UTC の時（夏時間・冬時間どちらでも、太平洋時間で同じ日の早朝になる）</summary>
    private const int NowUtcHour = 12;

    /// <summary>次回のリセットが何日後か</summary>
    private const int NextResetDays = 1;

    /// <summary>前日を表す日数のずれ</summary>
    private const int PreviousDayOffsetDays = -1;

    /// <summary>境界の直前を作るときにずらす秒数</summary>
    private const int BoundaryStepSeconds = 1;

    /// <summary>夏時間中の日付（2026-07-15）</summary>
    private static readonly DateTime DaylightDate = new(2026, 7, 15);

    /// <summary>冬時間中の日付（2026-01-15）</summary>
    private static readonly DateTime StandardDate = new(2026, 1, 15);

    /// <summary>日付の切り替わりを確かめる日付（2026-11-25・冬時間）</summary>
    private static readonly DateTime DayKeyDate = new(2026, 11, 25);

    private static readonly TimeZoneInfo PacificTimeZone = TimeZoneInfo.FindSystemTimeZoneById(PacificTimeZoneId);

    [Fact]
    public void GetTodayQuotaResetTime_夏時間では太平洋時間の0時に当たる()
    {
        var utcNow = CreateUtc(DaylightDate.AddHours(NowUtcHour));

        var resetTime = QuotaResetTimeHelper.GetTodayQuotaResetTime(utcNow);

        Assert.Equal(DaylightDate.AddHours(DaylightUtcOffsetHours), resetTime.ToUniversalTime());
        Assert.Equal(DaylightDate, ToPacific(resetTime));
    }

    [Fact]
    public void GetTodayQuotaResetTime_冬時間では太平洋時間の0時に当たる()
    {
        var utcNow = CreateUtc(StandardDate.AddHours(NowUtcHour));

        var resetTime = QuotaResetTimeHelper.GetTodayQuotaResetTime(utcNow);

        Assert.Equal(StandardDate.AddHours(StandardUtcOffsetHours), resetTime.ToUniversalTime());
        Assert.Equal(StandardDate, ToPacific(resetTime));
    }

    [Fact]
    public void GetNextQuotaResetTime_夏時間では翌日の太平洋時間の0時に当たる()
    {
        var utcNow       = CreateUtc(DaylightDate.AddHours(NowUtcHour));
        var expectedDate = DaylightDate.AddDays(NextResetDays);

        var resetTime = QuotaResetTimeHelper.GetNextQuotaResetTime(utcNow);

        Assert.Equal(expectedDate.AddHours(DaylightUtcOffsetHours), resetTime.ToUniversalTime());
        Assert.Equal(expectedDate, ToPacific(resetTime));
    }

    [Fact]
    public void GetNextQuotaResetTime_冬時間では翌日の太平洋時間の0時に当たる()
    {
        var utcNow       = CreateUtc(StandardDate.AddHours(NowUtcHour));
        var expectedDate = StandardDate.AddDays(NextResetDays);

        var resetTime = QuotaResetTimeHelper.GetNextQuotaResetTime(utcNow);

        Assert.Equal(expectedDate.AddHours(StandardUtcOffsetHours), resetTime.ToUniversalTime());
        Assert.Equal(expectedDate, ToPacific(resetTime));
    }

    [Fact]
    public void GetQuotaDayKey_太平洋時間の0時の直前は前日の日付()
    {
        var pacificMidnightUtc = CreateUtc(DayKeyDate.AddHours(StandardUtcOffsetHours));
        var utcNow             = pacificMidnightUtc.AddSeconds(-BoundaryStepSeconds);

        var dayKey = AppConstants.GetQuotaDayKey(utcNow);

        Assert.Equal(DayKeyDate.AddDays(PreviousDayOffsetDays).ToString(QuotaDayKeyFormat), dayKey);
    }

    [Fact]
    public void GetQuotaDayKey_太平洋時間の0時ちょうどで当日の日付に切り替わる()
    {
        var utcNow = CreateUtc(DayKeyDate.AddHours(StandardUtcOffsetHours));

        var dayKey = AppConstants.GetQuotaDayKey(utcNow);

        Assert.Equal(DayKeyDate.ToString(QuotaDayKeyFormat), dayKey);
    }

    /// <summary>年月日時分秒を UTC の時刻として扱う</summary>
    private static DateTime CreateUtc(DateTime dateTime) => DateTime.SpecifyKind(dateTime, DateTimeKind.Utc);

    /// <summary>ローカル時刻（このPCのタイムゾーン）で返されたリセット時刻を、太平洋時間の時刻に直す</summary>
    private static DateTime ToPacific(DateTime localTime)
        => TimeZoneInfo.ConvertTimeFromUtc(localTime.ToUniversalTime(), PacificTimeZone);
}
