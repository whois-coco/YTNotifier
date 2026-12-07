using YTNotifier.Constants;
using YTNotifier.Services;
using YTNotifier.Tests.Support;

namespace YTNotifier.Tests.Services;

/// <summary>要約用APIキーの保存・読み込み（GeminiApiKeyService）のテスト。ファイルはすべて一時フォルダに作る</summary>
public class GeminiApiKeyServiceTests : IDisposable
{
    /// <summary>保存するテスト用のキー</summary>
    private const string SampleApiKey = "TEST-GEMINI-API-KEY-abcdefghij";

    /// <summary>短すぎるファイルの長さ（IV の長さ 16バイトに満たない長さにする）</summary>
    private const int ShortFileLength = 8;

    /// <summary>中身を壊すときに末尾から削るバイト数（暗号の区切り長の倍数でなくなるようにする）</summary>
    private const int TruncatedByteCount = 1;

    private readonly TestTempDirectory _tempDirectory = new();

    public void Dispose() => _tempDirectory.Dispose();

    private string KeyFilePath => _tempDirectory.GetFilePath(AppConstants.FileGeminiApiKey);

    [Fact]
    public void Save_Load_保存して読み込むと元のキーに戻る()
    {
        GeminiApiKeyService.Save(_tempDirectory.Path, SampleApiKey);

        Assert.Equal(SampleApiKey, GeminiApiKeyService.Load(_tempDirectory.Path));
    }

    [Fact]
    public void Load_短すぎるファイルはnull()
    {
        File.WriteAllBytes(KeyFilePath, new byte[ShortFileLength]);

        Assert.Null(GeminiApiKeyService.Load(_tempDirectory.Path));
    }

    [Fact]
    public void Load_中身が壊れたファイルはnull()
    {
        GeminiApiKeyService.Save(_tempDirectory.Path, SampleApiKey);
        var savedBytes     = File.ReadAllBytes(KeyFilePath);
        var truncatedBytes = savedBytes[..^TruncatedByteCount];
        File.WriteAllBytes(KeyFilePath, truncatedBytes);

        Assert.Null(GeminiApiKeyService.Load(_tempDirectory.Path));
    }

    [Fact]
    public void Save_空のキーを保存するとファイルが消える()
    {
        GeminiApiKeyService.Save(_tempDirectory.Path, SampleApiKey);
        Assert.True(File.Exists(KeyFilePath));

        GeminiApiKeyService.Save(_tempDirectory.Path, string.Empty);

        Assert.False(File.Exists(KeyFilePath));
    }
}
