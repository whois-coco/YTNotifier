namespace YTNotifier.Models;

/// <summary>チャンネル詳細画面を開いた時点の設定の控え（取り消し・変更ログの比較元）</summary>
public sealed class ChannelSettingsSnapshot
{
    public bool NotifyVideo { get; init; }
    public bool NotifyShort { get; init; }
    public bool NotifyLive { get; init; }
    public UpcomingNotifyMode PremiereUpcomingNotifyMode { get; init; }
    public int PremiereUpcomingNotifyLeadMinutes { get; init; }
    public UpcomingNotifyMode LiveUpcomingNotifyMode { get; init; }
    public int LiveUpcomingNotifyLeadMinutes { get; init; }
    /// <summary>スロットの複製（元のスロットとは別のオブジェクト）</summary>
    public List<FocusSlot> FocusSlots { get; init; } = new();
}

/// <summary>チャンネル詳細画面で編集した結果（保存時に画面からサービスへ渡す）</summary>
public sealed class ChannelSettingsEdit
{
    /// <summary>種別ごとのスロット一覧。並び順は AppConstants.KindSlotKinds と同じ（0=動画 1=Short 2=ライブ）</summary>
    public List<List<FocusSlot>> KindSlots { get; init; } = new();
    public UpcomingNotifyMode PremiereUpcomingNotifyMode { get; init; }
    public int PremiereUpcomingNotifyLeadMinutes { get; init; }
    public UpcomingNotifyMode LiveUpcomingNotifyMode { get; init; }
    public int LiveUpcomingNotifyLeadMinutes { get; init; }
}

/// <summary>チャンネル追加画面で選ばれた設定</summary>
public sealed class ChannelAddSettings
{
    public string? CategoryId { get; init; }
    public bool IsDormant { get; init; }
    public bool NotifyVideo { get; init; }
    public bool NotifyShort { get; init; }
    public bool NotifyLive { get; init; }
    /// <summary>詳細設定のスロット。タブを作っていない場合は null</summary>
    public List<FocusSlot>? FocusSlots { get; init; }
}
