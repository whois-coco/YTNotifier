namespace YTNotifier.Models;

/// <summary>API使用量の見込みに対する警告の段階</summary>
public enum QuotaWarningLevel
{
    /// <summary>警告なし</summary>
    None,
    /// <summary>注意（上限に対して QuotaWarnLowThresholdPct 以上）</summary>
    Caution,
    /// <summary>超過（1日の上限を超える）</summary>
    Exceeded,
}

/// <summary>チャンネルを追加した場合のAPI使用量の見込み</summary>
public sealed class ChannelAddQuotaEstimate
{
    public int DailyUnits { get; init; }
    public double Percent { get; init; }
    public QuotaWarningLevel WarningLevel { get; init; }
    /// <summary>超過時の推奨監視間隔（分）。超過でなければ現在の間隔</summary>
    public int RecommendedIntervalMinutes { get; init; }
}
