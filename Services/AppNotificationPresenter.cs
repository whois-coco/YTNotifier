using System.Windows.Media;
using System.Windows.Media.Imaging;
using YTNotifier.Constants;
using YTNotifier.Models;
using Application = System.Windows.Application;

namespace YTNotifier.Services;

/// <summary>
/// 通知ウィンドウを実際に表示する側（メイン画面の中）の受け口。
/// 表示する側は、下からせり上げて出し、一定時間後またはクリック・✕で引っ込めて消す
/// </summary>
internal interface IAppNotificationHost
{
    /// <summary>
    /// 通知1件をせり上げて表示する。画面スレッドで呼ぶ。
    /// 本文がクリックされたら clicked を呼び、引っ込み終わって消えたら closed を呼ぶ
    /// </summary>
    void ShowCard(AppNotificationContent content, Action<AppNotificationContent> clicked, Action closed);
}

/// <summary>
/// 同時に見せる件数の上限つきの順番待ち。上限を超えた分は待たせ、1件消えるたびに古い順に出す（画面を使わない純粋な処理）
/// </summary>
internal sealed class AppNotificationSlotQueue<TItem>
{
    private readonly int _maxVisibleCount;
    private readonly Queue<TItem> _waitingItems = new();
    private int _visibleCount;

    internal AppNotificationSlotQueue(int maxVisibleCount)
    {
        _maxVisibleCount = maxVisibleCount;
    }

    /// <summary>表示中の件数</summary>
    internal int VisibleCount => _visibleCount;

    /// <summary>待っている件数</summary>
    internal int WaitingCount => _waitingItems.Count;

    /// <summary>1件追加する。空きがあれば表示中に数えて true（すぐ出す）、なければ待たせて false</summary>
    internal bool TryEnqueue(TItem item)
    {
        if (_visibleCount < _maxVisibleCount)
        {
            _visibleCount++;
            return true;
        }

        _waitingItems.Enqueue(item);
        return false;
    }

    /// <summary>表示中の1件が消えた。待っているものがあれば表示中に数えて返す（true）</summary>
    internal bool TryReleaseAndDequeue(out TItem? nextItem)
    {
        if (_visibleCount > 0)
            _visibleCount--;

        if (_waitingItems.Count > 0 && _visibleCount < _maxVisibleCount)
        {
            nextItem = _waitingItems.Dequeue();
            _visibleCount++;
            return true;
        }

        nextItem = default;
        return false;
    }
}

/// <summary>
/// YTNotifier の通知ウィンドウの表示を管理する。
/// 「出す・出さない」の判定・メイン画面内に出せるかの判定・同時表示の上限と順番待ち・クリックしたときの動き・
/// 新着通知に伴う通知回数の加算／通知音／タスクバー点滅／送信ログを受け持つ。実際の描画とアニメーションは表示する側（<see cref="IAppNotificationHost"/>）が行う
/// </summary>
internal sealed class AppNotificationPresenter
{
    /// <summary>同時に見せる最大件数（メイン画面を覆いすぎないため）</summary>
    internal const int MaxVisibleNotificationCount = 3;

    /// <summary>アプリ全体で1つだけ使う表示管理</summary>
    internal static AppNotificationPresenter Instance { get; } = new();

    private readonly AppNotificationSlotQueue<AppNotificationContent> _slotQueue = new(MaxVisibleNotificationCount);

    private SettingsService?             _settingsService;
    private IAppNotificationHost?        _mainWindowHost;
    private Func<MainWindowDisplayState>? _getMainWindowState;

    private AppNotificationPresenter()
    {
    }

    /// <summary>
    /// 表示する側を登録する。メイン画面の起動時（監視開始より前）に1回呼ぶ。
    /// 登録されるまでに来た通知ウィンドウの通知は表示しない
    /// </summary>
    internal void AttachHosts(SettingsService settingsService, IAppNotificationHost mainWindowHost,
        Func<MainWindowDisplayState> getMainWindowState)
    {
        _settingsService    = settingsService;
        _mainWindowHost     = mainWindowHost;
        _getMainWindowState = getMainWindowState;
    }

