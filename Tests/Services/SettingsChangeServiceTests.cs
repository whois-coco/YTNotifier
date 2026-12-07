using YTNotifier.Models;
using YTNotifier.Services;
using YTNotifier.Tests.Support;

namespace YTNotifier.Tests.Services;

/// <summary>
/// 画面からの設定変更（SettingsChangeService）と、使用量に応じた監視間隔の自動調整（QuotaIntervalService）のテスト。
/// 設定サービスはテストごとに別の一時フォルダを保存先にし、監視サービスは固定した時計（日本時間）・偽の YouTube 応答・偽の通知の送り口で組み立てる。
/// 監視の開始（Start）は呼ばないため、タイマーの再設定は行われない。
/// </summary>
public class SettingsChangeServiceTests : IDisposable
{
    /// <summary>変更後の監視間隔（分）。既定値と異なる値にする</summary>
    private const int ChangedIntervalMinutes = 30;

    /// <summary>
    /// 上限を超える設定を作るときの監視間隔（分）。最短にする。
    /// 間隔1分では1チャンネルあたり 1440 + 2 × 10 = 1460 ユニット/日
    /// </summary>
    private const int OverLimitIntervalMinutes = 1;

    /// <summary>上限を超える設定を作るときのチャンネル数（間隔1分で上限 10,000 を超える件数）</summary>
    private const int OverLimitChannelCount = 10;

    /// <summary>上限を超えない設定を作るときのチャンネル数（間隔1分でも上限に収まる件数）</summary>
    private const int WithinLimitChannelCount = 1;

    /// <summary>次回チェック時刻を維持するチャンネルの、変更前の次回チェック時刻を現在時刻から何分後にするか</summary>
    private const int KeptNextCheckMinutesAhead = 5;

    /// <summary>保存して読み直すテスト用の APIキー</summary>
    private const string TestApiKey = "test-api-key-for-settings-change";

    private const string ChannelIdPrefix  = "UC_settings_change_test_";
    private const string NormalChannelId  = "UC_settings_change_normal";
    private const string KeptChannelId    = "UC_settings_change_kept";

    /// <summary>テストの現在時刻（日本時間 2026-11-25 10:00）</summary>
    private static readonly DateTime TokyoNow = new(2026, 11, 25, 10, 0, 0);

    private readonly TestTempDirectory _tempDirectory = new();
    private readonly FixedTimeProvider _timeProvider  = FixedTimeProvider.FromTokyoLocal(TokyoNow);
    private readonly SettingsService   _settingsService;
    private readonly MonitorService    _monitor;

    public SettingsChangeServiceTests()
    {
        // 設定の保存や変更の記録でログが出ても落ちないよう、共有の呼び口を登録しておく
        SharedServiceRegistration.EnsureRegistered();

        // 設定サービス・通知記録サービスにも監視サービスと同じ固定した時計を渡し、テストの「今」をそろえる
        _settingsService = new SettingsService(_tempDirectory.Path, _timeProvider);
        _settingsService.Load();
        var notifiedRecordService = new NotifiedRecordService(_settingsService, _timeProvider);
        _monitor = new MonitorService(new FakeYouTubeApiClient(), _settingsService, notifiedRecordService, new FakeNotificationSender(), _timeProvider);
    }

    public void Dispose() => _tempDirectory.Dispose();

    // ===== (1) 設定値の変更（Apply）=====

    [Fact]
    public void Apply_設定値が変わり保存の印が立つ()
    {
        var changedValue = !new AppSettings().NoCategoryMode;
        _settingsService.ClearDirty();

        SettingsChangeService.Apply(_settingsService, settings => settings.NoCategoryMode = changedValue, LogMsg.SettingNoCategoryMode, AppLogger.OnOffText(changedValue));

        Assert.Equal(changedValue, _settingsService.Settings.NoCategoryMode);
        Assert.True(_settingsService.IsDirty);
    }

    // ===== (1-2) 画面の状態としての設定値の変更（ApplyUiState）=====

    [Fact]
    public void ApplyUiState_保存の印を付ける指定なら設定値が変わり保存の印が立つ()
    {
        var changedValue = !new AppSettings().CompactMode;
        _settingsService.ClearDirty();

        SettingsChangeService.ApplyUiState(_settingsService, settings => settings.CompactMode = changedValue, markDirty: true);

        Assert.Equal(changedValue, _settingsService.Settings.CompactMode);
        Assert.True(_settingsService.IsDirty);
    }

    [Fact]
    public void ApplyUiState_保存の印を付けない指定なら設定値は変わるが保存の印は立たない()
    {
        var changedValue = !new AppSettings().SidebarCollapsed;
        _settingsService.ClearDirty();

        SettingsChangeService.ApplyUiState(_settingsService, settings => settings.SidebarCollapsed = changedValue, markDirty: false);

        Assert.Equal(changedValue, _settingsService.Settings.SidebarCollapsed);
        Assert.False(_settingsService.IsDirty);
    }

    // ===== (2) 監視間隔の変更（ChangeCheckInterval）=====

