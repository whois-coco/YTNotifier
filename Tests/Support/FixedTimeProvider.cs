namespace YTNotifier.Tests.Support;

/// <summary>
/// 現在時刻とタイムゾーンを固定したテスト用の時計。
/// 監視サービスなど、TimeProvider で現在時刻を受け取る処理に渡す。
/// 時刻は自然には進まず、日付の切り替わりなどを確かめるときだけ Advance でテストから進める。
/// </summary>
internal sealed class FixedTimeProvider : TimeProvider
{
    /// <summary>日本時間のタイムゾーンID（Windows の名前）</summary>
    private const string TokyoTimeZoneId = "Tokyo Standard Time";

    private DateTimeOffset        _utcNow;
    private readonly TimeZoneInfo _localTimeZone;

    /// <summary>日本時間のタイムゾーン</summary>
    public static TimeZoneInfo TokyoTimeZone { get; } = TimeZoneInfo.FindSystemTimeZoneById(TokyoTimeZoneId);

    /// <summary>指定した UTC 時刻とタイムゾーンで固定した時計を作る</summary>
    public FixedTimeProvider(DateTimeOffset utcNow, TimeZoneInfo localTimeZone)
    {
        _utcNow        = utcNow.ToUniversalTime();
        _localTimeZone = localTimeZone;
    }

    /// <summary>日本時間の壁時計の時刻（年月日時分秒）で固定した時計を作る</summary>
    public static FixedTimeProvider FromTokyoLocal(DateTime tokyoLocalTime)
    {
        var unspecifiedTime = DateTime.SpecifyKind(tokyoLocalTime, DateTimeKind.Unspecified);
        var utcTime         = TimeZoneInfo.ConvertTimeToUtc(unspecifiedTime, TokyoTimeZone);
        return new FixedTimeProvider(new DateTimeOffset(utcTime), TokyoTimeZone);
    }

    /// <summary>固定している時刻を、指定した長さだけ先へ進める</summary>
    public void Advance(TimeSpan amount)
    {
        _utcNow = _utcNow.Add(amount);
    }

    public override DateTimeOffset GetUtcNow() => _utcNow;

    public override TimeZoneInfo LocalTimeZone => _localTimeZone;
}
