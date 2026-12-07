using YTNotifier.Models;
using YTNotifier.Services;

namespace YTNotifier.Tests.Services;

/// <summary>動画一覧・新着履歴の種別タブの振り分け（VideoListTabService）のテスト</summary>
public class VideoListTabServiceTests
{
    /// <summary>動画一覧のタブごとの件数上限（画面側の値と同じ）</summary>
    private const int TabMaxEntries = 25;

    /// <summary>件数上限の確認に使うショートの件数（上限より多い）</summary>
    private const int ManyShortCount = 30;

    /// <summary>件数上限の確認に使う通常動画の件数（上限より少ない）</summary>
    private const int FewVideoCount = 5;

    /// <summary>テスト用の要素の名前の接頭辞</summary>
    private const string EntryNamePrefix = "entry_";

    /// <summary>テスト用の要素（名前と種別）</summary>
    private sealed record TestEntry(string Name, VideoKind Kind);

    [Theory]
    [InlineData(VideoListTab.All,   VideoKind.Video,    true)]
    [InlineData(VideoListTab.All,   VideoKind.Short,    true)]
    [InlineData(VideoListTab.All,   VideoKind.Live,     true)]
    [InlineData(VideoListTab.All,   VideoKind.Premiere, true)]
    [InlineData(VideoListTab.Video, VideoKind.Video,    true)]
    [InlineData(VideoListTab.Video, VideoKind.Short,    false)]
    [InlineData(VideoListTab.Video, VideoKind.Live,     false)]
    [InlineData(VideoListTab.Video, VideoKind.Premiere, true)]
    [InlineData(VideoListTab.Short, VideoKind.Video,    false)]
    [InlineData(VideoListTab.Short, VideoKind.Short,    true)]
    [InlineData(VideoListTab.Short, VideoKind.Live,     false)]
    [InlineData(VideoListTab.Short, VideoKind.Premiere, false)]
    [InlineData(VideoListTab.Live,  VideoKind.Video,    false)]
    [InlineData(VideoListTab.Live,  VideoKind.Short,    false)]
    [InlineData(VideoListTab.Live,  VideoKind.Live,     true)]
    [InlineData(VideoListTab.Live,  VideoKind.Premiere, false)]
    public void IsKindInTab_各タブに入る種別を判定する(VideoListTab tab, VideoKind kind, bool expected)
    {
        Assert.Equal(expected, VideoListTabService.IsKindInTab(kind, tab));
    }

    [Fact]
    public void FilterByTab_元の順序を保って絞り込む()
    {
        var entries = new List<TestEntry>
        {
            new("first",  VideoKind.Short),
            new("second", VideoKind.Video),
            new("third",  VideoKind.Premiere),
            new("fourth", VideoKind.Live),
            new("fifth",  VideoKind.Video),
        };

        var videoTabNames = VideoListTabService.FilterByTab(entries, entry => entry.Kind, VideoListTab.Video, null)
            .Select(entry => entry.Name);
        var allTabNames = VideoListTabService.FilterByTab(entries, entry => entry.Kind, VideoListTab.All, null)
            .Select(entry => entry.Name);

        Assert.Equal(new[] { "second", "third", "fifth" }, videoTabNames);
        Assert.Equal(entries.Select(entry => entry.Name), allTabNames);
    }

    [Fact]
    public void FilterByTab_件数上限がタブごとに効く()
    {
        var entries = BuildEntries(VideoKind.Short, ManyShortCount)
            .Concat(BuildEntries(VideoKind.Video, FewVideoCount))
            .ToList();

        var allTabEntries   = VideoListTabService.FilterByTab(entries, entry => entry.Kind, VideoListTab.All,   TabMaxEntries);
        var shortTabEntries = VideoListTabService.FilterByTab(entries, entry => entry.Kind, VideoListTab.Short, TabMaxEntries);
        var videoTabEntries = VideoListTabService.FilterByTab(entries, entry => entry.Kind, VideoListTab.Video, TabMaxEntries);
        var liveTabEntries  = VideoListTabService.FilterByTab(entries, entry => entry.Kind, VideoListTab.Live,  TabMaxEntries);

        Assert.Equal(TabMaxEntries, allTabEntries.Count);
        Assert.Equal(TabMaxEntries, shortTabEntries.Count);
        Assert.Equal(FewVideoCount, videoTabEntries.Count);
        Assert.Empty(liveTabEntries);
        Assert.All(videoTabEntries, entry => Assert.Equal(VideoKind.Video, entry.Kind));
    }

    [Fact]
    public void FilterByTab_上限なしなら全件を返す()
    {
        var entries = BuildEntries(VideoKind.Short, ManyShortCount)
            .Concat(BuildEntries(VideoKind.Video, FewVideoCount))
            .ToList();

        var allTabEntries   = VideoListTabService.FilterByTab(entries, entry => entry.Kind, VideoListTab.All,   null);
        var shortTabEntries = VideoListTabService.FilterByTab(entries, entry => entry.Kind, VideoListTab.Short, null);

        Assert.Equal(entries.Count, allTabEntries.Count);
        Assert.Equal(ManyShortCount, shortTabEntries.Count);
    }

    /// <summary>指定の種別の要素を指定件数だけ作る</summary>
    private static IEnumerable<TestEntry> BuildEntries(VideoKind kind, int count)
    {
        return Enumerable.Range(0, count)
            .Select(index => new TestEntry($"{EntryNamePrefix}{kind}_{index}", kind));
    }
}