    /// <summary>
    /// メイン画面内に通知ウィンドウを出せるかを返す（画面を使わない純粋な処理）。
    /// 出せる条件：表示中（トレイ格納中でない）・かつ最小化されていない。他のウィンドウの裏にあっても出せるとみなす
    /// </summary>
    internal static bool CanShowInMainWindow(MainWindowDisplayState mainWindowState)
        => mainWindowState.IsVisible && !mainWindowState.IsMinimized;

    // ============================================================
    // 通知ごとの入口（NotificationSender から呼ぶ。どのスレッドから呼んでもよい）
    // ============================================================

    /// <summary>
    /// 新着動画の通知を出す。今のトーストと同じく通知回数の加算・通知音・タスクバー点滅・送信ログを行う。
    /// 「出さない」と判定したときは、通知ウィンドウ・通知音・タスクバー点滅を行わず、理由つきのログを残す
    /// </summary>
    internal async Task ShowVideoNotificationAsync(
        SettingsService settingsService,
        string channelName, string videoTitle, string kindLabel, string videoUrl,
        string channelId, VideoKind kind, string? channelThumbnailUrl, string? videoThumbnailUrl)
    {
        try
        {
            var settings          = settingsService.Settings;
            var suppressionReason = NotificationSuppressionService.Evaluate();

            if (suppressionReason == NotificationSuppressionReason.None)
            {
                var isThumbnailStyle = settings.ToastStyle == ToastStyle.Thumbnail;
                var channelIcon      = string.IsNullOrEmpty(channelThumbnailUrl)
                    ? null
                    : await ImageCacheService.GetOrDownloadIconAsync(channelThumbnailUrl).ConfigureAwait(false);
                var videoThumbnail   = isThumbnailStyle
                    ? await LoadVideoThumbnailAsync(videoThumbnailUrl, videoUrl, channelId, kind).ConfigureAwait(false)
                    : null;

                var content = new AppNotificationContent
                {
                    Kind             = AppNotificationKind.NewVideo,
                    IsThumbnailStyle = isThumbnailStyle,
                    HeaderText       = isThumbnailStyle
                        ? kindLabel
                        : string.Format(AppConstants.NotificationHeaderFormat, channelName, kindLabel),
                    BodyText         = videoTitle,
                    AttributionText  = isThumbnailStyle ? channelName : null,
                    Icon             = channelIcon,
                    Thumbnail        = videoThumbnail,
                    ChannelId        = channelId,
                    VideoUrl         = videoUrl,
                };
                EnqueueOnDispatcher(content);
            }
            else
            {
                AppLogger.Log(LogMsg.AppNotificationSuppressed, null,
                    NotificationSuppressionService.GetReasonLabel(suppressionReason), videoTitle);
            }

            settingsService.UsageStats.AddNotificationCount();

            if (suppressionReason == NotificationSuppressionReason.None)
            {
                if (settings.NotificationSound)
                    NotificationService.PlaySound(settingsService, kind);

                if (settings.FlashTaskbar)
                    Application.Current?.Dispatcher.BeginInvoke(NotificationService.FlashTaskbar);
            }

            AppLogger.Log(LogMsg.NotificationSent, channelName, videoTitle);
        }
        catch (Exception ex)
        {
            AppLogger.Log(LogMsg.NotifyFailed, null, ex.Message);
        }
    }

    /// <summary>チェック回数の上限到達の通知を出す（ミュート状態に関わらず出す。「出さない」判定には従う）</summary>
    internal void ShowQuotaExceededNotification(DateTime resumeAt)
    {
        try
        {
            var suppressionReason = NotificationSuppressionService.Evaluate();
            if (suppressionReason != NotificationSuppressionReason.None)
            {
                AppLogger.Log(LogMsg.AppNotificationSuppressed, null,
                    NotificationSuppressionService.GetReasonLabel(suppressionReason), AppConstants.QuotaExceededNotificationTitle);
                return;
            }

            var resumeText = resumeAt.ToString(AppConstants.QuotaExceededResumeTimeFormat);
            EnqueueOnDispatcher(new AppNotificationContent
            {
                Kind       = AppNotificationKind.QuotaExceeded,
                HeaderText = AppConstants.QuotaExceededNotificationTitle,
                BodyText   = string.Format(AppConstants.QuotaExceededNotificationBodyFormat, resumeText),
            });
        }
        catch (Exception ex)
        {
            AppLogger.Log(LogMsg.NotifyFailed, null, ex.Message);
        }
    }

