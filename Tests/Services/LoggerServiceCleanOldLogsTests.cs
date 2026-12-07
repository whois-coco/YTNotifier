using YTNotifier.Constants;
using YTNotifier.Services;
using YTNotifier.Tests.Support;

namespace YTNotifier.Tests.Services;

/// <summary>
/// 動作ログの自動削除（LoggerService.CleanOldLogs）のテスト。
/// テスト用の一時フォルダのログフォルダに、更新日時を設定した .log ファイルを置いてから削除させる。
/// 判定に使うファイルの更新日時は実際のファイルの値（この PC のローカル時刻）のため、
/// 時計もこの PC のタイムゾーンで固定し、両者の「ローカル時刻」をそろえる。
/// </summary>
public class LoggerServiceCleanOldLogsTests : IDisposable
{
    /// <summary>保持日数の「無制限」を表す値（本体の CleanOldLogs の「-1 = 無制限」）</summary>
    private const int UnlimitedRetentionDays = -1;

    /// <summary>保持日数の「当日のみ残す」を表す値</summary>
    private const int TodayOnlyRetentionDays = 0;

    /// <summary>テストで使う保持日数（N 日）</summary>
    private const int TestRetentionDays = 7;

    /// <summary>境界から前後にずらす分数</summary>
    private const int BoundaryMarginMinutes = 30;

    /// <summary>「無制限」のテストで置く、十分に古いファイルの日数</summary>
    private const int VeryOldFileDays = 400;

    /// <summary>何も消えないときの件数・大きさ</summary>
    private const int NothingDeleted = 0;

    /// <summary>境界の前後に1件ずつ置いたときに消える件数</summary>
    private const int SingleDeleted = 1;

    /// <summary>テストのファイルに書く行数の既定値</summary>
    private const int DefaultLineCount = 1;

    /// <summary>動作ログファイルの拡張子（削除の対象になるファイルの種類）</summary>
    private const string LogFileExtension = ".log";

    /// <summary>詳細ログ（trace DB）のファイル名の接頭辞（本体はこの接頭辞のファイルも同じ保持期間で消す）</summary>
    private const string TraceFileNamePrefix = "trace_";

    /// <summary>詳細ログ（trace DB）のファイルの拡張子</summary>
    private const string TraceFileExtension = ".db";

    /// <summary>古い動作ログ1件と古い詳細ログ1件を置いたときに消える件数</summary>
    private const int DeletedLogAndTraceCount = 2;

    /// <summary>フォルダ内のファイルを拡張子で探すときのワイルドカード</summary>
    private const string FileNameWildcard = "*";

    /// <summary>テストのファイルに書く1行</summary>
    private const string LogFileContentLine = "[10:00:00] [INFO   ] テスト用のログ行";

    /// <summary>消える側のファイルの名前（拡張子なし）</summary>
    private const string OldFileName = "old";

    /// <summary>残る側のファイルの名前（拡張子なし）</summary>
    private const string KeptFileName = "kept";

    /// <summary>件数のテストで消える側のファイルの名前の接頭辞（後ろに番号を付ける）</summary>
    private const string NumberedOldFileNamePrefix = "old_";

    /// <summary>件数のテストで、消える側のファイルごとに書く行数（ファイルごとに大きさを変える）</summary>
    private static readonly int[] DeletedFileLineCounts = { 1, 2, 3 };

    /// <summary>テストの現在時刻（この PC のローカル時刻で 2026-11-25 12:00）</summary>
    private static readonly DateTime LocalNow = new(2026, 11, 25, 12, 0, 0, DateTimeKind.Local);

    private readonly TestTempDirectory _tempDirectory = new();
    private readonly LoggerService     _loggerService;
    private readonly string            _logDirectory;

    public LoggerServiceCleanOldLogsTests()
    {
        // 削除の失敗時などにログが出ても落ちないよう、共有の呼び口を登録しておく
        SharedServiceRegistration.EnsureRegistered();

        var timeProvider    = new FixedTimeProvider(new DateTimeOffset(LocalNow), TimeZoneInfo.Local);
        var settingsService = new SettingsService(_tempDirectory.Path, timeProvider);
        _loggerService = new LoggerService(settingsService, timeProvider);
        _logDirectory  = _tempDirectory.GetFilePath(AppConstants.DirLogs);
    }

    public void Dispose() => _tempDirectory.Dispose();

    [Fact]
    public void 保持日数が無制限なら何も消えない()
    {
        var oldFilePath  = CreateLogFile(OldFileName, LocalNow.AddDays(-VeryOldFileDays));
        var keptFilePath = CreateLogFile(KeptFileName, LocalNow);

        var (deleted, freedBytes) = _loggerService.CleanOldLogs(UnlimitedRetentionDays);

        Assert.Equal(NothingDeleted, deleted);
        Assert.Equal(NothingDeleted, freedBytes);
        Assert.True(File.Exists(oldFilePath));
        Assert.True(File.Exists(keptFilePath));
    }

