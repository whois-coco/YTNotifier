namespace YTNotifier.Models;

/// <summary>動画一覧・新着履歴の一覧で切り替える種別タブ（並びは画面のタブの並びと同じ）</summary>
public enum VideoListTab
{
    /// <summary>すべての種別</summary>
    All,
    /// <summary>通常動画とプレミア</summary>
    Video,
    /// <summary>ショート</summary>
    Short,
    /// <summary>ライブ（アーカイブ含む）</summary>
    Live
}
