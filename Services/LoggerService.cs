using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Application = System.Windows.Application;
using YTNotifier.Constants;
using YTNotifier.Models;

namespace YTNotifier.Services;

public class LoggerService
{
    /// <summary>登録前に使われたときの例外の文言</summary>
    private const string NotRegisteredMessage = "ログサービスは起動処理で登録される前に使われました";

    /// <summary>2回目の登録をしようとしたときの例外の文言</summary>
    private const string AlreadyRegisteredMessage = "ログサービスはすでに登録されています";

    private static LoggerService? _instance;

    /// <summary>アプリ全体で使うログサービス。起動処理で登録される</summary>
    public static LoggerService Instance
        => _instance ?? throw new InvalidOperationException(NotRegisteredMessage);

    /// <summary>起動処理から1回だけ呼び、アプリ全体で使うログサービスを登録する</summary>
    internal static void RegisterInstance(LoggerService instance)
    {
        if (_instance != null) throw new InvalidOperationException(AlreadyRegisteredMessage);
        _instance = instance;
    }

    public ObservableCollection<LogEntry> Entries { get; } = new();
    public ObservableCollection<LogEntry> TodayEntries { get; } = new();
    private readonly SettingsService _settingsService;
    private readonly string _logDir;
    private readonly object _fileLock = new();
    private Microsoft.Data.Sqlite.SqliteConnection? _debugConn;
    private DateTime _debugDbDate = DateTime.MinValue;
    private readonly object _dbLock = new();
    private const int MaxUiEntries      = 200;
    private const int MaxTodayEntries   = 1000;
    private const int MaxErrorEntries   = 500;

    /// <summary>ログ行として成立する最短の長さ（"[HH:mm:ss] [LEVEL  ]" を含む最短の行長）</summary>
    private const int MinLogLineLength = 20;

    /// <summary>当日ログとして保持中の日付。コンストラクタで現在のローカル日付を入れる</summary>
    private DateTime _currentLogDate;

    /// <summary>現在時刻の取得元。アプリ本体は実際の時刻（TimeProvider.System）、テストでは固定した時計を渡す</summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 現在のローカル時刻。実際の時刻を直接読んでいたときと同じく、ローカル時刻の印（DateTimeKind.Local）を付けて返す
    /// </summary>
    private DateTime LocalNow => DateTime.SpecifyKind(_timeProvider.GetLocalNow().DateTime, DateTimeKind.Local);

    /// <summary>動作ログファイル名に使う日付書式</summary>
    private const string LogFileDateFormat = "yyyy-MM-dd";

    /// <summary>動作ログファイルの拡張子</summary>
    private const string LogFileExtension = ".log";

    /// <summary>詳細ログ（trace DB）のファイル名の頭の部分</summary>
    private const string TraceDbFilePrefix = "trace_";

    /// <summary>詳細ログ（trace DB）のファイル名に使う日付書式</summary>
    private const string TraceDbFileDateFormat = "yyyyMMdd";

    /// <summary>詳細ログ（trace DB）のファイルの拡張子</summary>
    private const string TraceDbFileExtension = ".db";

    /// <summary>ファイル名の探し方で「任意の文字列」を表すワイルドカード</summary>
    private const string FileNameWildcard = "*";

    /// <summary>動作ログファイルを探す形（"*.log"）</summary>
    private const string LogFileSearchPattern = FileNameWildcard + LogFileExtension;

    /// <summary>詳細ログ（trace DB）のファイルを探す形（"trace_*.db"）</summary>
    private const string TraceDbFileSearchPattern = TraceDbFilePrefix + FileNameWildcard + TraceDbFileExtension;

    /// <summary>0時ちょうどの発火を避けるための余裕（秒）。日付が確実に切り替わった後に発火させる</summary>
    private const int DayRollMarginSeconds = 1;

    /// <summary>TodayEntries の末尾から数えて、まだファイルへ出力していない件数（UIスレッドでのみ更新する）</summary>
    private int _unsavedEntryCount;

    private DispatcherTimer? _dayRollTimer;

    /// <summary>エラー記録ファイルに残す種別名：起動時の当日ログ読み込みの失敗</summary>
    private const string TodayLogLoadFailedKind = "当日ログの読み込みに失敗";

    /// <summary>エラー記録ファイルに残す種別名：古いログの自動削除の失敗</summary>
    private const string OldLogDeleteFailedKind = "古いログの削除に失敗";

    /// <summary>古いログの削除失敗の本文書式（{0}=失敗件数、{1}=最初の失敗の原因）</summary>
    private const string OldLogDeleteFailedMessageFormat = "{0}件（最初の原因: {1}）";

