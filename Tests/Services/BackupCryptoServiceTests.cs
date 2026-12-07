using System.Text;
using YTNotifier.Services;
using YTNotifier.Tests.Support;

namespace YTNotifier.Tests.Services;

/// <summary>バックアップの暗号化・復号（BackupCryptoService）のテスト。ファイルはすべて一時フォルダに作る</summary>
public class BackupCryptoServiceTests : IDisposable
{
    /// <summary>暗号化するテスト用のバイト列の長さ（暗号の区切り長の倍数にならない長さにする）</summary>
    private const int SamplePayloadLength = 1000;

    /// <summary>テスト用のバイト列を作るときの乱数の種（毎回同じ内容にする）</summary>
    private const int SamplePayloadSeed = 44;

    /// <summary>暗号化ファイルの名前</summary>
    private const string EncryptedFileName = "backup" + BackupCryptoService.Extension;

    /// <summary>普通のファイルの名前</summary>
    private const string PlainFileName = "plain.txt";

    /// <summary>普通のファイルに書く内容</summary>
    private const string PlainFileContent = "this is not an encrypted backup";

    /// <summary>短すぎるファイルで、識別文字列の後ろに付ける余りのバイト数（識別文字列＋IV 16バイトに満たない長さにする）</summary>
    private const int ShortFileExtraByteCount = 4;

    /// <summary>先頭を壊すときに書き換える位置</summary>
    private const int CorruptedByteIndex = 0;

    /// <summary>先頭を壊すときに反転させるビット</summary>
    private const byte CorruptionBitMask = 0xFF;

    private readonly TestTempDirectory _tempDirectory = new();

    public void Dispose() => _tempDirectory.Dispose();

    [Fact]
    public void Encrypt_Decrypt_暗号化して復号すると元のバイト列に戻る()
    {
        var original      = CreateSamplePayload();
        var encryptedPath = _tempDirectory.GetFilePath(EncryptedFileName);

        BackupCryptoService.Encrypt(original, encryptedPath);
        var decrypted = BackupCryptoService.Decrypt(encryptedPath);

        Assert.NotNull(decrypted);
        Assert.Equal(original, decrypted);
    }

    [Fact]
    public void IsYtbk_暗号化したファイルはtrue()
    {
        var encryptedPath = _tempDirectory.GetFilePath(EncryptedFileName);
        BackupCryptoService.Encrypt(CreateSamplePayload(), encryptedPath);

        Assert.True(BackupCryptoService.IsYtbk(encryptedPath));
    }

    [Fact]
    public void IsYtbk_普通のファイルはfalse()
    {
        var plainPath = _tempDirectory.GetFilePath(PlainFileName);
        File.WriteAllText(plainPath, PlainFileContent, Encoding.UTF8);

        Assert.False(BackupCryptoService.IsYtbk(plainPath));
    }

    [Fact]
    public void Decrypt_先頭が壊れたファイルはnull()
    {
        var encryptedPath = _tempDirectory.GetFilePath(EncryptedFileName);
        BackupCryptoService.Encrypt(CreateSamplePayload(), encryptedPath);

        var corruptedBytes = File.ReadAllBytes(encryptedPath);
        corruptedBytes[CorruptedByteIndex] ^= CorruptionBitMask;
        File.WriteAllBytes(encryptedPath, corruptedBytes);

        Assert.Null(BackupCryptoService.Decrypt(encryptedPath));
    }

    [Fact]
    public void Decrypt_短すぎるファイルはnull()
    {
        var shortPath  = _tempDirectory.GetFilePath(EncryptedFileName);

        // 先頭の識別バイト列だけは正しい形にする（本体の値をそのまま使う）
        var shortBytes = BackupCryptoService.Magic.Concat(new byte[ShortFileExtraByteCount]).ToArray();
        File.WriteAllBytes(shortPath, shortBytes);

        Assert.Null(BackupCryptoService.Decrypt(shortPath));
    }

    /// <summary>毎回同じ内容になるテスト用のバイト列を作る</summary>
    private static byte[] CreateSamplePayload()
    {
        var payload = new byte[SamplePayloadLength];
        new Random(SamplePayloadSeed).NextBytes(payload);
        return payload;
    }
}
