using Newtonsoft.Json;

namespace YTNotifier.Models;

/// <summary>
/// 新着履歴の1件分。通知した動画を、メイン画面下部の「新着 ○件」と新着履歴の一覧で見返すために残す。
/// conf\notification_history.json に新しい順で保存する
/// </summary>
public class NotificationHistoryEntry
{
    [JsonProperty("videoId")]
    public string VideoId { get; set; } = string.Empty;

    [JsonProperty("channelId")]
    public string ChannelId { get; set; } = string.Empty;

    [JsonProperty("channelName")]
    public string ChannelName { get; set; } = string.Empty;

    [JsonProperty("title")]
    public string Title { get; set; } = string.Empty;

    [JsonProperty("kind")]
    [JsonConverter(typeof(Newtonsoft.Json.Converters.StringEnumConverter))]
    public VideoKind Kind { get; set; } = VideoKind.Video;

    /// <summary>通知時の種別の表示名（VideoInfo.KindLabel）。「アーカイブ」などをそのまま残すため種別とは別に持つ</summary>
    [JsonProperty("kindLabel")]
    public string KindLabel { get; set; } = string.Empty;

    [JsonProperty("thumbnailUrl")]
    public string? ThumbnailUrl { get; set; }

    /// <summary>通知した時刻（ローカル時刻）</summary>
    [JsonProperty("notifiedAt")]
    public DateTime NotifiedAt { get; set; }

    /// <summary>新着履歴の一覧を開いて確認済みになったか</summary>
    [JsonProperty("isConfirmed")]
    public bool IsConfirmed { get; set; } = false;
}