    /// <summary>エラー記録ファイルに残す種別名：詳細ログ（trace DB）の書き込みの失敗</summary>
    private const string DebugDbWriteFailedKind = "詳細ログの書き込みに失敗";

    /// <summary>詳細ログの書き込み失敗を記録済みか（0=未記録、1=記録済み）。起動中に1回だけ記録するために使う</summary>
    private int _debugDbWriteFailureRecorded = 0;

    internal LoggerService(SettingsService settingsService, TimeProvider timeProvider)
    {
        _settingsService = settingsService;
        _timeProvider    = timeProvider;
        _currentLogDate  = LocalNow.Date;
        _logDir = Path.Combine(_settingsService.AppDataDir, AppConstants.DirLogs);
        Directory.CreateDirectory(_logDir);
        LoadTodayLogFile();
    }

    private void LoadTodayLogFile()
    {
        try
        {
            var today = LocalNow.Date;
            var path = BuildLogFilePath(today);
            if (!File.Exists(path)) return;
            var lines = File.ReadAllLines(path);
            var start = Math.Max(0, lines.Length - MaxTodayEntries);
            for (var lineIndex = start; lineIndex < lines.Length; lineIndex++)
            {
                var entry = ParseLogLine(lines[lineIndex], today);
                if (entry != null) TodayEntries.Add(entry);
            }
        }
        catch (Exception ex)
        {
            CrashLogWriter.WriteLine(TodayLogLoadFailedKind, ex.Message);
        }
    }

    /// <summary>指定日付の動作ログファイル（.log）のパスを返す</summary>
    private string BuildLogFilePath(DateTime date)
    {
        return Path.Combine(_logDir, date.ToString(LogFileDateFormat) + LogFileExtension);
    }

    private static LogEntry? ParseLogLine(string line, DateTime date)
    {
        // フォーマット: [HH:mm:ss] [LEVEL  ] [channelName] message
        //          or: [HH:mm:ss] [LEVEL  ] message
        if (line.Length < MinLogLineLength || line[0] != '[') return null;
        var timeEnd = line.IndexOf(']');
        if (timeEnd < 0) return null;
        if (!TimeSpan.TryParse(line[1..timeEnd], out var time)) return null;

        var rest = line[(timeEnd + 2)..];
        if (rest.Length == 0 || rest[0] != '[') return null;
        var levelEnd = rest.IndexOf(']');
        if (levelEnd < 0) return null;
        var levelStr = rest[1..levelEnd].Trim();
        rest = rest.Length > levelEnd + 2 ? rest[(levelEnd + 2)..] : string.Empty;

        string? channelName = null;
        string message = rest;
        if (rest.StartsWith('['))
        {
            var chEnd = rest.IndexOf(']');
            if (chEnd > 0) { channelName = rest[1..chEnd]; message = rest.Length > chEnd + 2 ? rest[(chEnd + 2)..] : string.Empty; }
        }

        var level = levelStr switch
        {
            "SYSTEM"  => LogLevel.System,
            "INFO"    => LogLevel.Info,
            "WARNING" => LogLevel.Warning,
            "ERROR"   => LogLevel.Error,
            "DEBUG"   => LogLevel.Debug,
            _         => LogLevel.Info
        };
        return new LogEntry { Timestamp = date + time, Level = level, Message = message, ChannelName = channelName };
    }

    /// <summary>現在時刻のログ項目を作る</summary>
    private LogEntry CreateEntry(string message, LogLevel level, string? channelName)
    {
        return new LogEntry
        {
            Timestamp   = LocalNow,
            Level       = level,
            Message     = message,
            ChannelName = channelName
        };
    }

    public void Log(string message, LogLevel level, string? channelName, LogCategory category)
    {
        var entry = CreateEntry(message, level, channelName);

        WriteToDebugDb(entry, category);
        if (level == LogLevel.Debug) return;

        Application.Current?.Dispatcher.InvokeAsync(() =>
        {
            // 中間リスト不要：逆順インデックスで直接削除
            if (!string.IsNullOrEmpty(channelName))
            {
                for (int entryIndex = Entries.Count - 1; entryIndex >= 0; entryIndex--)
                    if (Entries[entryIndex].ChannelName == channelName) Entries.RemoveAt(entryIndex);
            }
            else
            {
                for (int entryIndex = Entries.Count - 1; entryIndex >= 0; entryIndex--)
                    if (string.IsNullOrEmpty(Entries[entryIndex].ChannelName) && Entries[entryIndex].Message == message) Entries.RemoveAt(entryIndex);
            }

            Entries.Add(entry);

            while (Entries.Count > MaxUiEntries)
                Entries.RemoveAt(0);

            // 当日ログ（全件・重複削除なし・上限付き）
            RollLogDateIfAdvanced(entry.Timestamp);
            TodayEntries.Add(entry);
            _unsavedEntryCount++;
            // 上限超過で先頭を削除する前に、削除される行が未出力ならファイルへ書き出す（黙って失われるのを防ぐ）
            if (TodayEntries.Count > MaxTodayEntries && _unsavedEntryCount >= TodayEntries.Count)
            {
                try { AppendUnsavedEntriesToFile(_currentLogDate); }
                catch { /* ログ処理の中のためログは出さず、そのまま削除へ進む */ }
            }
            while (TodayEntries.Count > MaxTodayEntries)
                TodayEntries.RemoveAt(0);
        });
    }

