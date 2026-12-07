using YTNotifier.Constants;
using YTNotifier.Services;

namespace YTNotifier.Tests.Support;

/// <summary>
/// ログ出力（AppLogger）が使う共有の呼び口に、テスト用の設定サービスとログサービスを登録する。
/// あわせて、エラー記録（CrashLogWriter）の書き込み先を一時フォルダ内のログフォルダへ切り替える。
/// 登録は二重に行うと例外になるため、テスト全体（並列実行を含む）で1回だけ行う。
/// 保存先はテスト用の一時フォルダで、本物の保存先には触れない。
/// </summary>
internal static class SharedServiceRegistration
{
    /// <summary>登録処理を1回だけ実行するための遅延初期化（スレッドセーフ）</summary>
    private static readonly Lazy<TestTempDirectory> _registration =
        new(Register, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    /// テストのアセンブリが読み込まれた時点で、共有の登録を自動で1回行う。
    /// エラー記録の書き込み先の切り替えは、どのテストもエラー記録を書く前に済ませておく必要がある。
    /// 登録を呼び忘れたテストが本物の保存先（%APPDATA%\YTNotifier\logs）に書き込まないよう、ここで確実に行う
    /// </summary>
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void RegisterOnModuleLoad()
    {
        EnsureRegistered();
    }

    /// <summary>共有の呼び口が未登録なら登録する。何度呼んでも登録は1回だけ</summary>
    public static void EnsureRegistered()
    {
        _ = _registration.Value;
    }

    /// <summary>
    /// エラー記録のいずれかの行に、指定した文字列がすべて含まれるか。
    /// テストが並列に走っても自分の書いた行を見分けられるよう、テストごとに固有の文字列を含めて確かめる
    /// </summary>
    public static bool CrashLogHasLineContaining(params string[] expectedTexts)
    {
        // 参照した時点で未登録なら登録も行い、切り替え後の書き込み先を読む
        var logDirectory = GetCrashLogDirectory(_registration.Value);
        if (!Directory.Exists(logDirectory))
        {
            return false;
        }

        return Directory.EnumerateFiles(logDirectory)
            .SelectMany(filePath => ReadSharedText(filePath).Split(Environment.NewLine))
            .Any(line => expectedTexts.All(expectedText => line.Contains(expectedText, StringComparison.Ordinal)));
    }

    private static TestTempDirectory Register()
    {
        var sharedDirectory = new TestTempDirectory();

        // エラー記録はサービスを作る前に切り替え、作成中の記録も本物の保存先へ書かせない
        CrashLogWriter.UseLogDirectory(GetCrashLogDirectory(sharedDirectory));

        // 共有の呼び口はログ出力の受け皿で、時刻を問わないため実際の時刻を渡す
        var settingsService = new SettingsService(sharedDirectory.Path, TimeProvider.System);
        var loggerService   = new LoggerService(settingsService, TimeProvider.System);

        SettingsService.RegisterInstance(settingsService);
        LoggerService.RegisterInstance(loggerService);

        // テスト実行の終了時に一時フォルダを削除する（失敗は無視される）
        AppDomain.CurrentDomain.ProcessExit += (_, _) => sharedDirectory.Dispose();
        return sharedDirectory;
    }

    /// <summary>共有の一時フォルダ内のログフォルダの絶対パス</summary>
    private static string GetCrashLogDirectory(TestTempDirectory sharedDirectory)
        => sharedDirectory.GetFilePath(AppConstants.DirLogs);

    /// <summary>ほかのテストが書き込み中でも読めるよう、書き込みを妨げない共有モードで全文を読む</summary>
    private static string ReadSharedText(string filePath)
    {
        using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
