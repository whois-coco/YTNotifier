using System.IO;
using System.Security.Cryptography;

namespace YTNotifier.Services;

/// <summary>
/// 固定の合言葉とソルトから作った鍵で AES-256（CBC）の暗号化・復号を行う共通の部品。
/// APIキー・要約用APIキー・バックアップの保存で使う。暗号文の形は「先頭に IV（16バイト）＋暗号化データ」。
/// 難読化目的の固定鍵。回数・鍵の長さ・IV の長さを変えると既存の保存ファイルが読めなくなるため変更禁止。
/// </summary>
internal static class FixedKeyCipher
{
    /// <summary>鍵を作るときの繰り返し回数（変更禁止）</summary>
    private const int Iterations = 10000;

    /// <summary>鍵の長さ（AES-256。変更禁止）</summary>
    private const int KeySize = 32;

    /// <summary>IV の長さ（変更禁止）</summary>
    private const int IvSize = 16;

    /// <summary>暗号文が IV の長さ以下しかないときの例外の文言</summary>
    private const string CipherTooShortMessage = "暗号文が短すぎます";

    /// <summary>固定の合言葉とソルトから AES-256 の鍵を作る（PBKDF2・SHA-256）</summary>
    public static byte[] DeriveKey(string secret, byte[] salt)
    {
        return Rfc2898DeriveBytes.Pbkdf2(
            secret,
            salt, Iterations,
            HashAlgorithmName.SHA256,
            KeySize);
    }

    /// <summary>平文を暗号化し、先頭に IV を付けたバイト列を返す</summary>
    public static byte[] Encrypt(byte[] plainBytes, byte[] key)
    {
        using var aes = Aes.Create();
        aes.Key = key;
        aes.GenerateIV();

        using var outputStream = new MemoryStream();
        outputStream.Write(aes.IV, 0, IvSize);

        using var encryptor    = aes.CreateEncryptor();
        using var cryptoStream = new CryptoStream(outputStream, encryptor, CryptoStreamMode.Write);
        cryptoStream.Write(plainBytes, 0, plainBytes.Length);
        cryptoStream.FlushFinalBlock();

        return outputStream.ToArray();
    }

    /// <summary>先頭に IV が付いた暗号文を復号する。短すぎる・壊れている場合は例外</summary>
    public static byte[] Decrypt(byte[] ivAndCipher, byte[] key)
    {
        if (ivAndCipher.Length <= IvSize)
        {
            throw new CryptographicException(CipherTooShortMessage);
        }

        var iv     = ivAndCipher[..IvSize];
        var cipher = ivAndCipher[IvSize..];

        using var aes = Aes.Create();
        aes.Key = key;
        aes.IV  = iv;

        using var decryptor    = aes.CreateDecryptor();
        using var inputStream  = new MemoryStream(cipher);
        using var cryptoStream = new CryptoStream(inputStream, decryptor, CryptoStreamMode.Read);
        using var plainStream  = new MemoryStream();
        cryptoStream.CopyTo(plainStream);
        return plainStream.ToArray();
    }
}