    public void System(string msg, string? ch, LogCategory cat)
        => Log(msg, LogLevel.System, ch, cat);
    public void Info(string msg, string? ch, LogCategory cat)
        => Log(msg, LogLevel.Info, ch, cat);
    public void Debug(string msg, string? ch, LogCategory cat)
        => Log(msg, LogLevel.Debug, ch, cat);
    public void Warning(string msg, string? ch, LogCategory cat)
    {
        Log(msg, LogLevel.Warning, ch, cat);
        LogError(msg, LogLevel.Warning, ch);
    }
    public void Error(string msg, string? ch, LogCategory cat)
    {
        Log(msg, LogLevel.Error, ch, cat);
        LogError(msg, LogLevel.Error, ch);
    }

    private static string FormatLogLine(LogEntry entry)
    {
        var line = $"[{entry.Timestamp:HH:mm:ss}] [{entry.LevelText,-7}]";
        if (entry.ChannelName != null) line += $" [{entry.ChannelName}]";
        line += $" {entry.Message}";
        return line;
    }

    /// <summary>
    /// 指定日付の.logファイルへ、まだ出力していない分だけを末尾へ追記する（ファイルがなければ新規作成）。
    /// 追記した件数を返す。未出力が0件なら何もせず0を返す。失敗時は例外を伝え、未出力件数は変えない。
    /// UIスレッドから呼ぶこと（終了時出力のみ例外）。
    /// </summary>
    private int AppendUnsavedEntriesToFile(DateTime logDate)
    {
        var appendCount = Math.Min(_unsavedEntryCount, TodayEntries.Count);
        if (appendCount == 0) return 0;

        var lines = TodayEntries.Skip(TodayEntries.Count - appendCount).Select(FormatLogLine).ToList();

        lock (_fileLock)
        {
            File.AppendAllLines(BuildLogFilePath(logDate), lines);
        }
        _unsavedEntryCount = 0;
        return appendCount;
    }

    /// <summary>
    /// 引数の日時の日付が保持中の日付より後なら、保持中の日付のファイルへ未出力分を追記してから当日ログを切り替える。
    /// UIスレッドからのみ呼ぶこと。
    /// </summary>
    private void RollLogDateIfAdvanced(DateTime now)
    {
        var newLogDate = now.Date;
        if (newLogDate <= _currentLogDate) return;

        var rolledCount    = 0;
        string? failMessage = null;
        try
        {
            rolledCount = AppendUnsavedEntriesToFile(_currentLogDate);
        }
        catch (Exception ex)
        {
            failMessage = ex.Message;
        }

        // 追記の成否にかかわらず切り替える
        TodayEntries.Clear();
        _unsavedEntryCount = 0;
        _currentLogDate    = newLogDate;

        // 記録は日付更新の後に行い、新しい日のログの先頭に載せる
        if (failMessage != null)
            AppLogger.Log(LogMsg.ActivityLogDayRolledSaveFailed, null, failMessage);
        else if (rolledCount > 0)
            AppLogger.Log(LogMsg.ActivityLogDayRolledSaved, null, rolledCount);
    }

    /// <summary>日付切り替え（0時）の監視を開始する。UIスレッドから呼ぶこと</summary>
    public void StartDayRollWatch()
    {
        if (_dayRollTimer != null) return;

        var dayRollTimer = new DispatcherTimer();
        dayRollTimer.Tick += (_, _) =>
        {
            dayRollTimer.Stop();
            RollLogDateIfAdvanced(LocalNow);
            ScheduleNextDayRoll();
        };
        _dayRollTimer = dayRollTimer;
        ScheduleNextDayRoll();
    }

