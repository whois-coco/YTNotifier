using YTNotifier.Constants;
using YTNotifier.Services;
using YTNotifier.Tests.Support;

namespace YTNotifier.Tests.Services;

/// <summary>
/// 暗号化手順の共通化（052）より前のコードで作った保存ファイル（Tests\Fixtures）が、今のコードでも読めることのテスト。
/// 固定データは一時フォルダへ写してから読む（固定データそのものは書き換えない）
/// </summary>
public class EncryptedFileCompatibilityTests : IDisposable
{
    /// <summary>固定データを置いたフォルダの名前（テストの出力先の直下）</summary>
    private const string FixtureFolderName = "Fixtures";

    /// <summary>固定データの YouTube APIキー（api_key.dat）を作ったときのキー</summary>
    private const string FixtureYouTubeApiKey = "FIXTURE-YOUTUBE-API-KEY-0123456789";

    /// <summary>固定データの要約用APIキー（gemini_api_key.dat）を作ったときのキー</summary>
    private const string FixtureGeminiApiKey = "FIXTURE-GEMINI-API-KEY-0123456789";

    /// <summary>固定データのバックアップのファイル名（拡張子を除く）</summary>
    private const string FixtureBackupFileBaseName = "backup_fixture";

    /// <summary>固定データのバックアップを作ったときのバイト列の長さ</summary>
    private const int FixtureBackupPayloadLength = 1000;

    /// <summary>固定データのバックアップを作ったときの、各バイトの値の周期（連番をこの値で割った余りを並べた）</summary>
    private const int FixtureBackupPayloadModulus = 251;

    private readonly TestTempDirectory _tempDirectory = new();

    public void Dispose() => _tempDirectory.Dispose();

    [Fact]
    public void ApiKeyService_Load_変更前に保存したファイルを読むと元のキーに戻る()
    {
        CopyFixtureToTemp(AppConstants.FileApiKey);

        var loadedKey = ApiKeyService.Load(_tempDirectory.Path);

        Assert.Equal(FixtureYouTubeApiKey, loadedKey);
    }

    [Fact]
    public void GeminiApiKeyService_Load_変更前に保存したファイルを読むと元のキーに戻る()
    {
        CopyFixtureToTemp(AppConstants.FileGeminiApiKey);

        var loadedKey = GeminiApiKeyService.Load(_tempDirectory.Path);

        Assert.Equal(FixtureGeminiApiKey, loadedKey);
    }

    [Fact]
    public void BackupCryptoService_Decrypt_変更前に暗号化したファイルを復号すると元のバイト列に戻る()
    {
        var backupPath = CopyFixtureToTemp(FixtureBackupFileBaseName + BackupCryptoService.Extension);

        var decrypted = BackupCryptoService.Decrypt(backupPath);

        Assert.True(BackupCryptoService.IsYtbk(backupPath));
        Assert.NotNull(decrypted);
        Assert.Equal(CreateFixtureBackupPayload(), decrypted);
    }

    /// <summary>固定データを一時フォルダへ写し、写した先の絶対パスを返す</summary>
    private string CopyFixtureToTemp(string fileName)
    {
        var fixturePath = Path.Combine(AppContext.BaseDirectory, FixtureFolderName, fileName);
        var copiedPath  = _tempDirectory.GetFilePath(fileName);
        File.Copy(fixturePath, copiedPath);
        return copiedPath;
    }

    /// <summary>固定データのバックアップを作ったときと同じバイト列を作る</summary>
    private static byte[] CreateFixtureBackupPayload()
    {
        return Enumerable.Range(0, FixtureBackupPayloadLength)
            .Select(value => (byte)(value % FixtureBackupPayloadModulus))
            .ToArray();
    }
}
