using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using YTNotifier.Constants;
using YTNotifier.Models;
using YTNotifier.Services;
using Brush   = System.Windows.Media.Brush;
using Cursors = System.Windows.Input.Cursors;
using Image   = System.Windows.Controls.Image;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace YTNotifier.Views;

public partial class VideoListPopupWindow : Window
{
    private const string HeaderTextLive             = "配信中のライブ一覧";
    private const string HeaderTextPremiere         = "公開中のプレミア一覧";
    private const string HeaderTextRecentUploadsFormat = "{0} の動画一覧";
    private const double RowBottomMargin            = 10;

    /// <summary>動画一覧（右クリックメニュー経由）ウィンドウの最小幅。動画一覧: 既定360の+30%</summary>
    private const double RecentUploadsWindowMinWidth = 468;
    /// <summary>動画一覧（右クリックメニュー経由）ウィンドウの最大幅。動画一覧: 既定480の+30%</summary>
    private const double RecentUploadsWindowMaxWidth = 624;
    /// <summary>動画一覧（右クリックメニュー経由）のリスト部の高さ上限。動画一覧: 既定420の+30%</summary>
    private const double RecentUploadsListMaxHeight = 546;

    /// <summary>最新動画一覧の行サムネイルの表示サイズ</summary>
    private const double RecentUploadThumbnailWidth  = 96;
    private const double RecentUploadThumbnailHeight = 54;

    /// <summary>複数ライブ／プレミア一覧の行サムネイルの表示サイズ</summary>
    private const double LiveEntryThumbnailWidth  = 96;
    private const double LiveEntryThumbnailHeight = 54;

    /// <summary>ライブ配信中（配信終了していない）の動画時間バッジに表示する文言</summary>
    private const string LiveBadgeText = "LIVE";

    private const double CardCornerRadius   = 4;   // 動画カードの角丸
    private const double CardBorderThickness = 1;
    private const double BadgeCornerRadius  = 3;   // ライブ／種別バッジの角丸
    private const double TitleFontSize      = 13;  // 動画タイトル
    private const double MetaFontSize       = 11;  // 補足情報
    private const double BadgeFontSize      = 10;  // バッジ内の文字

    private static readonly Thickness CardPadding    = new(10);
    private static readonly Thickness BadgePadding   = new(4, 1, 4, 1);
    private static readonly Thickness DurationMargin = new(0, 0, 4, 4);
    private static readonly Thickness BadgeMargin    = new(0, 0, 6, 0);
    private static readonly Thickness MetaRowMargin  = new(0, 0, 0, 3);
    private static readonly Thickness InfoPanelMargin = new(10, 0, 0, 0);

    private readonly ChannelInfo _channel;
    private readonly VideoKind   _kind;
    private readonly bool        _allowSummary;

    // 動画の詳細画面へ渡す部品
    private readonly SettingsService _settingsService;
    private readonly PluginBridge    _pluginBridge;

    public VideoListPopupWindow(Window owner, ChannelInfo channel, VideoKind kind, List<PendingVideoEntry> entries,
        SettingsService settingsService, PluginBridge pluginBridge, bool allowSummary = true)
    {
        _settingsService = settingsService;
        _pluginBridge    = pluginBridge;
        InitializeComponent();
        WindowScaleService.ApplyToNewWindow(this);
        MinWidth                = RecentUploadsWindowMinWidth * WindowScaleService.GetScaleFactor();
        MaxWidth                = RecentUploadsWindowMaxWidth * WindowScaleService.GetScaleFactor();
        EntriesScroll.MaxHeight = RecentUploadsListMaxHeight;
        WindowCornerHelper.ApplyOnLoaded(this);
        Owner         = owner;
        _channel      = channel;
        _kind         = kind;
        _allowSummary = allowSummary;

        HeaderText.Text = kind == VideoKind.Premiere ? HeaderTextPremiere : HeaderTextLive;

        foreach (var entry in entries)
            EntriesPanel.Children.Add(BuildLiveEntryRow(entry));

        AppLogger.Log(LogMsg.VideoListPopupOpened, null, channel.ChannelName, entries.Count);
    }