    /// <summary>
    /// 次のローカル0時 + 余裕の時刻に発火するようタイマーを張り直す。
    /// 実際のタイマーの発火に使うため、差し替え可能な時計（_timeProvider）ではなく実際の時刻を使う
    /// </summary>
    private void ScheduleNextDayRoll()
    {
        if (_dayRollTimer == null) return;

        var nextFireTime = DateTime.Today.AddDays(1).AddSeconds(DayRollMarginSeconds);
        _dayRollTimer.Interval = nextFireTime - DateTime.Now;
        _dayRollTimer.Start();
    }

    /// <summary>アプリ終了時に呼ぶ。保持中の日付のファイルへ未出力分を追記する（日付切り替えは行わない）</summary>
    public void SaveUnsavedTodayLogOnExit()
    {
        AppendUnsavedEntriesToFile(_currentLogDate);
    }

    /// <summary>動作ログウィンドウの「ファイルへ保存」ボタンから呼ばれる。未出力分だけをその日の.logファイルの末尾へ追記し、追記した件数を返す</summary>
    public int SaveTodayLogToFile()
    {
        RollLogDateIfAdvanced(LocalNow);
        return AppendUnsavedEntriesToFile(_currentLogDate);
    }

    public void ClearUiLog()
    {
        Application.Current?.Dispatcher.Invoke(() => Entries.Clear());
    }

    /// <summary>動作ログウィンドウの当日ログ表示をクリアする（ログファイルは削除しない）</summary>
    public void ClearTodayLog()
    {
        Application.Current?.Dispatcher.Invoke(() =>
        {
            TodayEntries.Clear();
            _unsavedEntryCount = 0;
        });
    }

    // ===== ログメンテナンス =====
    /// <summary>指定日数より古いログファイルを削除する</summary>
    public (int deleted, long freedBytes) CleanOldLogs(int retentionDays)
    {
        // 削除件数・解放バイト数・削除に失敗した件数・最初の失敗の内容。途中で例外になっても、それまでの集計を返す
        var tally = (Deleted: 0, Freed: 0L, FailedCount: 0, FirstFailureMessage: (string?)null);
        try
        {
            // -1 = 無制限（削除しない）
            if (retentionDays < 0) return (0, 0);

            // 0日 = 当日のみ残す（昨日以前を削除）
            // N日 = N日前より古いものを削除
            // 判定の基準の「今」は差し替え可能な時計から取り、比べる相手のファイルの更新日時は実際のファイルの値を使う
            var now    = LocalNow;
            var today  = now.Date;
            var cutoff = retentionDays == 0
                ? today  // 今日より前（昨日以前）を削除
                : now.AddDays(-retentionDays);

            DeleteExpiredFiles(LogFileSearchPattern, retentionDays, today, cutoff, ref tally);

            // traceDBも同じ保持期間でクリーンアップ
            DeleteExpiredFiles(TraceDbFileSearchPattern, retentionDays, today, cutoff, ref tally);

            if (tally.FailedCount > 0)
            {
                CrashLogWriter.WriteLine(
                    OldLogDeleteFailedKind,
                    string.Format(OldLogDeleteFailedMessageFormat, tally.FailedCount, tally.FirstFailureMessage));
            }
        }
        catch (Exception ex)
        {
            CrashLogWriter.WriteLine(OldLogDeleteFailedKind, ex.Message);
        }
        return (tally.Deleted, tally.Freed);
    }

    /// <summary>
    /// ログフォルダ内の searchPattern に合うファイルのうち、保持期間を過ぎたものを削除し、結果を tally に加算する。
    /// 削除に失敗したファイルは飛ばして次へ進み、失敗件数と最初の失敗の内容を記録する
    /// </summary>
    private void DeleteExpiredFiles(
        string searchPattern, int retentionDays, DateTime today, DateTime cutoff,
        ref (int Deleted, long Freed, int FailedCount, string? FirstFailureMessage) tally)
    {
        foreach (var file in Directory.GetFiles(_logDir, searchPattern))
        {
            var info = new FileInfo(file);
            if (!IsExpiredLogFile(info.LastWriteTime, retentionDays, today, cutoff)) continue;

            try
            {
                File.Delete(file);
                tally.Freed += info.Length;
                tally.Deleted++;
            }
            catch (Exception deleteException)
            {
                // 失敗したファイルは飛ばして次のファイルへ進む
                tally.FailedCount++;
                tally.FirstFailureMessage ??= deleteException.Message;
            }
        }
    }

    /// <summary>
    /// ファイルの更新日時が保持期間を過ぎているか。保持日数0は当日以外（今日より前の日付）、
    /// それ以外は基準時刻（cutoff）より前を過ぎたとみなす
    /// </summary>
    private static bool IsExpiredLogFile(DateTime lastWriteTime, int retentionDays, DateTime today, DateTime cutoff)
    {
        return retentionDays == 0
            ? lastWriteTime.Date < today          // 当日以外を削除
            : lastWriteTime < cutoff;
    }

