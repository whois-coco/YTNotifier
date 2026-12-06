using System.Windows.Media;

namespace YTNotifier.Models;

/// <summary>
/// Windows が答える「今、通知を出してよい状態か」（SHQueryUserNotificationState の答え）。
/// 数値は Windows の定義（QUERY_USER_NOTIFICATION_STATE）と同じ。問い合わせに失敗したときは Unknown
/// </summary>
public enum UserNotificationState
{
    Unknown              = 0,  // 問い合わせ失敗
    NotPresent           = 1,  // 画面のロック中・ユーザー切り替え中など
    Busy                 = 2,  // 一番手前のウィンドウが全画面
    RunningD3DFullScreen = 3,  // 画面を独占する方式の全画面（ゲームなど）
    PresentationMode     = 4,  // プレゼンテーション中
    AcceptsNotifications = 5,  // 通知を出してよい
    QuietTime            = 6,  // 静かにする時間帯（集中モードとは連動しないため判定に使わない）
    App                  = 7,  // ストアアプリの全画面
}

/// <summary>通知を出すかどうかの判定に使う、Windows の状態の読み取り結果。読み取りに失敗した項目は null（または Unknown）</summary>
/// <param name="ForegroundState">「今、通知を出してよい状態か」の答え</param>
/// <param name="IsToastEnabledGlobally">Windows の通知全体がオンか</param>
/// <param name="IsAppNotificationAllowed">Windows の設定で YTNotifier の通知が許可されているか</param>
public sealed record NotificationEnvironmentState(
    UserNotificationState ForegroundState,
    bool? IsToastEnabledGlobally,
    bool? IsAppNotificationAllowed);

/// <summary>通知ウィンドウを出さない理由。None は「出す」</summary>
public enum NotificationSuppressionReason
{
    None,                 // 出す
    FullScreen,           // 一番手前のウィンドウが全画面（画面を独占する方式・ストアアプリを含む）
    Presentation,         // プレゼンテーション中
    AllNotificationsOff,  // Windows の通知全体がオフ
    AppNotificationsOff,  // Windows の設定で YTNotifier の通知がオフ
}

/// <summary>メイン画面内に通知ウィンドウを出せるかの判定に使う、メイン画面の状態</summary>
/// <param name="IsVisible">表示中か（トレイ格納中は false）</param>
/// <param name="IsMinimized">最小化されているか</param>
public sealed record MainWindowDisplayState(bool IsVisible, bool IsMinimized);

/// <summary>通知ウィンドウに出す通知の種類（クリックしたときの動きが変わる）</summary>
public enum AppNotificationKind
{
    NewVideo,          // 新着
    QuotaExceeded,     // チェック回数の上限到達
    ChannelRecovered,  // チャンネル復旧
    Test,              // テスト通知
}

/// <summary>通知ウィンドウ1件分の表示内容</summary>
public sealed class AppNotificationContent
{
    /// <summary>通知の種類</summary>
    public required AppNotificationKind Kind { get; init; }

    /// <summary>サムネイル通知の見た目にするか（false はデフォルト通知の見た目）</summary>
    public bool IsThumbnailStyle { get; init; }

    /// <summary>1行目（デフォルト通知は「チャンネル名  [種別]」、サムネイル通知は種別）</summary>
    public required string HeaderText { get; init; }

    /// <summary>2行目（動画タイトル・本文）</summary>
    public required string BodyText { get; init; }

    /// <summary>サムネイル通知の下に添えるチャンネル名。なければ null</summary>
    public string? AttributionText { get; init; }

    /// <summary>丸いアイコン（チャンネルアイコン・アプリアイコン）。なければ null</summary>
    public ImageSource? Icon { get; init; }

    /// <summary>サムネイル通知の大きな画像。なければ null</summary>
    public ImageSource? Thumbnail { get; init; }

    /// <summary>クリックで開くチャンネルのID。なければ null</summary>
    public string? ChannelId { get; init; }

    /// <summary>クリックで開く動画のURL。なければ null</summary>
    public string? VideoUrl { get; init; }
}
