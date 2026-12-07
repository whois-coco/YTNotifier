namespace YTNotifier.Tests.Support;

/// <summary>
/// テスト実行中だけ使う一時フォルダ（%TEMP% 配下に一意な名前で作る）。
/// 破棄時にフォルダごと削除する（削除の失敗は無視する）。
/// </summary>
internal sealed class TestTempDirectory : IDisposable
{
    /// <summary>一時フォルダをまとめる親フォルダの名前</summary>
    private const string RootFolderName = "YTNotifier.Tests";

    /// <summary>一意なフォルダ名に使う GUID の書式（区切りなしの32文字）</summary>
    private const string FolderGuidFormat = "N";

    /// <summary>作成した一時フォルダの絶対パス</summary>
    public string Path { get; }

    public TestTempDirectory()
    {
        Path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            RootFolderName,
            Guid.NewGuid().ToString(FolderGuidFormat));
        Directory.CreateDirectory(Path);
    }

    /// <summary>一時フォルダ内のファイルの絶対パスを返す</summary>
    public string GetFilePath(string fileName) => System.IO.Path.Combine(Path, fileName);

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
        catch
        {
            // 後始末の失敗はテスト結果に影響させない
        }
    }
}
