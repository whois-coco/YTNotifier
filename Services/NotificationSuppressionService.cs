using System.Runtime.InteropServices;
using Microsoft.Toolkit.Uwp.Notifications;
using Microsoft.Win32;
using Windows.UI.Notifications;
using YTNotifier.Models;

namespace YTNotifier.Services;

/// <summary>
/// YTNotifier の通知ウィンドウを「今、出してよいか」を判定する。
/// Windows への問い合わせ（<see cref="QueryEnvironment"/>）と、その結果から出す・出さないを決める処理（<see cref="Decide"/>）を分け、
/// 後者は Windows の状態に頼らずに自動テストできるようにしている。
/// 問い合わせ・読み取りに失敗した項目は「出す」側として扱う（通知の取りこぼしを避けるため）
/// </summary>
internal static class NotificationSuppressionService
{
    /// <summary>Windows の通知全体のオン・オフが入っている場所（現在のユーザー）</summary>
    private const string PushNotificationsRegistryKeyPath = @"Software\Microsoft\Windows\CurrentVersion\PushNotifications";

    /// <summary>Windows の通知全体のオン・オフの値の名前（0 ならオフ。値がなければオン）</summary>
    private const string ToastEnabledRegistryValueName = "ToastEnabled";

    /// <summary>通知全体がオフを表す値</summary>
    private const int ToastDisabledRegistryValue = 0;

    /// <summary>問い合わせ成功を表す戻り値（S_OK）</summary>
    private const int HResultSuccess = 0;

    // ===== 理由の表記（ログ用） =====
    private const string ReasonLabelFullScreen          = "全画面";
    private const string ReasonLabelPresentation        = "プレゼンテーション中";
    private const string ReasonLabelAllNotificationsOff = "Windows の通知全体がオフ";
    private const string ReasonLabelAppNotificationsOff = "Windows の設定で YTNotifier の通知がオフ";
    private const string ReasonLabelNone                = "なし";

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int notificationState);

    /// <summary>Windows に問い合わせて、今の状態で通知ウィンドウを出してよいかを判定する。出してよければ None</summary>
    internal static NotificationSuppressionReason Evaluate()
        => Decide(QueryEnvironment());

    /// <summary>
    /// Windows の状態の読み取り結果から、出す・出さないとその理由を決める（Windows の状態に頼らない純粋な処理）。
    /// 全画面・プレゼンテーション中 → 通知全体オフ → アプリの通知オフ の順に見る。読み取り失敗（Unknown・null）は「出す」側
    /// </summary>
    internal static NotificationSuppressionReason Decide(NotificationEnvironmentState environment)
    {
        switch (environment.ForegroundState)
        {
            case UserNotificationState.Busy:
            case UserNotificationState.RunningD3DFullScreen:
            case UserNotificationState.App:
                return NotificationSuppressionReason.FullScreen;
            case UserNotificationState.PresentationMode:
                return NotificationSuppressionReason.Presentation;
        }

        if (environment.IsToastEnabledGlobally == false)
            return NotificationSuppressionReason.AllNotificationsOff;

        if (environment.IsAppNotificationAllowed == false)
            return NotificationSuppressionReason.AppNotificationsOff;

        return NotificationSuppressionReason.None;
    }

    /// <summary>出さない理由のログ用の表記</summary>
    internal static string GetReasonLabel(NotificationSuppressionReason reason) => reason switch
    {
        NotificationSuppressionReason.FullScreen          => ReasonLabelFullScreen,
        NotificationSuppressionReason.Presentation        => ReasonLabelPresentation,
        NotificationSuppressionReason.AllNotificationsOff => ReasonLabelAllNotificationsOff,
        NotificationSuppressionReason.AppNotificationsOff => ReasonLabelAppNotificationsOff,
        _                                                 => ReasonLabelNone,
    };

    /// <summary>Windows の状態を読み取る。失敗した項目は Unknown・null にする</summary>
    private static NotificationEnvironmentState QueryEnvironment()
        => new(QueryForegroundState(), QueryToastEnabledGlobally(), QueryAppNotificationAllowed());

    /// <summary>「今、通知を出してよい状態か」を Windows に問い合わせる。失敗したときは Unknown</summary>
    private static UserNotificationState QueryForegroundState()
    {
        try
        {
            var hresult = SHQueryUserNotificationState(out var notificationState);
            if (hresult != HResultSuccess) return UserNotificationState.Unknown;

            return Enum.IsDefined(typeof(UserNotificationState), notificationState)
                ? (UserNotificationState)notificationState
                : UserNotificationState.Unknown;
        }
        catch
        {
            return UserNotificationState.Unknown;
        }
    }

    /// <summary>Windows の通知全体がオンかを読む。値がなければオン、読み取りに失敗したときは null</summary>
    private static bool? QueryToastEnabledGlobally()
    {
        try
        {
            using var pushNotificationsKey = Registry.CurrentUser.OpenSubKey(PushNotificationsRegistryKeyPath);
            var toastEnabledValue = pushNotificationsKey?.GetValue(ToastEnabledRegistryValueName);
            if (toastEnabledValue is int toastEnabledNumber)
                return toastEnabledNumber != ToastDisabledRegistryValue;

            return true;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Windows の設定で YTNotifier の通知が許可されているかを、トースト用部品から読む。読み取りに失敗したときは null</summary>
    private static bool? QueryAppNotificationAllowed()
    {
        try
        {
            return ToastNotificationManagerCompat.CreateToastNotifier().Setting == NotificationSetting.Enabled;
        }
        catch
        {
            return null;
        }
    }
}