    /// <summary>チャンネル復旧の通知を出す（テキストのみ・無音。「出さない」判定には従う）</summary>
    internal void ShowChannelRecoveredNotification(string channelName, string channelId)
    {
        try
        {
            var suppressionReason = NotificationSuppressionService.Evaluate();
            if (suppressionReason != NotificationSuppressionReason.None)
            {
                AppLogger.Log(LogMsg.AppNotificationSuppressed, null,
                    NotificationSuppressionService.GetReasonLabel(suppressionReason), channelName);
                return;
            }

            EnqueueOnDispatcher(new AppNotificationContent
            {
                Kind       = AppNotificationKind.ChannelRecovered,
                HeaderText = channelName,
                BodyText   = AppConstants.ChannelRecoveredNotificationMessage,
                ChannelId  = channelId,
            });
        }
        catch (Exception ex)
        {
            AppLogger.Log(LogMsg.NotifyFailed, null, ex.Message);
        }
    }

    /// <summary>
    /// テスト通知を出す（通知スタイルに従う）。ボタンを押した直後の確認のため「出さない」判定は無視して必ず出す。
    /// 今と同じく「デスクトップ通知」OFF のときは表示せず、音だけ鳴らす
    /// </summary>
    internal void ShowTestNotification(SettingsService settingsService)
    {
        try
        {
            var settings = settingsService.Settings;
            if (settings.ShowDesktopNotification)
            {
                var isThumbnailStyle = settings.ToastStyle == ToastStyle.Thumbnail;
                var appIcon          = LoadAppIcon();
                EnqueueOnDispatcher(new AppNotificationContent
                {
                    Kind             = AppNotificationKind.Test,
                    IsThumbnailStyle = isThumbnailStyle,
                    HeaderText       = isThumbnailStyle
                        ? string.Format(AppConstants.NotificationKindTagFormat, AppConstants.TestNotificationKindLabel)
                        : string.Format(AppConstants.NotificationHeaderFormat, AppConstants.AppName, AppConstants.TestNotificationKindLabel),
                    BodyText         = AppConstants.TestNotificationBodyText,
                    AttributionText  = isThumbnailStyle ? AppConstants.AppName : null,
                    Icon             = appIcon,
                    Thumbnail        = isThumbnailStyle ? appIcon : null,
                });
            }

            if (settings.NotificationSound)
                NotificationService.PlayTestSound(settingsService);

            AppLogger.Log(LogMsg.TestNotifySent);
        }
        catch (Exception ex)
        {
            AppLogger.Log(LogMsg.TestNotifyFailedNS, null, ex.Message);
        }
    }

    // ============================================================
    // 表示の管理（ここから下は画面スレッドで動く）
    // ============================================================

    /// <summary>画面スレッドへ回して順番待ちに入れる。画面（Application.Current）がなければ何もしない</summary>
    private void EnqueueOnDispatcher(AppNotificationContent content)
    {
        Application.Current?.Dispatcher.InvokeAsync(() => Enqueue(content));
    }

    /// <summary>順番待ちに入れ、空きがあればすぐ出す。表示する側が未登録なら何もしない</summary>
    private void Enqueue(AppNotificationContent content)
    {
        if (_mainWindowHost == null || _getMainWindowState == null) return;

        if (_slotQueue.TryEnqueue(content))
            Display(content);
    }

