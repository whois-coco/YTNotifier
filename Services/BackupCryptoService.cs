using System.IO;
using System.Text;

namespace YTNotifier.Services;

/// <summary>
/// バックアップファイルを AES-256 で暗号化/復号するサービス。暗号化の手順は FixedKeyCipher を使う。
/// ファイル形式:
///   [0..7]   マジックバイト "YTNOTIFY"
///   [8..23]  IV (16バイト)
///   [24..]   AES-256-CBC 暗号化データ（内部は ZIP バイナリ）
/// 拡張子: .ytbk
/// </summary>
public static class BackupCryptoService
{
    internal static readonly byte[] Magic    = Encoding.ASCII.GetBytes("YTNOTIFY");

    // 固定パスワード（難読化目的。変更すると既存の .ytbk が読めなくなるため変更禁止）
    private const string Secret = "YTNotifier_v1_Backup_Secret";

    // 固定ソルト（難読化目的。変更すると既存の .ytbk が読めなくなるため変更禁止）
    private static readonly byte[] Salt     = new byte[]
    {
        0x59, 0x54, 0x42, 0x61, 0x63, 0x6B, 0x75, 0x70,
        0x43, 0x72, 0x79, 0x70, 0x74, 0x6F, 0x4B, 0x65
    };
    public  const string Extension = ".ytbk";

    private static byte[] DeriveKey()
        => FixedKeyCipher.DeriveKey(Secret, Salt);

    /// <summary>ZIPバイナリを暗号化して .ytbk ファイルに書き出す</summary>
    public static void Encrypt(byte[] zipBytes, string destPath)
    {
        // 先頭に IV が付いた暗号文の前に、8バイトのマジックを付ける
        var ivAndCipher = FixedKeyCipher.Encrypt(zipBytes, DeriveKey());
        var fileBytes   = Magic.Concat(ivAndCipher).ToArray();

        File.WriteAllBytes(destPath, fileBytes);
    }

    /// <summary>.ytbk ファイルを復号してZIPバイナリを返す。失敗時は null</summary>
    public static byte[]? Decrypt(string srcPath)
    {
        try
        {
            var data = File.ReadAllBytes(srcPath);

            // マジックバイト確認
            if (data.Length < Magic.Length)
                return null;
            for (int magicIndex = 0; magicIndex < Magic.Length; magicIndex++)
                if (data[magicIndex] != Magic[magicIndex]) return null;

            // マジックの後ろ（IV＋暗号化データ）を復号する。短すぎる・壊れている場合は例外になり null を返す
            var ivAndCipher = data[Magic.Length..];
            return FixedKeyCipher.Decrypt(ivAndCipher, DeriveKey());
        }
        catch { return null; }
    }

    /// <summary>ファイルが .ytbk 形式かどうか確認</summary>
    public static bool IsYtbk(string path)
    {
        try
        {
            var header = new byte[Magic.Length];
            using var fs = File.OpenRead(path);
            return fs.Read(header, 0, Magic.Length) == Magic.Length
                && header.SequenceEqual(Magic);
        }
        catch { return false; }
    }
}