    [Fact]
    public void 保持日数0なら今日のファイルは残り昨日以前のファイルは消える()
    {
        var todayStart        = LocalNow.Date;
        var yesterdayFilePath = CreateLogFile(OldFileName, todayStart.AddMinutes(-BoundaryMarginMinutes));
        var todayFilePath     = CreateLogFile(KeptFileName, todayStart.AddMinutes(BoundaryMarginMinutes));

        var (deleted, _) = _loggerService.CleanOldLogs(TodayOnlyRetentionDays);

        Assert.Equal(SingleDeleted, deleted);
        Assert.False(File.Exists(yesterdayFilePath));
        Assert.True(File.Exists(todayFilePath));
    }

    [Fact]
    public void 保持日数N日ならN日より古いファイルは消え新しいファイルは残る()
    {
        var retentionBoundary = LocalNow.AddDays(-TestRetentionDays);
        var olderFilePath     = CreateLogFile(OldFileName, retentionBoundary.AddMinutes(-BoundaryMarginMinutes));
        var newerFilePath     = CreateLogFile(KeptFileName, retentionBoundary.AddMinutes(BoundaryMarginMinutes));

        var (deleted, _) = _loggerService.CleanOldLogs(TestRetentionDays);

        Assert.Equal(SingleDeleted, deleted);
        Assert.False(File.Exists(olderFilePath));
        Assert.True(File.Exists(newerFilePath));
    }

    [Fact]
    public void 消した件数と大きさの合計が戻り値と一致する()
    {
        var oldFileTime   = LocalNow.AddDays(-TestRetentionDays).AddMinutes(-BoundaryMarginMinutes);
        var expectedFreed = 0L;
        for (var fileIndex = 0; fileIndex < DeletedFileLineCounts.Length; fileIndex++)
        {
            var oldFilePath = CreateLogFile(NumberedOldFileNamePrefix + fileIndex, oldFileTime, DeletedFileLineCounts[fileIndex]);
            expectedFreed += new FileInfo(oldFilePath).Length;
        }
        var keptFilePath = CreateLogFile(KeptFileName, LocalNow);

        var (deleted, freedBytes) = _loggerService.CleanOldLogs(TestRetentionDays);

        Assert.Equal(DeletedFileLineCounts.Length, deleted);
        Assert.Equal(expectedFreed, freedBytes);
        var remainingFilePath = Assert.Single(Directory.GetFiles(_logDirectory, FileNameWildcard + LogFileExtension));
        Assert.Equal(keptFilePath, remainingFilePath);
    }

    [Fact]
    public void 保持日数N日なら詳細ログのファイルもN日より古いものは消え新しいものは残る()
    {
        var retentionBoundary = LocalNow.AddDays(-TestRetentionDays);
        var olderTracePath    = CreateFile(TraceFileNamePrefix + OldFileName, TraceFileExtension, retentionBoundary.AddMinutes(-BoundaryMarginMinutes));
        var newerTracePath    = CreateFile(TraceFileNamePrefix + KeptFileName, TraceFileExtension, retentionBoundary.AddMinutes(BoundaryMarginMinutes));
        var olderLogPath      = CreateLogFile(OldFileName, retentionBoundary.AddMinutes(-BoundaryMarginMinutes));

        var (deleted, freedBytes) = _loggerService.CleanOldLogs(TestRetentionDays);

        Assert.Equal(DeletedLogAndTraceCount, deleted);
        Assert.True(freedBytes > NothingDeleted);
        Assert.False(File.Exists(olderTracePath));
        Assert.False(File.Exists(olderLogPath));
        Assert.True(File.Exists(newerTracePath));
    }

    /// <summary>ログフォルダに .log ファイルを作り、更新日時を指定した時刻にする。作ったファイルのパスを返す</summary>
    private string CreateLogFile(string baseName, DateTime lastWriteTime, int lineCount = DefaultLineCount)
        => CreateFile(baseName, LogFileExtension, lastWriteTime, lineCount);

    /// <summary>ログフォルダに指定した拡張子のファイルを作り、更新日時を指定した時刻にする。作ったファイルのパスを返す</summary>
    private string CreateFile(string baseName, string extension, DateTime lastWriteTime, int lineCount = DefaultLineCount)
    {
        var filePath = Path.Combine(_logDirectory, baseName + extension);
        File.WriteAllLines(filePath, Enumerable.Repeat(LogFileContentLine, lineCount));
        File.SetLastWriteTime(filePath, lastWriteTime);
        return filePath;
    }
}
