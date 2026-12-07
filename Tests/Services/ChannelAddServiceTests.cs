using YTNotifier.Models;
using YTNotifier.Services;
using YTNotifier.Tests.Support;

namespace YTNotifier.Tests.Services;

/// <summary>チャンネル追加の設定反映と使用量の見込み（ChannelAddService）のテスト</summary>
public class ChannelAddServiceTests : IDisposable
{
    /// <summary>見込みを確かめるときの監視間隔（分）。上限を超えやすいよう最短にする</summary>
    private const int EstimateIntervalMinutes = 1;

    /// <summary>既存チャンネルが少なく、警告なしになる想定の件数</summary>
    private const int FewExistingChannelCount = 0;

    /// <summary>
    /// 既存チャンネルが多く、超過になる想定の件数。
    /// 間隔1分では1チャンネルあたり 1440 + 2 × 10 = 1460 ユニット/日なので、追加分と合わせて上限 10,000 を超える
    /// </summary>
    private const int ManyExistingChannelCount = 10;

    private const string NewChannelId            = "UC_add_test_new";
    private const string ExistingChannelIdPrefix = "UC_add_test_existing_";

    private readonly TestTempDirectory _tempDirectory = new();

    public ChannelAddServiceTests()
    {
        // 保存の途中でログが出ても落ちないよう、共有の呼び口を登録しておく
        SharedServiceRegistration.EnsureRegistered();
    }

    public void Dispose() => _tempDirectory.Dispose();

    [Fact]
    public void ApplySettings_休眠で追加すると通知がすべてオフで時間帯指定もすべて無効()
    {
        var channel  = new ChannelInfo { ChannelId = NewChannelId };
        var settings = new ChannelAddSettings
        {
            IsDormant   = true,
            NotifyVideo = true,
            NotifyShort = true,
            NotifyLive  = true,
            FocusSlots  = CreateSlotsForAllKinds(isEnabled: true),
        };

        ChannelAddService.ApplySettings(channel, settings);

        Assert.False(channel.NotifyVideo);
        Assert.False(channel.NotifyShort);
        Assert.False(channel.NotifyLive);
        Assert.NotEmpty(channel.FocusSlots);
        Assert.All(channel.FocusSlots, slot => Assert.False(slot.IsEnabled));
    }

    [Theory]
    [InlineData(true,  false, true)]
    [InlineData(false, true,  false)]
    [InlineData(true,  true,  true)]
    [InlineData(false, false, false)]
    public void ApplySettings_時間帯指定の有効無効が種別ごとの通知のオンオフと一致する(bool notifyVideo, bool notifyShort, bool notifyLive)
    {
        var channel  = new ChannelInfo { ChannelId = NewChannelId };
        var settings = new ChannelAddSettings
        {
            IsDormant   = false,
            NotifyVideo = notifyVideo,
            NotifyShort = notifyShort,
            NotifyLive  = notifyLive,
            // 反映前の状態に引きずられていないことを確かめるため、通知の逆の値で作っておく
            FocusSlots  = new List<FocusSlot>
            {
                new() { NotifyKind = VideoKind.Video, IsEnabled = !notifyVideo },
                new() { NotifyKind = VideoKind.Short, IsEnabled = !notifyShort },
                new() { NotifyKind = VideoKind.Live,  IsEnabled = !notifyLive },
            },
        };

        ChannelAddService.ApplySettings(channel, settings);

        Assert.Equal(notifyVideo, channel.NotifyVideo);
        Assert.Equal(notifyShort, channel.NotifyShort);
        Assert.Equal(notifyLive,  channel.NotifyLive);
        Assert.Equal(notifyVideo, channel.FocusSlots.Single(slot => slot.NotifyKind == VideoKind.Video).IsEnabled);
        Assert.Equal(notifyShort, channel.FocusSlots.Single(slot => slot.NotifyKind == VideoKind.Short).IsEnabled);
        Assert.Equal(notifyLive,  channel.FocusSlots.Single(slot => slot.NotifyKind == VideoKind.Live).IsEnabled);
    }

    [Theory]
    [InlineData(FewExistingChannelCount)]
    [InlineData(ManyExistingChannelCount)]
    public void EstimateQuotaAfterAdd_警告の段階がApiQuotaHelperで直接計算したものと一致する(int existingChannelCount)
    {
        var settingsService = new SettingsService(_tempDirectory.Path, TimeProvider.System);
        settingsService.Load();
        settingsService.Settings.CheckIntervalMinutes = EstimateIntervalMinutes;
        for (var channelIndex = 0; channelIndex < existingChannelCount; channelIndex++)
        {
            settingsService.Channels.AddChannel(new ChannelInfo { ChannelId = ExistingChannelIdPrefix + channelIndex });
        }

        var newChannel = new ChannelInfo { ChannelId = NewChannelId };

        var expectedChannels = settingsService.Channels.GetChannelsSnapshot();
        expectedChannels.Add(newChannel);
        var expectedDailyUnits   = ApiQuotaHelper.EstimateTotalDailyUnits(EstimateIntervalMinutes, expectedChannels);
        var expectedWarningLevel = ApiQuotaHelper.EvaluateQuotaWarning(expectedDailyUnits);

        var estimate = ChannelAddService.EstimateQuotaAfterAdd(newChannel, settingsService);

        Assert.Equal(expectedWarningLevel, estimate.WarningLevel);
        Assert.Equal(expectedDailyUnits, estimate.DailyUnits);
        // 見込みの計算では追加前のチャンネル一覧が変わらないこと
        Assert.Equal(existingChannelCount, settingsService.Channels.GetChannelsSnapshot().Count);
    }

    [Fact]
    public void EstimateQuotaAfterAdd_既存チャンネルが多いと超過になる()
    {
        var settingsService = new SettingsService(_tempDirectory.Path, TimeProvider.System);
        settingsService.Load();
        settingsService.Settings.CheckIntervalMinutes = EstimateIntervalMinutes;
        for (var channelIndex = 0; channelIndex < ManyExistingChannelCount; channelIndex++)
        {
            settingsService.Channels.AddChannel(new ChannelInfo { ChannelId = ExistingChannelIdPrefix + channelIndex });
        }

        var estimate = ChannelAddService.EstimateQuotaAfterAdd(new ChannelInfo { ChannelId = NewChannelId }, settingsService);

        Assert.Equal(QuotaWarningLevel.Exceeded, estimate.WarningLevel);
        Assert.True(estimate.RecommendedIntervalMinutes >= EstimateIntervalMinutes);
    }

    /// <summary>動画・ショート・ライブの3種別分の時間帯指定を作る</summary>
    private static List<FocusSlot> CreateSlotsForAllKinds(bool isEnabled)
    {
        return new List<FocusSlot>
        {
            new() { NotifyKind = VideoKind.Video, IsEnabled = isEnabled },
            new() { NotifyKind = VideoKind.Short, IsEnabled = isEnabled },
            new() { NotifyKind = VideoKind.Live,  IsEnabled = isEnabled },
        };
    }
}