    /// <summary>
    /// 今のメイン画面の状態で出せるかを判定し、出せるときはメイン画面内の表示する側へ渡す。
    /// 出せないとき（トレイ格納中・最小化中）は表示せずにログを残し、その1件を消えた扱いにして次へ進める
    /// </summary>
    private void Display(AppNotificationContent content)
    {
        try
        {
            var mainWindowHost     = _mainWindowHost;
            var getMainWindowState = _getMainWindowState;
            if (mainWindowHost == null || getMainWindowState == null)
            {
                OnCardClosed();
                return;
            }

            if (!CanShowInMainWindow(getMainWindowState()))
            {
                AppLogger.Log(LogMsg.AppNotificationMainWindowHidden, null, content.BodyText);
                OnCardClosed();
                return;
            }

            mainWindowHost.ShowCard(content, OnCardClicked, OnCardClosed);
        }
        catch (Exception ex)
        {
            AppLogger.Log(LogMsg.NotifyFailed, null, ex.Message);
            OnCardClosed();
        }
    }

    /// <summary>1件消えたら、待っているものがあれば次を出す</summary>
    private void OnCardClosed()
    {
        if (_slotQueue.TryReleaseAndDequeue(out var nextContent) && nextContent != null)
            Display(nextContent);
    }

    /// <summary>
    /// 本文のクリック。新着はトースト通知のクリックと同じ処理（チャンネルが見つからなければ動画URLをブラウザで開く）、
    /// チャンネル復旧は同じ処理に動画URLなしで渡す。上限到達・テストは何もしない（閉じるのは表示する側が行う）
    /// </summary>
    private async void OnCardClicked(AppNotificationContent content)
    {
        try
        {
            switch (content.Kind)
            {
                case AppNotificationKind.NewVideo:
                {
                    var channel = FindChannel(content.ChannelId);
                    if (channel != null && NotificationService.OpenVideoFromToast != null)
                    {
                        await NotificationService.OpenVideoFromToast(channel, content.VideoUrl);
                        return;
                    }

                    if (!string.IsNullOrEmpty(content.VideoUrl))
                        BrowserLaunchHelper.OpenUrl(content.VideoUrl);
                    return;
                }
                case AppNotificationKind.ChannelRecovered:
                {
                    var channel = FindChannel(content.ChannelId);
                    if (channel != null && NotificationService.OpenVideoFromToast != null)
                        await NotificationService.OpenVideoFromToast(channel, null);
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            AppLogger.Log(LogMsg.NotifyFailed, null, ex.Message);
        }
    }

    private ChannelInfo? FindChannel(string? channelId)
    {
        if (_settingsService == null || string.IsNullOrEmpty(channelId)) return null;

        return _settingsService.Channels.GetChannelsSnapshot()
            .FirstOrDefault(c => c.ChannelId == channelId);
    }

    // ============================================================
    // 画像の取得（取得できない場合は画像なしで表示する）
    // ============================================================

    /// <summary>動画サムネイルを既存の画像キャッシュから取得する。URL がない・取得できないときは null</summary>
    private static async Task<ImageSource?> LoadVideoThumbnailAsync(string? videoThumbnailUrl, string videoUrl, string channelId, VideoKind kind)
    {
        if (string.IsNullOrEmpty(videoThumbnailUrl)) return null;

        var videoId = videoUrl.StartsWith(YouTubeConstants.WatchUrlBase)
            ? videoUrl.Substring(YouTubeConstants.WatchUrlBase.Length)
            : string.Empty;
        return await ImageCacheService.GetOrDownloadThumbnailAsync(videoThumbnailUrl, channelId, kind, videoId).ConfigureAwait(false);
    }

    /// <summary>埋め込みリソースのアプリアイコンを読み込む。失敗時は null</summary>
    private static ImageSource? LoadAppIcon()
    {
        try
        {
            var appIcon = new BitmapImage();
            appIcon.BeginInit();
            appIcon.UriSource   = new Uri(AppConstants.AppIconPngPackUri);
            appIcon.CacheOption = BitmapCacheOption.OnLoad;
            appIcon.EndInit();
            appIcon.Freeze();
            return appIcon;
        }
        catch
        {
            return null;
        }
    }
}