    /// <summary>チャンネルの最新投稿スナップショット一覧（サムネイル・種別ピル・動画時間・経過表示つき）</summary>
    public VideoListPopupWindow(Window owner, ChannelInfo channel, List<RecentUploadEntry> entries,
        SettingsService settingsService, PluginBridge pluginBridge)
    {
        _settingsService = settingsService;
        _pluginBridge    = pluginBridge;
        InitializeComponent();
        WindowScaleService.ApplyToNewWindow(this);
        MinWidth                = RecentUploadsWindowMinWidth * WindowScaleService.GetScaleFactor();
        MaxWidth                = RecentUploadsWindowMaxWidth * WindowScaleService.GetScaleFactor();
        EntriesScroll.MaxHeight = RecentUploadsListMaxHeight;
        WindowCornerHelper.ApplyOnLoaded(this);
        Owner         = owner;
        _channel      = channel;
        _allowSummary = true;

        HeaderText.Text = string.Format(HeaderTextRecentUploadsFormat, channel.ChannelName);

        foreach (var entry in entries)
            EntriesPanel.Children.Add(BuildRecentUploadRow(channel, entry));

        AppLogger.Log(LogMsg.RecentUploadsPopupOpened, null, channel.ChannelName, entries.Count);
    }

    /// <summary>種別の札を組み立てる</summary>
    private Border BuildKindPill(string label, string backgroundKey, string foregroundKey)
    {
        return new Border
        {
            CornerRadius = new CornerRadius(BadgeCornerRadius),
            Padding      = BadgePadding,
            Margin       = BadgeMargin,
            Background   = (Brush)TryFindResource(backgroundKey),
            Child = new TextBlock
            {
                Text       = label,
                FontSize   = MetaFontSize,
                Foreground = (Brush)TryFindResource(foregroundKey)
            }
        };
    }

    private UIElement BuildLiveEntryRow(PendingVideoEntry entry)
    {
        var thumbnailImage = new Image { Stretch = Stretch.UniformToFill };
        var thumbnailBorder = new Border
        {
            Width        = LiveEntryThumbnailWidth,
            Height       = LiveEntryThumbnailHeight,
            CornerRadius = new CornerRadius(CardCornerRadius),
            ClipToBounds = true,
            Background   = (Brush)TryFindResource("SurfaceElevatedBrush"),
            Child        = thumbnailImage
        };
        LoadLiveEntryThumbnail(entry, thumbnailImage);

        var (pillLabel, pillBgKey, pillFgKey) = _kind == VideoKind.Premiere
            ? ("プレミア", "KindPillPremiereBgBrush", "KindPillPremiereFgBrush")
            : ("ライブ",   "KindPillLiveBgBrush",     "KindPillLiveFgBrush");
        var kindPill = BuildKindPill(pillLabel, pillBgKey, pillFgKey);

        var metaRow = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = MetaRowMargin };
        metaRow.Children.Add(kindPill);

        var titleText = new TextBlock
        {
            Text         = entry.Title,
            FontSize     = TitleFontSize,
            TextWrapping = TextWrapping.Wrap,
            Foreground   = (Brush)TryFindResource("TextPrimaryBrush")
        };

        var infoPanel = new StackPanel { Margin = InfoPanelMargin, VerticalAlignment = VerticalAlignment.Center };
        infoPanel.Children.Add(metaRow);
        infoPanel.Children.Add(titleText);

        var row = new DockPanel();
        DockPanel.SetDock(thumbnailBorder, Dock.Left);
        row.Children.Add(thumbnailBorder);
        row.Children.Add(infoPanel);

