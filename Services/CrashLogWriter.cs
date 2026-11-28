using System.IO;
using YTNotifier.Constants;

namespace YTNotifier.Services;

/// <summary>
/// エラー記録ファイル（logs\yyyy-MM-dd_crash.log）への書き込みを一手に引き受ける。
/// ログ処理や設定処理の中から呼んでも循環しないよう、他のサービスには依存しない。
/// </summary>
internal static class CrashLogWriter
{
    /// <summary>エラー記録ファイル名に使う日付書式</summary>
    private const string FileDateFormat = "yyyy-MM-dd";

    /// <summary>エラー記録ファイル名の末尾（日付の後ろに付ける）</summary>
    private const string FileNameSuffix = "_crash.log";

    /// <summary>各記録の先頭に付ける時刻の書式</summary>
    private const string TimeFormat = "HH:mm:ss";

    /// <summary>詳細つき記録で使う改行（従来の出力形式に合わせる）</summary>
    private const string DetailLineBreak = "\n";

    /// <summary>複数スレッドからの同時書き込みを防ぐためのロック</summary>
    private static readonly object _writeLock = new();

    /// <summary>差し替えた書き込み先フォルダ（テスト専用）。null のときは既定の保存先（%APPDATA%\YTNotifier\logs）を使う</summary>
    private static string? _logDirectoryOverride;

    /// <summary>
    /// エラー記録の書き込み先フォルダを差し替える。
    /// テスト専用。アプリ本体からは呼ばない（本体では常に既定の保存先に書き込む）。
    /// </summary>
    internal static void UseLogDirectory(string logDirectory)
    {
        lock (_writeLock)
        {
            _logDirectoryOverride = logDirectory;
        }
    }

    /// <summary>1行形式で記録する。出力: [HH:mm:ss] [kind] message</summary>
    public static void WriteLine(string kind, string message)
    {
        var text = $"[{DateTime.Now.ToString(TimeFormat)}] [{kind}] {message}{Environment.NewLine}";
        Append(text);
    }

    /// <summary>複数行の詳細つきで記録する。出力: [HH:mm:ss] [kind] の次の行から detail、最後に空行</summary>
    public static void WriteDetail(string kind, string detail)
    {
        var text = $"[{DateTime.Now.ToString(TimeFormat)}] [{kind}]{DetailLineBreak}{detail}{DetailLineBreak}{DetailLineBreak}";
        Append(text);
    }

    private static void Append(string text)
    {
        try
        {
            lock (_writeLock)
            {
                var logDir = _logDirectoryOverride ?? Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    AppConstants.AppName, AppConstants.DirLogs);
                Directory.CreateDirectory(logDir);
                var filePath = Path.Combine(logDir, DateTime.Now.ToString(FileDateFormat) + FileNameSuffix);
                File.AppendAllText(filePath, text);
            }
        }
        catch
        {
            // 記録の最後の受け皿であり、ここで失敗してもこれ以上記録する先がないため無視する
        }
    }
}
