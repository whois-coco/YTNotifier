using YTNotifier.Constants;
using YTNotifier.Models;
using YTNotifier.Services;

namespace YTNotifier.Tests.Services;

/// <summary>API使用量の見込み計算（ApiQuotaHelper）のテスト</summary>
public class ApiQuotaHelperTests
{
    /// <summary>百分率の基準値</summary>
    private const double FullPercent = 100.0;

    /// <summary>百分率から件数に戻すときの割る数</summary>
    private const int PercentBase = 100;

    /// <summary>境界の前後を作るときにずらすユニット数</summary>
    private const int BoundaryStepUnits = 1;

    /// <summary>上限に遠く及ばない少ないチャンネル数</summary>
    private const int FewChannelCount = 1;

    /// <summary>安全と判定される想定の監視間隔（分）。少ないチャンネル数では上限に遠く及ばない</summary>
    private const int SafeIntervalMinutes = 5;

    /// <summary>上限を超えさせるための監視間隔（分）</summary>
    private const int OverLimitIntervalMinutes = 1;

    /// <summary>
    /// 上限を超えさせるためのチャンネル数。
    /// 間隔1分では1チャンネルあたり 1440 + 2 × 10 = 1460 ユニット/日なので、10件で上限 10,000 を超える
    /// </summary>
    private const int OverLimitChannelCount = 10;

    /// <summary>チャンネル数の単調性を確かめる範囲（生存確認の区切り何回分まで見るか）</summary>
    private const int BanCheckChunkRepeatCount = 3;

    /// <summary>テスト用チャンネルIDの接頭辞</summary>
    private const string TestChannelIdPrefix = "UC_quota_test_";

    [Fact]
    public void ToDailyLimitPercent_上限ちょうどは100パーセント()
    {
        var percent = ApiQuotaHelper.ToDailyLimitPercent(ApiQuotaHelper.DailyLimit);

        Assert.Equal(FullPercent, percent);
    }

    [Fact]
    public void ToDailyLimitPercent_0ユニットは0パーセント()
    {
        var percent = ApiQuotaHelper.ToDailyLimitPercent(0);

        Assert.Equal(0.0, percent);
    }

    [Fact]
    public void EvaluateQuotaWarning_低警告の境界の直前は警告なし()
    {
        var cautionStartUnits = CalcCautionStartUnits();

        Assert.Equal(QuotaWarningLevel.None, ApiQuotaHelper.EvaluateQuotaWarning(cautionStartUnits - BoundaryStepUnits));
    }

    [Fact]
    public void EvaluateQuotaWarning_低警告の境界ちょうどは注意()
    {
        var cautionStartUnits = CalcCautionStartUnits();

        Assert.Equal(QuotaWarningLevel.Caution, ApiQuotaHelper.EvaluateQuotaWarning(cautionStartUnits));
    }

    [Fact]
    public void EvaluateQuotaWarning_上限ちょうどは超過ではなく注意()
    {
        Assert.Equal(QuotaWarningLevel.Caution, ApiQuotaHelper.EvaluateQuotaWarning(ApiQuotaHelper.DailyLimit));
    }

    [Fact]
    public void EvaluateQuotaWarning_上限を1でも超えると超過()
    {
        Assert.Equal(QuotaWarningLevel.Exceeded, ApiQuotaHelper.EvaluateQuotaWarning(ApiQuotaHelper.DailyLimit + BoundaryStepUnits));
    }

    [Fact]
    public void ValidateInterval_チャンネルが少なければ安全で間隔はそのまま()
    {
        var channels = CreateNormalChannels(FewChannelCount);

        var (safe, recommendedMinutes) = ApiQuotaHelper.ValidateInterval(SafeIntervalMinutes, channels);

        Assert.True(safe);
        Assert.Equal(SafeIntervalMinutes, recommendedMinutes);
    }

    [Fact]
    public void ValidateInterval_チャンネルがなければ安全()
    {
        var (safe, recommendedMinutes) = ApiQuotaHelper.ValidateInterval(SafeIntervalMinutes, new List<ChannelInfo>());

        Assert.True(safe);
        Assert.Equal(SafeIntervalMinutes, recommendedMinutes);
    }

    [Fact]
    public void ValidateInterval_超過する場合は安全でなく推奨間隔が現在の間隔以上()
    {
        var channels = CreateNormalChannels(OverLimitChannelCount);

        // 前提：この条件で本当に上限を超えていること
        Assert.True(ApiQuotaHelper.EstimateTotalDailyUnits(OverLimitIntervalMinutes, channels) > ApiQuotaHelper.DailyLimit);

        var (safe, recommendedMinutes) = ApiQuotaHelper.ValidateInterval(OverLimitIntervalMinutes, channels);

        Assert.False(safe);
        Assert.True(recommendedMinutes >= OverLimitIntervalMinutes);
    }

    [Fact]
    public void EstimateDailyUnitsForBanCheck_通常のチャンネル数を増やしても見込みが減らない()
    {
        var maxChannelCount = YouTubeConstants.BanCheckChunkSize * BanCheckChunkRepeatCount;
        var previousUnits   = ApiQuotaHelper.EstimateDailyUnitsForBanCheck(0, 0);

        for (var channelCount = 1; channelCount <= maxChannelCount; channelCount++)
        {
            var currentUnits = ApiQuotaHelper.EstimateDailyUnitsForBanCheck(channelCount, 0);
            Assert.True(currentUnits >= previousUnits, $"チャンネル数 {channelCount} で見込みが減った");
            previousUnits = currentUnits;
        }
    }

    [Fact]
    public void EstimateDailyUnitsForBanCheck_休眠のチャンネル数を増やしても見込みが減らない()
    {
        var maxChannelCount = YouTubeConstants.BanCheckChunkSize * BanCheckChunkRepeatCount;
        var previousUnits   = ApiQuotaHelper.EstimateDailyUnitsForBanCheck(0, 0);

        for (var channelCount = 1; channelCount <= maxChannelCount; channelCount++)
        {
            var currentUnits = ApiQuotaHelper.EstimateDailyUnitsForBanCheck(0, channelCount);
            Assert.True(currentUnits >= previousUnits, $"休眠チャンネル数 {channelCount} で見込みが減った");
            previousUnits = currentUnits;
        }
    }

    /// <summary>注意（低警告）になり始める最小のユニット数を、実際の定数から求める</summary>
    private static int CalcCautionStartUnits()
        => ApiQuotaHelper.DailyLimit * ApiQuotaHelper.QuotaWarnLowThresholdPct / PercentBase;

    /// <summary>通常モード・有効・休眠でないチャンネルを指定数だけ作る</summary>
    private static List<ChannelInfo> CreateNormalChannels(int channelCount)
    {
        return Enumerable.Range(0, channelCount)
            .Select(channelIndex => new ChannelInfo
            {
                ChannelId   = TestChannelIdPrefix + channelIndex,
                MonitorMode = MonitorMode.Normal,
                IsEnabled   = true,
                IsDormant   = false,
            })
            .ToList();
    }
}
