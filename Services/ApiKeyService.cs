using Newtonsoft.Json;
using System.IO;
using System.Text;
using YTNotifier.Constants;

namespace YTNotifier.Services;

/// <summary>
/// APIキーを AES-256 で難読化して api_key.dat に保存/読み込みするサービス。
/// 鍵は固定パスワード・固定ソルトから PBKDF2 で導出する（難読化目的）。暗号化の手順は FixedKeyCipher を使う。
/// </summary>
public static class ApiKeyService
{
    // 固定パスワード（難読化目的。変更すると既存の api_key.dat が読めなくなるため変更禁止）
    private const string Secret = "YTNotifier_v1_ApiKey_Secret";

    // 固定ソルト（難読化目的。変更すると既存の api_key.dat が読めなくなるため変更禁止）
    private static readonly byte[] Salt = new byte[]
    {
        0x59, 0x54, 0x4E, 0x6F, 0x74, 0x69, 0x66, 0x69,
        0x65, 0x72, 0x41, 0x70, 0x70, 0x4B, 0x65, 0x79
    };

    // 旧形式（複数キーのJSON一覧）の復号結果の先頭文字
    private const string LegacyKeyListPrefix = "[";
    private const string KeyFormatMigrationFailedKind = "APIキーの形式移行に失敗";

    private static string GetPath(string appDataDir)
        => Path.Combine(appDataDir, AppConstants.FileApiKey);

    private static byte[] DeriveKey()
        => FixedKeyCipher.DeriveKey(Secret, Salt);

    /// <summary>APIキーを暗号化して api_key.dat に保存する</summary>
    public static void Save(string appDataDir, string apiKey)
    {
        if (string.IsNullOrEmpty(apiKey))
        {
            var path = GetPath(appDataDir);
            if (File.Exists(path)) File.Delete(path);
            return;
        }

        var plainBytes   = Encoding.UTF8.GetBytes(apiKey);
        var encrypted    = FixedKeyCipher.Encrypt(plainBytes, DeriveKey());

        SettingsFileStore.WriteAtomic(GetPath(appDataDir), encrypted);
    }

    /// <summary>api_key.dat を復号してAPIキーを返す。失敗時は空文字</summary>
    public static string Load(string appDataDir)
    {
        try
        {
            var path = GetPath(appDataDir);
            if (!File.Exists(path)) return string.Empty;

            // 短すぎる・壊れているファイルは復号で例外になり、空文字を返す
            var data           = File.ReadAllBytes(path);
            var decryptedBytes = FixedKeyCipher.Decrypt(data, DeriveKey());

            // 変更前と同じ読み方にする（先頭に UTF-8 の BOM があれば取り除く。古い版で保存したファイルとの互換のため）
            using var plainStream = new MemoryStream(decryptedBytes);
            using var reader      = new StreamReader(plainStream, Encoding.UTF8);
            var decrypted         = reader.ReadToEnd();

            // 旧形式（複数キーのJSON一覧）は今の形式へ移行する。今の形式のキーは一覧として読み取らない
            if (decrypted.TrimStart().StartsWith(LegacyKeyListPrefix, StringComparison.Ordinal))
            {
                return MigrateLegacyKeyList(appDataDir, decrypted);
            }

            return decrypted;
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// 旧形式の一覧から空でない最初のキーを取り出し、今の形式で保存し直して返す。
    /// 一覧として読み取れない場合は復号した文字列をそのまま返し、空でないキーがなければ空文字を返す。
    /// 保存し直しに失敗しても取り出したキーを返す（次回の読み込みで再度移行する）。
    /// </summary>
    private static string MigrateLegacyKeyList(string appDataDir, string decrypted)
    {
        List<string>? legacyKeys;
        try
        {
            legacyKeys = JsonConvert.DeserializeObject<List<string>>(decrypted);
        }
        catch (JsonException)
        {
            return decrypted;
        }

        if (legacyKeys == null)
        {
            return decrypted;
        }

        var firstKey = legacyKeys.FirstOrDefault(k => !string.IsNullOrEmpty(k));
        if (firstKey == null)
        {
            return string.Empty;
        }

        try
        {
            Save(appDataDir, firstKey);
        }
        catch (Exception ex)
        {
            CrashLogWriter.WriteLine(KeyFormatMigrationFailedKind, ex.Message);
        }

        return firstKey;
    }

}
