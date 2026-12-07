using YTNotifier.Models;
using YTNotifier.Services;
using YTNotifier.Tests.Support;

namespace YTNotifier.Tests.Services;

/// <summary>
/// 新着履歴（NotificationHistoryService）の追加・保持件数・確認済み・確認済みの消去・保存と読み込みのテスト。
/// 記録ファイルはテスト用の一時フォルダの設定サービスの conf フォルダに作られる。
/// </summary>
public class NotificationHistoryServiceTests : IDisposable
{
    /// <summary>記録ファイル名（サービス内の保存先と同じ名前）</summary>
    private const string HistoryFileName = "notification_history.json";

    /// <summary>壊れた記録ファイルの中身（JSON として読めない文字列）</summary>
    private const string BrokenFileContent = "{ これは壊れた JSON";

    private const string TestChannelId   = "UC_history_test";
    private const string TestChannelName = "新着履歴テストチャンネル";
    private const string TestThumbnailUrl = "https://example.invalid/thumbnail.jpg";

    /// <summary>動画IDの接頭辞（追加順の番号を後ろに付ける）</summary>
    private const string VideoIdPrefix = "video_";

    /// <summary>タイトルの接頭辞（追加順の番号を後ろに付ける）</summary>
    private const string TitlePrefix = "動画タイトル";

    /// <summary>配信終了済みのライブの種別の表示名（VideoInfo.KindLabel の実際の文字列）</summary>
    private const string ArchiveKindLabel = "アーカイブ";

    /// <summary>保持件数を1件超える追加回数</summary>
    private const int OverflowAddCount = NotificationHistoryService.MaxEntryCount + 1;

    /// <summary>1件目に追加する動画の番号</summary>
    private const int FirstVideoNumber = 1;

    /// <summary>2件目に追加する動画の番号</summary>
    private const int SecondVideoNumber = 2;

    /// <summary>3件目に追加する動画の番号</summary>
    private const int ThirdVideoNumber = 3;

    /// <summary>4件目に追加する動画の番号</summary>
    private const int FourthVideoNumber = 4;

    /// <summary>2件追加したときの件数</summary>
    private const int TwoEntriesCount = 2;

    /// <summary>1件だけのときの件数</summary>
    private const int OneEntryCount = 1;

    /// <summary>テストの現在時刻（日本時間 2026-11-25 10:00:30）</summary>
    private static readonly DateTime TokyoNow = new(2026, 11, 25, 10, 0, 30);

    private readonly TestTempDirectory _tempDirectory = new();
    private readonly FixedTimeProvider _timeProvider  = FixedTimeProvider.FromTokyoLocal(TokyoNow);
    private readonly SettingsService   _settingsService;

    public NotificationHistoryServiceTests()
    {
        // 読み込みの途中でログが出ても落ちないよう、共有の呼び口を登録しておく
        SharedServiceRegistration.EnsureRegistered();

        // 新着履歴サービスが設定サービスから使うのは保存先フォルダだけのため、設定サービスには実際の時刻を渡す
        _settingsService = new SettingsService(_tempDirectory.Path, TimeProvider.System);
    }

    public void Dispose() => _tempDirectory.Dispose();

    [Fact]
    public void 追加すると先頭に入り未確認件数が増える()
    {
        var service = CreateService();
        service.Load();

        service.Add(CreateChannel(), CreateVideo(FirstVideoNumber));
        service.Add(CreateChannel(), CreateVideo(SecondVideoNumber));

        var entries = service.GetSnapshot();
        Assert.Equal(TwoEntriesCount, entries.Count);
        Assert.Equal(VideoIdPrefix + SecondVideoNumber, entries[0].VideoId);
        Assert.Equal(VideoIdPrefix + FirstVideoNumber, entries[1].VideoId);
        Assert.Equal(TwoEntriesCount, service.GetUnconfirmedCount());

        var newestEntry = entries[0];
        Assert.Equal(TestChannelId, newestEntry.ChannelId);
        Assert.Equal(TestChannelName, newestEntry.ChannelName);
        Assert.Equal(TitlePrefix + SecondVideoNumber, newestEntry.Title);
        Assert.Equal(TestThumbnailUrl, newestEntry.ThumbnailUrl);
        Assert.Equal(TokyoNow, newestEntry.NotifiedAt);
        Assert.False(newestEntry.IsConfirmed);
    }