        var card = new Border
        {
            CornerRadius    = new CornerRadius(CardCornerRadius),
            BorderThickness = new Thickness(CardBorderThickness),
            Padding         = CardPadding,
            Margin          = new Thickness(0, 0, 0, RowBottomMargin),
            Background      = (Brush)TryFindResource("SurfaceElevatedBrush"),
            BorderBrush     = (Brush)TryFindResource("BorderBrush"),
            Cursor          = Cursors.Hand,
            Child           = row
        };
        card.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            new VideoSummaryPopupWindow(this, _channel, _kind, entry.Title, entry.VideoId, _settingsService, _pluginBridge, allowSummary: _allowSummary).ShowDialog();
        };
        return card;
    }

    private void LoadLiveEntryThumbnail(PendingVideoEntry entry, Image image)
    {
        if (ImageCacheService.TryGetCachedThumbnail(_channel.ChannelId, _kind, entry.VideoId, out var cached) && cached != null)
        {
            image.Source = cached;
            return;
        }

        if (string.IsNullOrEmpty(entry.ThumbnailUrl)) return;

        Task.Run(async () =>
        {
            var bmp = await ImageCacheService.GetOrDownloadThumbnailAsync(entry.ThumbnailUrl, _channel.ChannelId, _kind, entry.VideoId);
            if (bmp == null) return;
            await image.Dispatcher.InvokeAsync(() => image.Source = bmp);
        });
    }

    private UIElement BuildRecentUploadRow(ChannelInfo channel, RecentUploadEntry entry)
    {
        var thumbnailArea = BuildRecentUploadThumbnailArea(channel, entry);
        var infoPanel     = BuildRecentUploadInfoPanel(channel, entry);

        var row = new DockPanel();
        DockPanel.SetDock(thumbnailArea, Dock.Left);
        row.Children.Add(thumbnailArea);
        row.Children.Add(infoPanel);

        var card = new Border
        {
            CornerRadius    = new CornerRadius(CardCornerRadius),
            BorderThickness = new Thickness(CardBorderThickness),
            Padding         = CardPadding,
            Margin          = new Thickness(0, 0, 0, RowBottomMargin),
            Background      = (Brush)TryFindResource("SurfaceElevatedBrush"),
            BorderBrush     = (Brush)TryFindResource("BorderBrush"),
            Child           = row
        };
        return card;
    }

    /// <summary>最新動画一覧の行のサムネイル欄（動画時間／LIVE のバッジつき）。クリックで動画ページを開く</summary>
    private Grid BuildRecentUploadThumbnailArea(ChannelInfo channel, RecentUploadEntry entry)
    {
        var thumbnailArea = new Grid { Width = RecentUploadThumbnailWidth, Height = RecentUploadThumbnailHeight };

        var thumbnailImage = new Image { Stretch = Stretch.UniformToFill };
        var thumbnailBorder = new Border
        {
            CornerRadius = new CornerRadius(CardCornerRadius),
            ClipToBounds = true,
            Background   = (Brush)TryFindResource("SurfaceElevatedBrush"),
            Child         = thumbnailImage
        };
        thumbnailArea.Children.Add(thumbnailBorder);
        LoadRecentUploadThumbnail(channel, entry, thumbnailImage);

        // ライブ中（配信終了していない）の場合は動画時間の代わりにLIVEを表示する
        var isCurrentlyLive = entry.Kind == VideoKind.Live && !entry.Duration.HasValue;
        var durationLabel = isCurrentlyLive ? LiveBadgeText : YouTubeApiClient.FormatDurationHms(entry.Duration);
        if (durationLabel != null)
        {
            var durationBadge = new Border
            {
                Background          = (Brush)TryFindResource("SidebarBrush"),
                CornerRadius         = new CornerRadius(BadgeCornerRadius),
                Padding              = BadgePadding,
                Margin               = DurationMargin,
                HorizontalAlignment  = System.Windows.HorizontalAlignment.Right,
                VerticalAlignment    = VerticalAlignment.Bottom,
                Child = new TextBlock
                {
                    Text       = durationLabel,
                    FontSize   = BadgeFontSize,
                    Foreground = (Brush)TryFindResource("SidebarTextBrush")
                }
            };
            thumbnailArea.Children.Add(durationBadge);
        }

        thumbnailArea.Cursor = Cursors.Hand;
        thumbnailArea.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            var url = YouTubeConstants.WatchUrlBase + entry.VideoId;
            BrowserLaunchHelper.OpenUrl(url);
            AppLogger.Log(LogMsg.RecentUploadThumbnailOpened, null, channel.ChannelName);
        };
        return thumbnailArea;
    }

    /// <summary>最新動画一覧の行の情報欄（種別の札・投稿日時・タイトル）。クリックで動画詳細を開く</summary>
    private StackPanel BuildRecentUploadInfoPanel(ChannelInfo channel, RecentUploadEntry entry)
    {
        var (pillLabel, pillBgKey, pillFgKey) = entry.Kind switch
        {
            VideoKind.Video    => ("動画",    "KindPillVideoBgBrush",    "KindPillVideoFgBrush"),
            VideoKind.Short    => ("Short",   "KindPillShortBgBrush",    "KindPillShortFgBrush"),
            VideoKind.Live     => ("ライブ",  "KindPillLiveBgBrush",     "KindPillLiveFgBrush"),
            VideoKind.Premiere => ("プレミア", "KindPillPremiereBgBrush", "KindPillPremiereFgBrush"),
            _                  => ("動画",    "KindPillVideoBgBrush",    "KindPillVideoFgBrush"),
        };
        var kindPill = BuildKindPill(pillLabel, pillBgKey, pillFgKey);

        var elapsedText = new TextBlock
        {
            Text = entry.Kind is VideoKind.Video or VideoKind.Short or VideoKind.Premiere
                ? (YouTubeApiClient.FormatPublishedAt(entry.PublishedAt) ?? string.Empty)
                : FormatElapsed(entry.PublishedAt),
            FontSize            = MetaFontSize,
            VerticalAlignment   = VerticalAlignment.Center,
            Foreground          = (Brush)TryFindResource("TextSecondaryBrush")
        };

        var metaRow = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = MetaRowMargin };
        metaRow.Children.Add(kindPill);
        metaRow.Children.Add(elapsedText);

        var titleText = new TextBlock
        {
            Text         = entry.Title,
            FontSize     = TitleFontSize,
            TextWrapping = TextWrapping.Wrap,
            Foreground   = (Brush)TryFindResource("TextPrimaryBrush")
        };

        var infoPanel = new StackPanel { Margin = InfoPanelMargin, VerticalAlignment = VerticalAlignment.Center };
        infoPanel.Children.Add(metaRow);
        infoPanel.Children.Add(titleText);

        infoPanel.Cursor = Cursors.Hand;
        infoPanel.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            new VideoSummaryPopupWindow(this, channel, entry.Kind, entry.Title, entry.VideoId, _settingsService, _pluginBridge,
                duration: entry.Duration, thumbnailUrl: entry.ThumbnailUrl,
                publishedAt: entry.PublishedAt).ShowDialog();
        };
        return infoPanel;
    }

    private static void LoadRecentUploadThumbnail(ChannelInfo channel, RecentUploadEntry entry, Image image)
    {
        if (ImageCacheService.TryGetCachedThumbnail(channel.ChannelId, entry.Kind, entry.VideoId, out var cached) && cached != null)
        {
            image.Source = cached;
            return;
        }

        if (string.IsNullOrEmpty(entry.ThumbnailUrl)) return;

        Task.Run(async () =>
        {
            var bmp = await ImageCacheService.GetOrDownloadThumbnailAsync(entry.ThumbnailUrl, channel.ChannelId, entry.Kind, entry.VideoId);
            if (bmp == null) return;
            await image.Dispatcher.InvokeAsync(() => image.Source = bmp);
        });
    }

    /// <summary>投稿日時からの相対経過表示（例："今日 09:12" / "1日前" / "7日前"）</summary>
    private static string FormatElapsed(DateTime? publishedAt)
    {
        if (!publishedAt.HasValue) return string.Empty;

        var elapsedDays = (DateTime.Now.Date - publishedAt.Value.Date).Days;
        return elapsedDays <= 0
            ? $"今日 {publishedAt.Value:HH:mm}"
            : $"{elapsedDays}日前";
    }

    private void TitleBar_MouseDown(object sender, MouseButtonEventArgs eventArgs)
        => WindowTitleBarHelper.DragMoveOnPress(this, eventArgs);

    private void Close_Click(object sender, RoutedEventArgs eventArgs) => Close();

    private void VideoListPopupWindow_KeyDown(object sender, KeyEventArgs eventArgs)
    {
        if (eventArgs.Key == Key.Escape) Close();
    }
}