    [Fact]
    public void ChangeCheckInterval_監視間隔が変わり設定ファイルにすぐ書かれる()
    {
        Assert.NotEqual(ChangedIntervalMinutes, new AppSettings().CheckIntervalMinutes);

        SettingsChangeService.ChangeCheckInterval(ChangedIntervalMinutes, _settingsService, _monitor, LogMsg.SettingCheckInterval);

        Assert.Equal(ChangedIntervalMinutes, _settingsService.Settings.CheckIntervalMinutes);
        var loadingService = new SettingsService(_tempDirectory.Path, _timeProvider);
        loadingService.Load();
        Assert.Equal(ChangedIntervalMinutes, loadingService.Settings.CheckIntervalMinutes);
    }

    [Fact]
    public void ChangeCheckInterval_通常監視のチャンネルの次回チェック時刻が新しい間隔に合わせて変わる()
    {
        var normalChannel = AddNormalChannel(NormalChannelId);

        SettingsChangeService.ChangeCheckInterval(ChangedIntervalMinutes, _settingsService, _monitor, LogMsg.SettingCheckInterval);

        Assert.Equal(TokyoNow.AddMinutes(ChangedIntervalMinutes), normalChannel.State.NextCheckAt);
    }

    [Fact]
    public void ChangeCheckInterval_維持を指定したチャンネルの次回チェック時刻は元のまま()
    {
        var normalChannel = AddNormalChannel(NormalChannelId);
        var keptChannel   = AddNormalChannel(KeptChannelId);
        var keptNextCheckAt = TokyoNow.AddMinutes(KeptNextCheckMinutesAhead);
        keptChannel.State.NextCheckAt = keptNextCheckAt;

        SettingsChangeService.ChangeCheckInterval(ChangedIntervalMinutes, _settingsService, _monitor, LogMsg.QuotaRiskAdjusted, keepNextCheckOf: keptChannel);

        Assert.Equal(keptNextCheckAt, keptChannel.State.NextCheckAt);
        // 維持を指定していないチャンネルは新しい間隔に合わせて変わる
        Assert.Equal(TokyoNow.AddMinutes(ChangedIntervalMinutes), normalChannel.State.NextCheckAt);
    }

    // ===== (3) 使用量に応じた監視間隔の自動調整（QuotaIntervalService）=====

    [Fact]
    public void AdjustIntervalIfOverLimit_上限を超える設定では推奨間隔に変わりtrue()
    {
        var changedChannel = AddChannels(OverLimitChannelCount);
        _settingsService.Settings.CheckIntervalMinutes = OverLimitIntervalMinutes;
        var (safe, recommended) = ApiQuotaHelper.ValidateInterval(OverLimitIntervalMinutes, _settingsService.Channels.GetChannelsSnapshot());
        Assert.False(safe);
        Assert.NotEqual(OverLimitIntervalMinutes, recommended);

        var adjusted = QuotaIntervalService.AdjustIntervalIfOverLimit(changedChannel, _settingsService, _monitor);

        Assert.True(adjusted);
        Assert.Equal(recommended, _settingsService.Settings.CheckIntervalMinutes);
    }

    [Fact]
    public void AdjustIntervalIfOverLimit_上限を超えない設定では変わらずfalse()
    {
        var changedChannel = AddChannels(WithinLimitChannelCount);
        _settingsService.Settings.CheckIntervalMinutes = OverLimitIntervalMinutes;
        var (safe, _) = ApiQuotaHelper.ValidateInterval(OverLimitIntervalMinutes, _settingsService.Channels.GetChannelsSnapshot());
        Assert.True(safe);

        var adjusted = QuotaIntervalService.AdjustIntervalIfOverLimit(changedChannel, _settingsService, _monitor);

        Assert.False(adjusted);
        Assert.Equal(OverLimitIntervalMinutes, _settingsService.Settings.CheckIntervalMinutes);
    }

    // ===== (4) APIキーの保存（SaveApiKey）=====

    [Fact]
    public void SaveApiKey_設定の値が変わり暗号化ファイルから同じキーが読める()
    {
        SettingsChangeService.SaveApiKey(TestApiKey, _settingsService);

        Assert.Equal(TestApiKey, _settingsService.Settings.ApiKey);
        Assert.Equal(TestApiKey, ApiKeyService.Load(_settingsService.ConfDir));
    }

    /// <summary>通常監視の有効なチャンネルを1件追加し、追加したチャンネルを返す</summary>
    private ChannelInfo AddNormalChannel(string channelId)
    {
        var channel = new ChannelInfo
        {
            ChannelId   = channelId,
            MonitorMode = MonitorMode.Normal,
            IsEnabled   = true,
        };
        _settingsService.Channels.AddChannel(channel);
        return channel;
    }

    /// <summary>通常監視の有効なチャンネルを指定件数追加し、最後に追加したチャンネルを返す</summary>
    private ChannelInfo AddChannels(int channelCount)
    {
        ChannelInfo? lastChannel = null;
        for (var channelIndex = 0; channelIndex < channelCount; channelIndex++)
        {
            lastChannel = AddNormalChannel(ChannelIdPrefix + channelIndex);
        }
        return lastChannel!;
    }
}
