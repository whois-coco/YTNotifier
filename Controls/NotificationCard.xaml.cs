using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using YTNotifier.Models;
using UserControl = System.Windows.Controls.UserControl;

namespace YTNotifier.Controls;

/// <summary>
/// 通知1件分の表示部品。メイン画面内で使う。
/// 下からせり上がって出て、表示時間が過ぎるか ✕・クリックで下へ引っ込む（マウスが乗っている間は消えるまでの時間を止める）。
/// 引っ込み終わったら <see cref="Closed"/> を通知する。置き場所（親の並びからの取り外し）は表示する側が行う
/// </summary>
public partial class NotificationCard : UserControl
{
    /// <summary>表示時間（秒）。Coco の指定による値</summary>
    private const double DisplayDurationSeconds = 5;

    /// <summary>せり上がりのアニメーション時間（ミリ秒）</summary>
    private const double SlideInDurationMilliseconds = 250;

    /// <summary>引っ込みのアニメーション時間（ミリ秒）</summary>
    private const double SlideOutDurationMilliseconds = 200;

    /// <summary>引っ込んだ位置へ、部品の高さに加えて余分にずらす量。並びの下側の余白分も確実に見えなくするため</summary>
    private const double HiddenExtraOffset = 16;

    /// <summary>引っ込んだ位置（下へずらす量）</summary>
    private double HiddenOffset => ActualHeight + Margin.Top + HiddenExtraOffset;

    private readonly AppNotificationContent _content;
    private readonly DispatcherTimer _dismissTimer;

    /// <summary>消えるまでの残り時間（マウスが乗って止めたときに、残りから再開するため）</summary>
    private TimeSpan _remainingDisplayTime = TimeSpan.FromSeconds(DisplayDurationSeconds);

    /// <summary>消えるまでの時間を最後に動かし始めた時刻</summary>
    private DateTime _dismissTimerStartedAt;

    private bool _isClosing;

    /// <summary>本文がクリックされた（✕は含まない）</summary>
    public event Action<AppNotificationContent>? Clicked;

    /// <summary>引っ込み終わった</summary>
    public event Action<NotificationCard>? Closed;

    public NotificationCard(AppNotificationContent content)
    {
        InitializeComponent();
        _content = content;
        ApplyContent(content);

        _dismissTimer = new DispatcherTimer();
        _dismissTimer.Tick += DismissTimer_Tick;

        MouseEnter += Card_MouseEnter;
        MouseLeave += Card_MouseLeave;
        Loaded     += Card_Loaded;
    }

    /// <summary>表示内容を部品へ反映する。画像がないときは画像の枠を出さない</summary>
    private void ApplyContent(AppNotificationContent content)
    {
        HeaderTextBlock.Text = content.HeaderText;
        BodyTextBlock.Text   = content.BodyText;

        if (!string.IsNullOrEmpty(content.AttributionText))
        {
            AttributionTextBlock.Text       = content.AttributionText;
            AttributionTextBlock.Visibility = Visibility.Visible;
        }

        if (content.Icon != null)
        {
            IconBrush.ImageSource  = content.Icon;
            IconEllipse.Visibility = Visibility.Visible;
        }

        if (content.IsThumbnailStyle && content.Thumbnail != null)
        {
            ThumbnailImage.Source      = content.Thumbnail;
            ThumbnailBorder.Visibility = Visibility.Visible;
        }
    }

    /// <summary>並びに加わったら、下からせり上げて、消えるまでの時間を動かし始める</summary>
    private void Card_Loaded(object sender, RoutedEventArgs eventArgs)
    {
        Loaded -= Card_Loaded;

        var slideIn = new DoubleAnimation(HiddenOffset, 0, TimeSpan.FromMilliseconds(SlideInDurationMilliseconds))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        SlideTransform.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, slideIn);

        if (!IsMouseOver)
            StartDismissTimer();
    }

    private void StartDismissTimer()
    {
        _dismissTimer.Interval = _remainingDisplayTime;
        _dismissTimerStartedAt = DateTime.Now;
        _dismissTimer.Start();
    }

    /// <summary>マウスが乗ったら、消えるまでの時間を止める</summary>
    private void Card_MouseEnter(object sender, System.Windows.Input.MouseEventArgs eventArgs)
    {
        if (_isClosing || !_dismissTimer.IsEnabled) return;

        _dismissTimer.Stop();
        var elapsedTime = DateTime.Now - _dismissTimerStartedAt;
        _remainingDisplayTime = elapsedTime < _remainingDisplayTime ? _remainingDisplayTime - elapsedTime : TimeSpan.Zero;
    }

    /// <summary>マウスが離れたら、残りの時間から再開する</summary>
    private void Card_MouseLeave(object sender, System.Windows.Input.MouseEventArgs eventArgs)
    {
        if (_isClosing || _dismissTimer.IsEnabled || !IsLoaded) return;

        StartDismissTimer();
    }

    private void DismissTimer_Tick(object? sender, EventArgs eventArgs) => SlideOut();

    private void CloseButton_Click(object sender, RoutedEventArgs eventArgs)
    {
        eventArgs.Handled = true;
        SlideOut();
    }

    /// <summary>本文のクリック。クリックを知らせてから閉じる</summary>
    private void Card_MouseLeftButtonUp(object sender, MouseButtonEventArgs eventArgs)
    {
        if (_isClosing) return;

        eventArgs.Handled = true;
        Clicked?.Invoke(_content);
        SlideOut();
    }

    /// <summary>下へ引っ込めて、終わったら <see cref="Closed"/> を通知する。2回目以降の呼び出しは何もしない</summary>
    public void SlideOut()
    {
        if (_isClosing) return;
        _isClosing = true;
        _dismissTimer.Stop();
        IsHitTestVisible = false;

        var slideOut = new DoubleAnimation(HiddenOffset, TimeSpan.FromMilliseconds(SlideOutDurationMilliseconds))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn },
        };
        slideOut.Completed += (_, _) => Closed?.Invoke(this);
        SlideTransform.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, slideOut);
    }
}
