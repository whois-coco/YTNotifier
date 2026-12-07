using System.Security.Cryptography;
using System.Text;
using YTNotifier.Services;

namespace YTNotifier.Tests.Services;

/// <summary>固定鍵の暗号化部品（FixedKeyCipher）のテスト。テスト用の合言葉・ソルトを使う</summary>
public class FixedKeyCipherTests
{
    /// <summary>テスト用の合言葉（本体のサービスの値とは無関係）</summary>
    private const string TestSecret = "FixedKeyCipherTests_Secret";

    /// <summary>テスト用のソルト（本体のサービスの値とは無関係）</summary>
    private static readonly byte[] TestSalt = Encoding.ASCII.GetBytes("FixedKeyCipherTestSalt");

    /// <summary>暗号化するテスト用の平文</summary>
    private const string SamplePlainText = "固定鍵の暗号化部品のテスト用の平文";

    /// <summary>短すぎる暗号文の長さ（IV の長さ 16バイトに満たない長さにする）</summary>
    private const int ShortCipherLength = 8;

    [Fact]
    public void Encrypt_Decrypt_暗号化して復号すると元のバイト列に戻る()
    {
        var key        = FixedKeyCipher.DeriveKey(TestSecret, TestSalt);
        var plainBytes = Encoding.UTF8.GetBytes(SamplePlainText);

        var encrypted = FixedKeyCipher.Encrypt(plainBytes, key);
        var decrypted = FixedKeyCipher.Decrypt(encrypted, key);

        Assert.Equal(plainBytes, decrypted);
    }

    [Fact]
    public void Encrypt_同じ平文でも暗号化するたびに暗号文が変わる()
    {
        var key        = FixedKeyCipher.DeriveKey(TestSecret, TestSalt);
        var plainBytes = Encoding.UTF8.GetBytes(SamplePlainText);

        var firstEncrypted  = FixedKeyCipher.Encrypt(plainBytes, key);
        var secondEncrypted = FixedKeyCipher.Encrypt(plainBytes, key);

        Assert.NotEqual(firstEncrypted, secondEncrypted);
    }

    [Fact]
    public void DeriveKey_同じ合言葉とソルトからは同じ鍵ができる()
    {
        var firstKey  = FixedKeyCipher.DeriveKey(TestSecret, TestSalt);
        var secondKey = FixedKeyCipher.DeriveKey(TestSecret, TestSalt);

        Assert.Equal(firstKey, secondKey);
    }

    [Fact]
    public void Decrypt_短すぎる暗号文は例外()
    {
        var key = FixedKeyCipher.DeriveKey(TestSecret, TestSalt);

        Assert.ThrowsAny<CryptographicException>(() => FixedKeyCipher.Decrypt(new byte[ShortCipherLength], key));
    }
}
