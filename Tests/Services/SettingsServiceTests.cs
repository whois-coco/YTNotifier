using System.Text;
using YTNotifier.Constants;
using YTNotifier.Models;
using YTNotifier.Services;
using YTNotifier.Tests.Support;

namespace YTNotifier.Tests.Services;

/// <summary>
/// 設定の保存と読み込み（SettingsService）のテスト。
/// テストごとに別の一時フォルダを保存先にした SettingsService を作る（共有の登録とは別）。
/// </summary>
public class SettingsServiceTests : IDisposable
{
    /// <summary>保存して確かめる監視間隔（分）。既定値と異なる値にする</summary>
    private const int ChangedCheckIntervalMinutes = 30;

    /// <summary>保存して確かめるログ保持日数。既定値と異なる値にする</summary>
    private const int ChangedLogRetentionDays = 7;

    private const string TestChannelId   = "UC_settings_test";
    private const string TestChannelName = "設定テスト用チャンネル";

    /// <summary>
    /// 通知方法の項目を含まない設定ファイルの内容の書式（004 より前の設定ファイルを想定）。
    /// {0} に監視間隔（分）を入れ、ファイルが実際に読み込まれたことを確かめられるようにする
    /// </summary>
    private const string ConfigJsonWithoutDisplayModeFormat = "{{\"checkIntervalMinutes\": {0}}}";

    /// <summary>通知方法に「YTNotifier内」（AppWindow）が保存された設定ファイルの内容</summary>
    private const string ConfigJsonWithAppWindowDisplayMode = "{\"notificationDisplayMode\": \"AppWindow\"}";

    private readonly TestTempDirectory _tempDirectory = new();

    public SettingsServiceTests()
    {
        // 読み込み・保存の途中でログが出ても落ちないよう、共有の呼び口を登録しておく
        SharedServiceRegistration.EnsureRegistered();
    }

    public void Dispose() => _tempDirectory.Dispose();

    [Fact]
    public void 設定値を変えて保存すると新しいサービスで読み込んでも値が残る()
    {
        var defaults = new AppSettings();
        Assert.NotEqual(ChangedCheckIntervalMinutes, defaults.CheckIntervalMinutes);
        Assert.NotEqual(ChangedLogRetentionDays, defaults.LogRetentionDays);

        var savingService = new SettingsService(_tempDirectory.Path, TimeProvider.System);
        savingService.Load();
        savingService.Settings.CheckIntervalMinutes = ChangedCheckIntervalMinutes;
        savingService.Settings.LogRetentionDays     = ChangedLogRetentionDays;
        savingService.SaveSettings();

        var loadingService = new SettingsService(_tempDirectory.Path, TimeProvider.System);
        loadingService.Load();

        Assert.Equal(ChangedCheckIntervalMinutes, loadingService.Settings.CheckIntervalMinutes);
        Assert.Equal(ChangedLogRetentionDays, loadingService.Settings.LogRetentionDays);
        Assert.False(loadingService.HasLoadFailure);
    }

    [Fact]
    public void チャンネルを追加して保存すると新しいサービスで読み込んでも残る()
    {
        var savingService = new SettingsService(_tempDirectory.Path, TimeProvider.System);
        savingService.Load();
        savingService.Channels.AddChannel(new ChannelInfo
        {
            ChannelId   = TestChannelId,
            ChannelName = TestChannelName,
        });

        var loadingService = new SettingsService(_tempDirectory.Path, TimeProvider.System);
        loadingService.Load();

        var loadedChannel = Assert.Single(loadingService.Channels.GetChannelsSnapshot());
        Assert.Equal(TestChannelId, loadedChannel.ChannelId);
        Assert.Equal(TestChannelName, loadedChannel.ChannelName);
        Assert.False(loadingService.HasLoadFailure);
    }

    [Fact]
    public void 保存先が空でも例外にならず既定値で読み込まれる()
    {
        var defaults = new AppSettings();
        var service  = new SettingsService(_tempDirectory.Path, TimeProvider.System);

        var exception = Record.Exception(() => service.Load());

        Assert.Null(exception);
        Assert.False(service.HasLoadFailure);
        Assert.Equal(defaults.CheckIntervalMinutes, service.Settings.CheckIntervalMinutes);
        Assert.Equal(defaults.LogRetentionDays, service.Settings.LogRetentionDays);
        Assert.Empty(service.Channels.GetChannelsSnapshot());
        Assert.Empty(service.Channels.Categories);
    }

    [Fact]
    public void 通知方法の項目がない設定ファイルを読み込むと通知方法はトーストになる()
    {
        WriteConfigFile(string.Format(ConfigJsonWithoutDisplayModeFormat, ChangedCheckIntervalMinutes));
        var service = new SettingsService(_tempDirectory.Path, TimeProvider.System);

        service.Load();

        Assert.False(service.HasLoadFailure);
        Assert.Equal(ChangedCheckIntervalMinutes, service.Settings.CheckIntervalMinutes);
        Assert.Equal(NotificationDisplayMode.Toast, service.Settings.NotificationDisplayMode);
    }

    [Fact]
    public void 通知方法にAppWindowが保存された設定ファイルを読み込むとAppWindowのまま変わらない()
    {
        WriteConfigFile(ConfigJsonWithAppWindowDisplayMode);
        var service = new SettingsService(_tempDirectory.Path, TimeProvider.System);

        service.Load();

        Assert.False(service.HasLoadFailure);
        Assert.Equal(NotificationDisplayMode.AppWindow, service.Settings.NotificationDisplayMode);
    }

    /// <summary>一時フォルダの設定ファイル（conf フォルダ内）に指定の内容を書く</summary>
    private void WriteConfigFile(string content)
    {
        var confDirectory = Path.Combine(_tempDirectory.Path, AppConstants.DirConf);
        Directory.CreateDirectory(confDirectory);
        File.WriteAllText(Path.Combine(confDirectory, AppConstants.FileConfig), content, Encoding.UTF8);
    }
}
