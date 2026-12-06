using YTNotifier.Models;

namespace YTNotifier.Services;

/// <summary>
/// 動画一覧・新着履歴の種別タブの振り分け（画面を呼ばず、結果を返すだけ）。
/// タブの表示名などの文言は画面側で持つ
/// </summary>
public static class VideoListTabService
{
    /// <summary>
    /// 指定の種別がタブに入るかを判定する。
    /// 全て＝常に入る／動画＝通常動画とプレミア／ショート＝ショート／ライブ＝ライブ
    /// </summary>
    public static bool IsKindInTab(VideoKind kind, VideoListTab tab)
    {
        return tab switch
        {
            VideoListTab.All   => true,
            VideoListTab.Video => kind is VideoKind.Video or VideoKind.Premiere,
            VideoListTab.Short => kind == VideoKind.Short,
            VideoListTab.Live  => kind == VideoKind.Live,
            _                  => false
        };
    }

    /// <summary>
    /// 一覧をタブで絞り込み、元の順序を保ったまま返す。
    /// 件数上限を指定した場合は絞り込んだ後に先頭から上限件数までに切り詰める（null は上限なし）
    /// </summary>
    /// <param name="entries">元の一覧</param>
    /// <param name="kindSelector">要素から種別を取り出す関数</param>
    /// <param name="tab">絞り込むタブ</param>
    /// <param name="maxEntries">件数上限。null は上限なし</param>
    public static List<TEntry> FilterByTab<TEntry>(IEnumerable<TEntry> entries, Func<TEntry, VideoKind> kindSelector,
        VideoListTab tab, int? maxEntries)
    {
        var filteredEntries = entries.Where(entry => IsKindInTab(kindSelector(entry), tab));
        return maxEntries.HasValue
            ? filteredEntries.Take(maxEntries.Value).ToList()
            : filteredEntries.ToList();
    }
}
