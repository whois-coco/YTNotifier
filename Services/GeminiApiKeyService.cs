using Newtonsoft.Json;
using System.IO;
using System.Text;
using YTNotifier.Constants;

namespace YTNotifier.Services;

/// <summary>
/// Gemini APIキーを AES-256 で難読化して gemini_api_key.dat に保存/読み込みするサービス。
/// 鍵は固定パスワード・固定ソルトから PBKDF2 で導出する（難読化目的）。暗号化の手順は FixedKeyCipher を使う。
/// YouTube 用の ApiKeyService と異なり、キーを JSON 文字列にしてから暗号化する。
/// </summary>
public static class GeminiApiKeyService
{
    // 固定パスワード（難読化目的。変更すると既存の gemini_api_key.dat が読めなくなるため変更禁止）
    private const string Secret = "YTNotifier_v1_GeminiApiKey_Secret";

    // 固定ソルト（難読化目的。変更すると既存の gemini_api_key.dat が読めなくなるため変更禁止）
    private static readonly byte[] Salt = new byte[]
    {
        0x47, 0x65, 0x6D, 0x69, 0x6E, 0x69, 0x41, 0x70,
        0x69, 0x4B, 0x65, 0x79, 0x53, 0x61, 0x6C, 0x74
    };

    private static string GetPath(string confDir)
        => Path.Combine(confDir, AppConstants.FileGeminiApiKey);

    private static byte[] DeriveKey()
        => FixedKeyCipher.DeriveKey(Secret, Salt);

    /// <summary>Gemini APIキーを暗号化して gemini_api_key.dat に保存する</summary>
    public static void Save(string confDir, string? apiKey)
    {
        if (string.IsNullOrEmpty(apiKey))
        {
            var path = GetPath(confDir);
            if (File.Exists(path)) File.Delete(path);
            return;
        }

        var plainText  = JsonConvert.SerializeObject(apiKey);
        var plainBytes = Encoding.UTF8.GetBytes(plainText);
        var encrypted  = FixedKeyCipher.Encrypt(plainBytes, DeriveKey());

        // 書き込み途中で落ちてもファイルが壊れないよう、一時ファイルに書いてから差し替える
        SettingsFileStore.WriteAtomic(GetPath(confDir), encrypted);
    }

    /// <summary>gemini_api_key.dat を復号して Gemini APIキーを返す。未設定・失敗時は null</summary>
    public static string? Load(string confDir)
    {
        try
        {
            var path = GetPath(confDir);
            if (!File.Exists(path)) return null;

            // 短すぎる・壊れているファイルは復号で例外になり、null を返す
            var data           = File.ReadAllBytes(path);
            var decryptedBytes = FixedKeyCipher.Decrypt(data, DeriveKey());

            // 変更前と同じ読み方にする（先頭に UTF-8 の BOM があれば取り除く。古い版で保存したファイルとの互換のため）
            using var plainStream = new MemoryStream(decryptedBytes);
            using var reader      = new StreamReader(plainStream, Encoding.UTF8);
            var decrypted         = reader.ReadToEnd();

            return JsonConvert.DeserializeObject<string>(decrypted);
        }
        catch
        {
            return null;
        }
    }
}
