using YTNotifier.Models;
using YTNotifier.Services;

namespace YTNotifier.Tests.Services;

/// <summary>通知ウィンドウを出す・出さないの判定（NotificationSuppressionService.Decide）のテスト</summary>
public class NotificationSuppressionServiceTests
{
    /// <summary>Windows の通知全体・アプリの通知がどちらもオンの状態で、手前の状態だけを変えたもの</summary>
    private static NotificationEnvironmentState WithForeground(UserNotificationState foregroundState)
        => new(foregroundState, IsToastEnabledGlobally: true, IsAppNotificationAllowed: true);

    [Theory]
    [InlineData(UserNotificationState.Busy)]
    [InlineData(UserNotificationState.RunningD3DFullScreen)]
    [InlineData(UserNotificationState.App)]
    public void Decide_全画面のときは全画面を理由に出さない(UserNotificationState foregroundState)
    {
        var reason = NotificationSuppressionService.Decide(WithForeground(foregroundState));

        Assert.Equal(NotificationSuppressionReason.FullScreen, reason);
    }

    [Fact]
    public void Decide_プレゼンテーション中はプレゼンを理由に出さない()
    {
        var reason = NotificationSuppressionService.Decide(WithForeground(UserNotificationState.PresentationMode));

        Assert.Equal(NotificationSuppressionReason.Presentation, reason);
    }

    [Theory]
    [InlineData(UserNotificationState.AcceptsNotifications)]
    [InlineData(UserNotificationState.QuietTime)]
    [InlineData(UserNotificationState.NotPresent)]
    public void Decide_全画面でもプレゼンでもなく通知がオンなら出す(UserNotificationState foregroundState)
    {
        var reason = NotificationSuppressionService.Decide(WithForeground(foregroundState));

        Assert.Equal(NotificationSuppressionReason.None, reason);
    }

    [Fact]
    public void Decide_Windowsの通知全体がオフなら出さない()
    {
        var environment = new NotificationEnvironmentState(UserNotificationState.AcceptsNotifications,
            IsToastEnabledGlobally: false, IsAppNotificationAllowed: true);

        var reason = NotificationSuppressionService.Decide(environment);

        Assert.Equal(NotificationSuppressionReason.AllNotificationsOff, reason);
    }

    [Fact]
    public void Decide_アプリの通知がオフなら出さない()
    {
        var environment = new NotificationEnvironmentState(UserNotificationState.AcceptsNotifications,
            IsToastEnabledGlobally: true, IsAppNotificationAllowed: false);

        var reason = NotificationSuppressionService.Decide(environment);

        Assert.Equal(NotificationSuppressionReason.AppNotificationsOff, reason);
    }

    [Fact]
    public void Decide_全画面と通知オフが重なったら全画面を優先する()
    {
        var environment = new NotificationEnvironmentState(UserNotificationState.Busy,
            IsToastEnabledGlobally: false, IsAppNotificationAllowed: false);

        var reason = NotificationSuppressionService.Decide(environment);

        Assert.Equal(NotificationSuppressionReason.FullScreen, reason);
    }

    [Fact]
    public void Decide_通知全体オフとアプリの通知オフが重なったら通知全体オフを優先する()
    {
        var environment = new NotificationEnvironmentState(UserNotificationState.AcceptsNotifications,
            IsToastEnabledGlobally: false, IsAppNotificationAllowed: false);

        var reason = NotificationSuppressionService.Decide(environment);

        Assert.Equal(NotificationSuppressionReason.AllNotificationsOff, reason);
    }

    [Fact]
    public void Decide_問い合わせと読み取りがすべて失敗したら出す()
    {
        var environment = new NotificationEnvironmentState(UserNotificationState.Unknown,
            IsToastEnabledGlobally: null, IsAppNotificationAllowed: null);

        var reason = NotificationSuppressionService.Decide(environment);

        Assert.Equal(NotificationSuppressionReason.None, reason);
    }

    [Fact]
    public void Decide_手前の状態の問い合わせだけ失敗しても通知オフなら出さない()
    {
        var environment = new NotificationEnvironmentState(UserNotificationState.Unknown,
            IsToastEnabledGlobally: true, IsAppNotificationAllowed: false);

        var reason = NotificationSuppressionService.Decide(environment);

        Assert.Equal(NotificationSuppressionReason.AppNotificationsOff, reason);
    }
}