    [Fact]
    public void 保持件数を超えて追加すると保持件数になり最も古い1件が消える()
    {
        var service = CreateService();
        service.Load();

        for (var addIndex = FirstVideoNumber; addIndex <= OverflowAddCount; addIndex++)
            service.Add(CreateChannel(), CreateVideo(addIndex));

        var entries = service.GetSnapshot();
        Assert.Equal(NotificationHistoryService.MaxEntryCount, entries.Count);
        Assert.Equal(VideoIdPrefix + OverflowAddCount, entries[0].VideoId);
        Assert.DoesNotContain(entries, entry => entry.VideoId == VideoIdPrefix + FirstVideoNumber);
        Assert.Equal(VideoIdPrefix + SecondVideoNumber, entries[^1].VideoId);
    }

    [Fact]
    public void 全件を確認済みにすると未確認件数が0になる()
    {
        var service = CreateService();
        service.Load();
        service.Add(CreateChannel(), CreateVideo(FirstVideoNumber));
        service.Add(CreateChannel(), CreateVideo(SecondVideoNumber));

        service.MarkAllConfirmed();

        Assert.Equal(0, service.GetUnconfirmedCount());
        Assert.All(service.GetSnapshot(), entry => Assert.True(entry.IsConfirmed));
    }

    [Fact]
    public void 保存した内容を新しいサービスで読み込み直すと確認済みの状態も含めて同じ内容になる()
    {
        var savingService = CreateService();
        savingService.Load();
        savingService.Add(CreateChannel(), CreateVideo(FirstVideoNumber));
        savingService.MarkAllConfirmed();
        savingService.Add(CreateChannel(), CreateArchiveVideo(SecondVideoNumber));
        var savedEntries = savingService.GetSnapshot();

        var loadingService = CreateService();
        loadingService.Load();
        var loadedEntries = loadingService.GetSnapshot();

        Assert.Equal(savedEntries.Count, loadedEntries.Count);
        for (var entryIndex = 0; entryIndex < savedEntries.Count; entryIndex++)
        {
            var savedEntry  = savedEntries[entryIndex];
            var loadedEntry = loadedEntries[entryIndex];
            Assert.Equal(savedEntry.VideoId,      loadedEntry.VideoId);
            Assert.Equal(savedEntry.ChannelId,    loadedEntry.ChannelId);
            Assert.Equal(savedEntry.ChannelName,  loadedEntry.ChannelName);
            Assert.Equal(savedEntry.Title,        loadedEntry.Title);
            Assert.Equal(savedEntry.Kind,         loadedEntry.Kind);
            Assert.Equal(savedEntry.KindLabel,    loadedEntry.KindLabel);
            Assert.Equal(savedEntry.ThumbnailUrl, loadedEntry.ThumbnailUrl);
            Assert.Equal(savedEntry.NotifiedAt,   loadedEntry.NotifiedAt);
            Assert.Equal(savedEntry.IsConfirmed,  loadedEntry.IsConfirmed);
        }

        // 新しい側（アーカイブ）は未確認、古い側は確認済みのまま読み込まれる
        Assert.Equal(ArchiveKindLabel, loadedEntries[0].KindLabel);
        Assert.False(loadedEntries[0].IsConfirmed);
        Assert.True(loadedEntries[1].IsConfirmed);
        Assert.Equal(OneEntryCount, loadingService.GetUnconfirmedCount());
    }