    /// <summary>ログフォルダの統計情報を取得する</summary>
    public (int fileCount, long totalBytes, DateTime? oldest, DateTime? newest) GetLogStats()
    {
        try
        {
            var files = Directory.GetFiles(_logDir, LogFileSearchPattern)
                .Select(f => new FileInfo(f))
                .OrderBy(f => f.LastWriteTime)
                .ToList();
            if (files.Count == 0) return (0, 0, null, null);
            return (
                files.Count,
                files.Sum(f => f.Length),
                files.First().LastWriteTime,
                files.Last().LastWriteTime
            );
        }
        catch { return (0, 0, null, null); }
    }

    // ===== エラーログ専用コレクション（ローテーションなし・全件保持） =====
    public ObservableCollection<LogEntry> ErrorEntries { get; } = new();

    public void LogError(string message, LogLevel level, string? channelName = null)
    {
        var entry = CreateEntry(message, level, channelName);

        Application.Current?.Dispatcher.InvokeAsync(() =>
        {
            ErrorEntries.Insert(0, entry);
            while (ErrorEntries.Count > MaxErrorEntries)
                ErrorEntries.RemoveAt(ErrorEntries.Count - 1);
        });
    }

    public void ClearErrorLog()
    {
        Application.Current?.Dispatcher.Invoke(() => ErrorEntries.Clear());
    }

    /// <summary>
    /// _debugConn を指定日付のトレースDBに対して開く。未オープン、または日付が変わったときのみ
    /// 旧接続を閉じて開き直す。呼び出し側で _dbLock を保持していること。
    /// </summary>
    private void EnsureDebugDb(DateTime date)
    {
        if (_debugConn != null && date == _debugDbDate) return;

        _debugConn?.Dispose();
        _debugConn   = null;
        _debugDbDate = date;

        var path = Path.Combine(_logDir, TraceDbFilePrefix + date.ToString(TraceDbFileDateFormat) + TraceDbFileExtension);
        var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path}");
        try
        {
            conn.Open();
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = """
                    CREATE TABLE IF NOT EXISTS log (
                        id  INTEGER PRIMARY KEY AUTOINCREMENT,
                        ts  INTEGER NOT NULL,
                        lvl INTEGER NOT NULL,
                        ch  TEXT,
                        cat TEXT,
                        msg TEXT NOT NULL
                    );
                    CREATE INDEX IF NOT EXISTS idx_ts ON log(ts);
                    """;
                cmd.ExecuteNonQuery();
            }
        }
        catch
        {
            // 失敗の記録は呼び出し元に任せ、ここでは開きかけの接続だけを閉じる
            conn.Dispose();
            throw;
        }
        _debugConn = conn;   // オープン・テーブル作成が成功してから確定
    }

    private void WriteToDebugDb(LogEntry entry, LogCategory category)
    {
        if (!_settingsService.Settings.TraceLogEnabled) return;
        try
        {
            lock (_dbLock)
            {
                EnsureDebugDb(entry.Timestamp.Date);

                using var cmd = _debugConn!.CreateCommand();
                cmd.CommandText = "INSERT INTO log (ts, lvl, ch, cat, msg) VALUES ($ts, $lvl, $ch, $cat, $msg)";
                cmd.Parameters.AddWithValue("$ts",  new DateTimeOffset(entry.Timestamp).ToUnixTimeMilliseconds());
                cmd.Parameters.AddWithValue("$lvl", (int)entry.Level);
                cmd.Parameters.AddWithValue("$ch",  entry.ChannelName ?? (object)DBNull.Value);
                cmd.Parameters.AddWithValue("$cat", category.ToString());
                cmd.Parameters.AddWithValue("$msg", entry.Message);
                cmd.ExecuteNonQuery();
            }
        }
        catch (Exception ex)
        {
            // ログ1件ごとに呼ばれるため、失敗が続いても記録ファイルがあふれないよう起動中に1回だけ記録する
            if (Interlocked.Exchange(ref _debugDbWriteFailureRecorded, 1) == 0)
            {
                CrashLogWriter.WriteLine(DebugDbWriteFailedKind, ex.Message);
            }
        }
    }

    /// <summary>保持しているトレースDB接続を閉じる（アプリ終了時に呼ぶ）。</summary>
    public void CloseDebugDb()
    {
        lock (_dbLock)
        {
            _debugConn?.Dispose();
            _debugConn   = null;
            _debugDbDate = DateTime.MinValue;
        }
    }
}
