using System.Text;
using YTNotifier.Constants;
using YTNotifier.Models;
using YTNotifier.Services;
using YTNotifier.Tests.Support;

namespace YTNotifier.Tests.Services;

/// <summary>
/// 設定の読み込み（SettingsService.Load）で、保存ファイルが壊れていたときのテスト。
/// テストごとに別の一時フォルダを保存先にした SettingsService を作り、壊れたファイルを置いてから読み込む。
/// エラー記録は共有の登録で一時フォルダへ切り替えたものを読み、テストごとに固有の文字列で自分の記録を見分ける。
/// </summary>
public class SettingsServiceLoadFailureTests : IDisposable
{
    /// <summary>
    /// 設定ファイルの読み込み失敗がエラー記録に書かれるときの種別の表記
    /// （SettingsFileStore の保存エラーの接頭辞「SaveError:」＋ SettingsService の文脈名「LoadSettings」を角括弧で囲んだもの）
    /// </summary>
    private const string LoadSettingsFailureKind = "[SaveError:LoadSettings]";

    /// <summary>
    /// チャンネル一覧の読み込み失敗がエラー記録に書かれるときの種別の表記
    /// （SettingsFileStore の保存エラーの接頭辞「SaveError:」＋ ChannelStore の文脈名「LoadChannels」を角括弧で囲んだもの）
    /// </summary>
    private const string LoadChannelsFailureKind = "[SaveError:LoadChannels]";

    /// <summary>壊れたファイルの控えの名前で、元の名前の後ろに付く文字列（SettingsFileStore の命名「元の名前.broken_日時」）</summary>
    private const string BrokenCopyNameSuffix = ".broken_";

    /// <summary>壊れたファイルの控えを探すときの、日時部分を表すワイルドカード</summary>
    private const string BrokenCopyTimestampWildcard = "*";

    /// <summary>テストごとに固有の文字列を作るときの接頭辞</summary>
    private const string UniqueTokenPrefix = "broken_marker_";

    /// <summary>固有の文字列に付ける GUID の書式（区切りなしの32文字）</summary>
    private const string UniqueTokenGuidFormat = "N";

    /// <summary>設定ファイル用の壊れた内容の書式。{0} の項目の値が欠けた JSON（読み取りの失敗理由に項目名が含まれる）</summary>
    private const string BrokenObjectJsonFormat = "{{\"{0}\": }}";

    /// <summary>チャンネル一覧用の壊れた内容の書式。{0} の項目の値が欠けた JSON の配列（読み取りの失敗理由に項目名が含まれる）</summary>
    private const string BrokenArrayJsonFormat = "[{{\"{0}\": }}]";

    private readonly TestTempDirectory _tempDirectory = new();

    /// <summary>このテストだけが書く固有の文字列（壊れた内容に埋め込み、エラー記録から自分の行を見分ける）</summary>
    private readonly string _uniqueToken = UniqueTokenPrefix + Guid.NewGuid().ToString(UniqueTokenGuidFormat);

    public SettingsServiceLoadFailureTests()
    {
        // 共有の登録（エラー記録の書き込み先の切り替えを含む）はアセンブリ読み込み時に自動で済んでいる。
        // このテストがその切り替えに依存することを明示するため、ここでも呼んでおく（2回目以降は何もしない）
        SharedServiceRegistration.EnsureRegistered();
    }

    public void Dispose() => _tempDirectory.Dispose();

    [Fact]
    public void 設定ファイルが壊れていると既定値で読み込まれ控えとエラー記録が残る()
    {
        var defaults      = new AppSettings();
        var service       = new SettingsService(_tempDirectory.Path, TimeProvider.System);
        var configPath    = GetConfFilePath(AppConstants.FileConfig);
        var brokenContent = string.Format(BrokenObjectJsonFormat, _uniqueToken);
        File.WriteAllText(configPath, brokenContent, Encoding.UTF8);

        var exception = Record.Exception(() => service.Load());

        Assert.Null(exception);
        Assert.True(service.HasLoadFailure);
        Assert.Equal(defaults.CheckIntervalMinutes, service.Settings.CheckIntervalMinutes);
        Assert.Equal(defaults.LogRetentionDays, service.Settings.LogRetentionDays);
        AssertBrokenCopyRemains(AppConstants.FileConfig, brokenContent);
        Assert.True(SharedServiceRegistration.CrashLogHasLineContaining(LoadSettingsFailureKind, _uniqueToken));
    }

    [Fact]
    public void チャンネル一覧のファイルが壊れているとチャンネル0件で読み込まれ控えとエラー記録が残る()
    {
        var service       = new SettingsService(_tempDirectory.Path, TimeProvider.System);
        var channelsPath  = GetConfFilePath(AppConstants.FileChannels);
        var brokenContent = string.Format(BrokenArrayJsonFormat, _uniqueToken);
        File.WriteAllText(channelsPath, brokenContent, Encoding.UTF8);

        var exception = Record.Exception(() => service.Load());

        Assert.Null(exception);
        Assert.True(service.HasLoadFailure);
        Assert.Empty(service.Channels.GetChannelsSnapshot());
        AssertBrokenCopyRemains(AppConstants.FileChannels, brokenContent);
        Assert.True(SharedServiceRegistration.CrashLogHasLineContaining(LoadChannelsFailureKind, _uniqueToken));
    }

    [Fact]
    public void 設定ファイルの中身が空だと壊れている場合と同じく既定値で読み込まれ控えとエラー記録が残る()
    {
        var defaults   = new AppSettings();
        var service    = new SettingsService(_tempDirectory.Path, TimeProvider.System);
        var configPath = GetConfFilePath(AppConstants.FileConfig);
        File.WriteAllText(configPath, string.Empty, Encoding.UTF8);

        // 空の内容を破損として扱うときの失敗理由は、本体の読み取り処理から直接得る（文言を書き写さない）
        var emptyContentMessage = Assert.Throws<InvalidDataException>(
            () => SettingsFileStore.DeserializeRequired<AppSettings>(string.Empty)).Message;

        var exception = Record.Exception(() => service.Load());

        Assert.Null(exception);
        Assert.True(service.HasLoadFailure);
        Assert.Equal(defaults.CheckIntervalMinutes, service.Settings.CheckIntervalMinutes);
        Assert.Equal(defaults.LogRetentionDays, service.Settings.LogRetentionDays);
        AssertBrokenCopyRemains(AppConstants.FileConfig, string.Empty);
        Assert.True(SharedServiceRegistration.CrashLogHasLineContaining(LoadSettingsFailureKind, emptyContentMessage));
    }

    /// <summary>一時フォルダ内の設定フォルダにあるファイルの絶対パスを返す</summary>
    private string GetConfFilePath(string fileName)
        => Path.Combine(_tempDirectory.Path, AppConstants.DirConf, fileName);

    /// <summary>壊れたファイルの控え（元の名前.broken_日時）が同じフォルダに1つだけあり、中身が元と同じことを確かめる</summary>
    private void AssertBrokenCopyRemains(string originalFileName, string expectedContent)
    {
        var confDirectory = Path.Combine(_tempDirectory.Path, AppConstants.DirConf);
        var searchPattern = originalFileName + BrokenCopyNameSuffix + BrokenCopyTimestampWildcard;

        var brokenCopyPath = Assert.Single(Directory.GetFiles(confDirectory, searchPattern));
        Assert.Equal(expectedContent, File.ReadAllText(brokenCopyPath, Encoding.UTF8));
    }
}