    [Fact]
    public void 確認済みを消去すると確認済みだけが消え未確認は順序どおり残り消去件数が返る()
    {
        var service = CreateService();
        service.Load();
        service.Add(CreateChannel(), CreateVideo(FirstVideoNumber));
        service.Add(CreateChannel(), CreateVideo(SecondVideoNumber));
        service.MarkAllConfirmed();
        service.Add(CreateChannel(), CreateVideo(ThirdVideoNumber));
        service.Add(CreateChannel(), CreateVideo(FourthVideoNumber));

        var removedCount = service.RemoveConfirmed();

        Assert.Equal(TwoEntriesCount, removedCount);
        var entries = service.GetSnapshot();
        Assert.Equal(TwoEntriesCount, entries.Count);
        Assert.Equal(VideoIdPrefix + FourthVideoNumber, entries[0].VideoId);
        Assert.Equal(VideoIdPrefix + ThirdVideoNumber, entries[1].VideoId);
        Assert.All(entries, entry => Assert.False(entry.IsConfirmed));
        Assert.Equal(TwoEntriesCount, service.GetUnconfirmedCount());
    }

    [Fact]
    public void 確認済みが0件のときに消去しても何も消えず0が返る()
    {
        var service = CreateService();
        service.Load();
        service.Add(CreateChannel(), CreateVideo(FirstVideoNumber));
        service.Add(CreateChannel(), CreateVideo(SecondVideoNumber));

        var removedCount = service.RemoveConfirmed();

        Assert.Equal(0, removedCount);
        var entries = service.GetSnapshot();
        Assert.Equal(TwoEntriesCount, entries.Count);
        Assert.Equal(VideoIdPrefix + SecondVideoNumber, entries[0].VideoId);
        Assert.Equal(VideoIdPrefix + FirstVideoNumber, entries[1].VideoId);
    }

    [Fact]
    public void 消去後に新しいサービスで読み込み直すと消去後の内容になっている()
    {
        var savingService = CreateService();
        savingService.Load();
        savingService.Add(CreateChannel(), CreateVideo(FirstVideoNumber));
        savingService.MarkAllConfirmed();
        savingService.Add(CreateChannel(), CreateVideo(SecondVideoNumber));
        savingService.RemoveConfirmed();

        var loadingService = CreateService();
        loadingService.Load();
        var loadedEntries = loadingService.GetSnapshot();

        var remainingEntry = Assert.Single(loadedEntries);
        Assert.Equal(VideoIdPrefix + SecondVideoNumber, remainingEntry.VideoId);
        Assert.False(remainingEntry.IsConfirmed);
        Assert.Equal(OneEntryCount, loadingService.GetUnconfirmedCount());
    }

    [Fact]
    public void 壊れたファイルを読み込んでも例外にならず空で始まる()
    {
        File.WriteAllText(Path.Combine(_settingsService.ConfDir, HistoryFileName), BrokenFileContent, System.Text.Encoding.UTF8);

        var service = CreateService();
        var exception = Record.Exception(service.Load);

        Assert.Null(exception);
        Assert.Empty(service.GetSnapshot());
        Assert.Equal(0, service.GetUnconfirmedCount());
    }

    // ===== 補助 =====

    private NotificationHistoryService CreateService() => new(_settingsService, _timeProvider);

    private static ChannelInfo CreateChannel()
    {
        return new ChannelInfo
        {
            ChannelId   = TestChannelId,
            ChannelName = TestChannelName,
        };
    }

    /// <summary>追加順の番号を付けた通常の動画を作る</summary>
    private static VideoInfo CreateVideo(int number)
    {
        return new VideoInfo
        {
            VideoId      = VideoIdPrefix + number,
            Title        = TitlePrefix + number,
            Kind         = VideoKind.Video,
            ThumbnailUrl = TestThumbnailUrl,
        };
    }

    /// <summary>追加順の番号を付けた配信終了済みのライブ（種別の表示名が「アーカイブ」になる）を作る</summary>
    private static VideoInfo CreateArchiveVideo(int number)
    {
        return new VideoInfo
        {
            VideoId      = VideoIdPrefix + number,
            Title        = TitlePrefix + number,
            Kind         = VideoKind.Live,
            ThumbnailUrl = TestThumbnailUrl,
        };
    }
}
