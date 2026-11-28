using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using YTNotifier.Constants;

namespace YTNotifier.Services;

/// <summary>
/// 保存系サービス共通の土台。保存先フォルダ・各ファイルの絶対パスと、
/// アトミック書き込み・JSON の読み取り・壊れたファイルの保全・保存エラーの記録手段だけを持つ道具役（状態を持たない）。
/// </summary>
internal sealed class SettingsFileStore
{
    /// <summary>一時ファイル名で、元の名前と GUID の間に置く区切り</summary>
    private const string TempFileNameSeparator = ".";

    /// <summary>一時ファイル名に付ける GUID の書式（区切りなしの32文字）</summary>
    private const string TempFileGuidFormat = "N";

    /// <summary>一時ファイルの拡張子</summary>
    private const string TempFileExtension = ".tmp";

    /// <summary>保存エラーをエラー記録ファイルに残すときの種別名の接頭辞（後ろに呼び出し元の文脈を付ける）</summary>
    private const string SaveErrorKindPrefix = "SaveError:";

    /// <summary>読み取り結果が空だったときの例外メッセージ</summary>
    private const string EmptyJsonMessage = "JSON の内容が空です";

    /// <summary>壊れたファイルの複製で、元の名前と日時の間に置く文字列</summary>
    private const string CorruptedFileSuffix = ".broken_";

    /// <summary>壊れたファイルの複製名に付ける日時の書式</summary>
    private const string CorruptedFileTimestampFormat = "yyyyMMdd_HHmmss";

    /// <summary>壊れたファイルの複製に失敗したときの記録に使う文脈名</summary>
    private const string PreserveCorruptedFileContext = "PreserveCorruptedFile";

    public string AppDataDir { get; }
    public string ConfDir { get; }
    public string ConfigPath { get; }
    public string ChannelsPath { get; }
    public string CategoriesPath { get; }
    public string DormantCategoriesPath { get; }
    public string StatePath { get; }
    public string RecentUploadsPath { get; }
    public string ReportHistoryPath { get; }
    public string ApiKeyPath { get; }
    public string GeminiApiKeyPath { get; }

    /// <summary>アプリ本体が使う既定の保存先（%APPDATA%\YTNotifier）</summary>
    internal static string DefaultAppDataDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        AppConstants.AppName);

    public SettingsFileStore(string appDataDir)
    {
        AppDataDir = appDataDir;
        var confDir  = Path.Combine(AppDataDir, AppConstants.DirConf);
        var bkupDir  = Path.Combine(AppDataDir, AppConstants.DirBackup);
        Directory.CreateDirectory(confDir);
        Directory.CreateDirectory(bkupDir);
        Directory.CreateDirectory(Path.Combine(AppDataDir, AppConstants.DirLogs));
        ConfigPath             = Path.Combine(confDir, AppConstants.FileConfig);
        ChannelsPath           = Path.Combine(confDir, AppConstants.FileChannels);
        CategoriesPath         = Path.Combine(confDir, AppConstants.FileCategories);
        DormantCategoriesPath  = Path.Combine(confDir, AppConstants.FileDormantCategories);
        StatePath              = Path.Combine(confDir, AppConstants.FileState);
        RecentUploadsPath      = Path.Combine(confDir, AppConstants.FileRecentUploads);
        ReportHistoryPath      = Path.Combine(confDir, AppConstants.FileReportHistory);
        ApiKeyPath             = Path.Combine(confDir, AppConstants.FileApiKey);
        GeminiApiKeyPath       = Path.Combine(confDir, AppConstants.FileGeminiApiKey);
        ConfDir                = confDir;

        // 旧パス（フラット構造）からの移行
        foreach (var fname in new[] { AppConstants.FileConfig, AppConstants.FileChannels, AppConstants.FileCategories, AppConstants.FileApiKey })
        {
            var oldPath = Path.Combine(AppDataDir, fname);
            var newPath = Path.Combine(confDir, fname);
            if (File.Exists(oldPath) && !File.Exists(newPath))
                File.Move(oldPath, newPath);
        }
    }

    /// <summary>保存系エラーをクラッシュログへ直接書き込む（LoggerService に依存しない）</summary>
    public void WriteSaveError(string context, string message)
    {
        CrashLogWriter.WriteLine(SaveErrorKindPrefix + context, message);
    }

    /// <summary>JSON を読み取る。中身が空などで結果が null になる場合は破損として例外を投げる</summary>
    public static TValue DeserializeRequired<TValue>(string json) where TValue : class
    {
        return JsonConvert.DeserializeObject<TValue>(json)
            ?? throw new InvalidDataException(EmptyJsonMessage);
    }

    /// <summary>読み込めなかったファイルを、同じフォルダへ「元の名前.broken_日時」で複製して残す。複製の失敗は記録だけ行う</summary>
    public void PreserveCorruptedFile(string path)
    {
        try
        {
            if (!File.Exists(path)) return;

            var timestamp = DateTime.Now.ToString(CorruptedFileTimestampFormat, CultureInfo.InvariantCulture);
            File.Copy(path, path + CorruptedFileSuffix + timestamp, overwrite: true);
        }
        catch (Exception ex)
        {
            WriteSaveError(PreserveCorruptedFileContext, ex.Message);
        }
    }

    /// <summary>
    /// 一時ファイルに書き込んでからリネームするアトミック書き込み。
    /// WriteAllText の途中でプロセスが終了しても元ファイルが破損しない。
    /// </summary>
    public static void WriteAtomic(string path, string content)
    {
        var tmp = BuildUniqueTempPath(path);
        try
        {
            File.WriteAllText(tmp, content, System.Text.Encoding.UTF8);
            File.Move(tmp, path, overwrite: true);
        }
        catch
        {
            TryDeleteTempFile(tmp);
            throw;
        }
    }

    public static void WriteAtomic(string path, byte[] content)
    {
        var tmp = BuildUniqueTempPath(path);
        try
        {
            File.WriteAllBytes(tmp, content);
            File.Move(tmp, path, overwrite: true);
        }
        catch
        {
            TryDeleteTempFile(tmp);
            throw;
        }
    }

    /// <summary>同じファイルへの保存が重なっても衝突しないよう、毎回異なる一時ファイル名（元の名前.GUID.tmp）を作る</summary>
    private static string BuildUniqueTempPath(string path)
        => path + TempFileNameSeparator + Guid.NewGuid().ToString(TempFileGuidFormat) + TempFileExtension;

    /// <summary>一時ファイルを削除する（失敗は無視する）</summary>
    private static void TryDeleteTempFile(string tempPath)
    {
        try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
    }
}
