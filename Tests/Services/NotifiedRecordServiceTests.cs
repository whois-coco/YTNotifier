using System.Globalization;
using YTNotifier.Models;
using YTNotifier.Services;
using YTNotifier.Tests.Support;

namespace YTNotifier.Tests.Services;

/// <summary>
/// 通知済みの記録（NotifiedRecordService）の、現在時刻で変わる動作のテスト。
/// 時刻は固定した時計（日本時間）で与え、保持期限の判定・期限切れ行の整理・記録時に書く日時を確かめる。
/// 記録ファイルはテスト用の一時フォルダの設定サービスの conf フォルダに作られる。
/// </summary>
public class NotifiedRecordServiceTests : IDisposable
{
    /// <summary>保持期限の境界から前後にずらす分数（記録の日時は秒単位で書かれるため、それより十分大きくする）</summary>
    private const int BoundaryMarginMinutes = 1;

    /// <summary>読み込み前に記録ファイルにある行数（期限切れ1件＋期限内1件）</summary>
    private const int RecordedLineCountBeforeLoad = 2;

    /// <summary>
    /// 日時を「yyyy-MM-ddTHH:mm:ss」の形で文字列にする標準の書式指定（並べ替え可能な形式）。
    /// 記録ファイルの日時の書き方と同じ形で、期待する文字列を作るために使う
    /// </summary>
    private const string SortableDateTimeFormat = "s";

    /// <summary>期限切れにする記録の動画ID</summary>
    private const string ExpiredVideoId = "expired_video";

    /// <summary>期限内にする記録の動画ID</summary>
    private const string KeptVideoId = "kept_video";

    /// <summary>記録時の日時を確かめる動画ID</summary>
    private const string RecordedVideoId = "recorded_video";

    /// <summary>テストの現在時刻（日本時間 2026-11-25 10:00:30。秒まで書かれることを確かめるため秒を0にしない）</summary>
    private static readonly DateTime TokyoNow = new(2026, 11, 25, 10, 0, 30);

    private readonly TestTempDirectory _tempDirectory = new();
    private readonly SettingsService   _settingsService;

    public NotifiedRecordServiceTests()
    {
        // 読み込みの途中でログが出ても落ちないよう、共有の呼び口を登録しておく
        SharedServiceRegistration.EnsureRegistered();

        // 通知記録サービスが設定サービスから使うのは保存先フォルダだけのため、設定サービスには実際の時刻を渡す
        _settingsService = new SettingsService(_tempDirectory.Path, TimeProvider.System);
    }

    public void Dispose() => _tempDirectory.Dispose();

    [Fact]
    public void 保持日数を少し過ぎた記録は通知済みとみなされず少し手前の記録は通知済みとみなされる()
    {
        RecordExpiredAndKeptVideos();

        var loadingService = CreateService(TokyoNow);
        loadingService.Load();

        Assert.False(loadingService.IsNotified(ExpiredVideoId, VideoKind.Video, isUpcoming: false));
        Assert.True(loadingService.IsNotified(KeptVideoId, VideoKind.Video, isUpcoming: false));
    }

    [Fact]
    public void 期限切れの記録があると読み込み時にファイルが書き直されて期限切れの行が消える()
    {
        RecordExpiredAndKeptVideos();
        var linesBeforeLoad = ReadHistoryLines();
        Assert.Equal(RecordedLineCountBeforeLoad, linesBeforeLoad.Length);

        var loadingService = CreateService(TokyoNow);
        loadingService.Load();

        var remainingLine = Assert.Single(ReadHistoryLines());
        Assert.Contains(KeptVideoId, remainingLine, StringComparison.Ordinal);
        Assert.DoesNotContain(ExpiredVideoId, remainingLine, StringComparison.Ordinal);
    }

    [Fact]
    public void 記録すると固定した時刻がファイルに書かれる()
    {
        var recordingService = CreateService(TokyoNow);

        recordingService.Record(RecordedVideoId, VideoKind.Video, isUpcoming: false);

        var recordedLine = Assert.Single(ReadHistoryLines());
        var expectedTimestampText = TokyoNow.ToString(SortableDateTimeFormat, CultureInfo.InvariantCulture);
        Assert.StartsWith(expectedTimestampText, recordedLine, StringComparison.Ordinal);
        Assert.Contains(RecordedVideoId, recordedLine, StringComparison.Ordinal);
    }

    /// <summary>
    /// 保持期限を少し過ぎた時刻に1件、少し手前の時刻に1件を記録する。
    /// 記録の行は本体の書き方で作らせ、テスト側で行の形式を書き写さない
    /// </summary>
    private void RecordExpiredAndKeptVideos()
    {
        var retentionBoundary = TokyoNow.AddDays(-NotifiedRecordService.RetentionDays);

        var expiredRecorder = CreateService(retentionBoundary.AddMinutes(-BoundaryMarginMinutes));
        expiredRecorder.Record(ExpiredVideoId, VideoKind.Video, isUpcoming: false);

        var keptRecorder = CreateService(retentionBoundary.AddMinutes(BoundaryMarginMinutes));
        keptRecorder.Record(KeptVideoId, VideoKind.Video, isUpcoming: false);
    }

    /// <summary>日本時間の指定時刻に固定した時計で通知記録サービスを作る（記録ファイルはテスト用の一時フォルダ内）</summary>
    private NotifiedRecordService CreateService(DateTime tokyoLocalNow)
        => new(_settingsService, FixedTimeProvider.FromTokyoLocal(tokyoLocalNow));

    /// <summary>
    /// 記録ファイルの全行を読む。ファイル名は本体の内部の値のため書き写さず、
    /// 通知記録サービスだけが書き込む conf フォルダ内の唯一のファイルとして見つける
    /// </summary>
    private string[] ReadHistoryLines()
    {
        var historyPath = Assert.Single(Directory.GetFiles(_settingsService.ConfDir));
        return File.ReadAllLines(historyPath)
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .ToArray();
    }
}
