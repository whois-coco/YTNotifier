using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using YTNotifier.Constants;
using YTNotifier.Models;
using YTNotifier.Services;
using Brush   = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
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

    /// <summary>新着履歴の一覧の見出し</summary>
    private const string HeaderTextNotificationHistory = "新着履歴";

    /// <summary>新着履歴の一覧に出す通知した時刻の書式</summary>
    private const string NotifiedAtFormat = "MM/dd HH:mm";

    // 新着履歴の行で使うブラシキー
    private const string SurfaceElevatedBrushKey  = "SurfaceElevatedBrush";
    private const string CardBorderBrushKey       = "BorderBrush";
    private const string TextPrimaryBrushKey      = "TextPrimaryBrush";
    private const string TextSecondaryBrushKey    = "TextSecondaryBrush";
    private const string KindPillVideoBgBrushKey    = "KindPillVideoBgBrush";
    private const string KindPillVideoFgBrushKey    = "KindPillVideoFgBrush";
    private const string KindPillShortBgBrushKey    = "KindPillShortBgBrush";
    private const string KindPillShortFgBrushKey    = "KindPillShortFgBrush";
    private const string KindPillLiveBgBrushKey     = "KindPillLiveBgBrush";
    private const string KindPillLiveFgBrushKey     = "KindPillLiveFgBrush";
    private const string KindPillPremiereBgBrushKey = "KindPillPremiereBgBrush";
    private const string KindPillPremiereFgBrushKey = "KindPillPremiereFgBrush";

    /// <summary>動画一覧（右クリックメニュー経由）で、種別タブごとに表示する件数の上限</summary>
    private const int RecentUploadsMaxEntries = 25;

    // 種別タブの表示名（切り替えログのタブ名にも使う）
    private const string TabLabelAll   = "全て";
    private const string TabLabelVideo = "動画";
    private const string TabLabelShort = "ショート";
    private const string TabLabelLive  = "ライブ";

    // 種別タブの切り替えログに出す一覧の名前
    private const string ListNameRecentUploads       = "動画一覧";
    private const string ListNameNotificationHistory = "新着履歴";

    // 種別タブの見た目（チャンネル詳細画面の種別タブと同じ値）
    private const double TabLabelFontSize      = 12;  // タブのラベル
    private const double KindTabIconSize       = 14;  // 種別アイコンの表示サイズ
    private const double KindTabIconCanvasSize = 24;  // 種別アイコンの描画座標系（キャンバス）の一辺
    private static readonly Thickness TabPadding     = new(14, 0, 14, 0);
    private static readonly Thickness TabUnderline   = new(0, 0, 0, 2);
    private static readonly Thickness KindIconMargin = new(0, 0, 5, 0);

    // 種別タブで使うブラシキー
    private const string TabSelectedBrushKey = "PrimaryBrush";
    private const string TabDisabledBrushKey = "TextMutedBrush";

    /// <summary>種別タブの並び（全て → 動画 → ショート → ライブ）</summary>
    private static readonly VideoListTab[] KindTabOrder =
    {
        VideoListTab.All, VideoListTab.Video, VideoListTab.Short, VideoListTab.Live
    };

    private readonly VideoKind   _kind;
    private readonly bool        _allowSummary;

    // 種別タブの部品（動画一覧・新着履歴でのみ使う）
    private readonly Dictionary<VideoListTab, Border>        _kindTabBorders        = new();
    private readonly Dictionary<VideoListTab, TextBlock>     _kindTabLabels         = new();
    private readonly Dictionary<VideoListTab, Action<Brush>> _kindTabIconColorSetters = new();
    private readonly HashSet<VideoListTab>                   _kindTabsWithEntries   = new();
    private VideoListTab _selectedKindTab = VideoListTab.All;
    private string _kindTabListName = string.Empty;
    private Action<VideoListTab>? _showKindTabEntries;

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
        _kind         = kind;
        _allowSummary = allowSummary;

        HeaderText.Text = kind == VideoKind.Premiere ? HeaderTextPremiere : HeaderTextLive;

        foreach (var entry in entries)
            EntriesPanel.Children.Add(BuildLiveEntryRow(channel, entry));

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
        _allowSummary = true;

        HeaderText.Text = string.Format(HeaderTextRecentUploadsFormat, channel.ChannelName);

        SetUpKindTabs(ListNameRecentUploads, entries, entry => entry.Kind, RecentUploadsMaxEntries,
            entry => BuildRecentUploadRow(channel, entry));

        AppLogger.Log(LogMsg.RecentUploadsPopupOpened, null, channel.ChannelName, entries.Count);
    }

    /// <summary>新着履歴の一覧（サムネイル・種別の札・タイトル・チャンネル名・通知した時刻つき。新しい順）</summary>
    public VideoListPopupWindow(Window owner, List<NotificationHistoryEntry> entries,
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
        Owner = owner;

        HeaderText.Text = HeaderTextNotificationHistory;

        SetUpKindTabs(ListNameNotificationHistory, entries, entry => entry.Kind, null, BuildNotificationHistoryRow);

        AppLogger.Log(LogMsg.NotificationHistoryPopupOpened, null, entries.Count);
    }

    // ===== 種別タブ（動画一覧・新着履歴） =====

    /// <summary>
    /// 種別タブを表示して組み立て、「全て」タブの一覧を表示する。
    /// 各タブの件数（0件かどうか）は開いた時点の一覧から1回だけ判定する。
    /// ウィンドウの大きさは表示後（読み込み完了時）の大きさで固定し、タブを切り替えても変わらないようにする
    /// </summary>
    /// <param name="listName">切り替えログに出す一覧の名前</param>
    /// <param name="entries">開いた時点の一覧（元の並び）</param>
    /// <param name="kindSelector">要素から種別を取り出す関数</param>
    /// <param name="maxEntries">タブごとの件数上限。null は上限なし</param>
    /// <param name="buildRow">一覧の行を組み立てる関数</param>
    private void SetUpKindTabs<TEntry>(string listName, List<TEntry> entries, Func<TEntry, VideoKind> kindSelector,
        int? maxEntries, Func<TEntry, UIElement> buildRow)
    {
        _kindTabListName    = listName;
        _showKindTabEntries = tab =>
        {
            EntriesPanel.Children.Clear();
            foreach (var entry in VideoListTabService.FilterByTab(entries, kindSelector, tab, maxEntries))
                EntriesPanel.Children.Add(buildRow(entry));
        };

        foreach (var tab in KindTabOrder)
        {
            if (entries.Any(entry => VideoListTabService.IsKindInTab(kindSelector(entry), tab)))
                _kindTabsWithEntries.Add(tab);
        }

        KindTabNav.Children.Clear();
        foreach (var tab in KindTabOrder)
            KindTabNav.Children.Add(BuildKindTab(tab));
        KindTabBar.Visibility = Visibility.Visible;

        ShowKindTab(VideoListTab.All);
        Loaded += (_, _) => FixWindowSize();
    }

    /// <summary>種別タブを1つ組み立てる（動画・ショート・ライブはアイコン＋ラベル、全てはラベルのみ）</summary>
    private Border BuildKindTab(VideoListTab tab)
    {
        var label = new TextBlock
        {
            Text              = GetKindTabLabel(tab),
            FontSize          = TabLabelFontSize,
            VerticalAlignment = VerticalAlignment.Center
        };
        var headerPanel = new StackPanel
        {
            Orientation       = System.Windows.Controls.Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };

        var iconKind = GetKindTabIconKind(tab);
        if (iconKind.HasValue)
        {
            var (iconElement, setIconColor) = KindIconFactory.Build(iconKind.Value, KindTabIconSize, KindTabIconCanvasSize);
            ((FrameworkElement)iconElement).Margin = KindIconMargin;
            headerPanel.Children.Add(iconElement);
            _kindTabIconColorSetters[tab] = setIconColor;
        }
        headerPanel.Children.Add(label);

        var hasEntries = _kindTabsWithEntries.Contains(tab);
        var tabBorder = new Border
        {
            Padding         = TabPadding,
            Cursor          = hasEntries ? Cursors.Hand : Cursors.Arrow,
            Background      = Brushes.Transparent,
            BorderThickness = TabUnderline,
            Child           = headerPanel
        };
        if (hasEntries)
            tabBorder.MouseLeftButtonUp += (_, _) => KindTab_Click(tab);

        _kindTabBorders[tab] = tabBorder;
        _kindTabLabels[tab]  = label;
        return tabBorder;
    }

    /// <summary>種別タブをクリックで切り替えたときの処理（選択中のタブを押したときは何もしない）</summary>
    private void KindTab_Click(VideoListTab tab)
    {
        if (tab == _selectedKindTab) return;

        ShowKindTab(tab);
        AppLogger.Log(LogMsg.VideoListTabSwitched, null, _kindTabListName, GetKindTabLabel(tab));
    }

    /// <summary>指定のタブを選択状態にし、そのタブの一覧を組み立て直す</summary>
    private void ShowKindTab(VideoListTab tab)
    {
        _selectedKindTab = tab;
        foreach (var styledTab in KindTabOrder)
            ApplyKindTabStyle(styledTab);
        _showKindTabEntries?.Invoke(tab);
    }

    /// <summary>
    /// 種別タブの見た目を設定する。
    /// 選択中＝下線・ラベル・アイコンを強調色、ラベル太字／未選択＝下線なし・控えめな色／0件＝下線なし・押せない色
    /// </summary>
    private void ApplyKindTabStyle(VideoListTab tab)
    {
        if (!_kindTabBorders.TryGetValue(tab, out var tabBorder) || !_kindTabLabels.TryGetValue(tab, out var label)) return;

        var isSelected = tab == _selectedKindTab;
        var foregroundKey = isSelected
            ? TabSelectedBrushKey
            : _kindTabsWithEntries.Contains(tab) ? TextSecondaryBrushKey : TabDisabledBrushKey;
        var foregroundBrush = (Brush)TryFindResource(foregroundKey);

        tabBorder.BorderBrush = isSelected ? (Brush)TryFindResource(TabSelectedBrushKey) : Brushes.Transparent;
        label.Foreground      = foregroundBrush;
        label.FontWeight      = isSelected ? FontWeights.SemiBold : FontWeights.Normal;
        if (_kindTabIconColorSetters.TryGetValue(tab, out var setIconColor))
            setIconColor(foregroundBrush);
    }

    /// <summary>表示した時点の幅と高さでウィンドウの大きさを固定する（自動で大きさを合わせる設定を解除する）</summary>
    private void FixWindowSize()
    {
        var fixedWidth  = ActualWidth;
        var fixedHeight = ActualHeight;
        SizeToContent = SizeToContent.Manual;
        Width         = fixedWidth;
        Height        = fixedHeight;
    }

    /// <summary>種別タブの表示名</summary>
    private static string GetKindTabLabel(VideoListTab tab)
    {
        return tab switch
        {
            VideoListTab.Video => TabLabelVideo,
            VideoListTab.Short => TabLabelShort,
            VideoListTab.Live  => TabLabelLive,
            _                  => TabLabelAll
        };
    }

    /// <summary>種別タブに並べるアイコンの種別（全てタブはアイコンなし）</summary>
    private static VideoKind? GetKindTabIconKind(VideoListTab tab)
    {
        return tab switch
        {
            VideoListTab.Video => VideoKind.Video,
            VideoListTab.Short => VideoKind.Short,
            VideoListTab.Live  => VideoKind.Live,
            _                  => null
        };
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

    private UIElement BuildLiveEntryRow(ChannelInfo channel, PendingVideoEntry entry)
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
        LoadLiveEntryThumbnail(channel, entry, thumbnailImage);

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
            new VideoSummaryPopupWindow(this, channel, _kind, entry.Title, entry.VideoId, _settingsService, _pluginBridge, allowSummary: _allowSummary).ShowDialog();
        };
        return card;
    }

    private void LoadLiveEntryThumbnail(ChannelInfo channel, PendingVideoEntry entry, Image image)
    {
        if (ImageCacheService.TryGetCachedThumbnail(channel.ChannelId, _kind, entry.VideoId, out var cached) && cached != null)
        {
            image.Source = cached;
            return;
        }

        if (string.IsNullOrEmpty(entry.ThumbnailUrl)) return;

        Task.Run(async () =>
        {
            var bmp = await ImageCacheService.GetOrDownloadThumbnailAsync(entry.ThumbnailUrl, channel.ChannelId, _kind, entry.VideoId);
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

    /// <summary>新着履歴の行（サムネイル・種別の札・通知した時刻・タイトル・チャンネル名）。クリックでトースト通知のクリックと同じく動画を開く</summary>
    private UIElement BuildNotificationHistoryRow(NotificationHistoryEntry entry)
    {
        var thumbnailImage = new Image { Stretch = Stretch.UniformToFill };
        var thumbnailBorder = new Border
        {
            Width        = RecentUploadThumbnailWidth,
            Height       = RecentUploadThumbnailHeight,
            CornerRadius = new CornerRadius(CardCornerRadius),
            ClipToBounds = true,
            Background   = (Brush)TryFindResource(SurfaceElevatedBrushKey),
            Child        = thumbnailImage
        };
        LoadNotificationHistoryThumbnail(entry, thumbnailImage);

        var (pillBgKey, pillFgKey) = entry.Kind switch
        {
            VideoKind.Short    => (KindPillShortBgBrushKey,    KindPillShortFgBrushKey),
            VideoKind.Live     => (KindPillLiveBgBrushKey,     KindPillLiveFgBrushKey),
            VideoKind.Premiere => (KindPillPremiereBgBrushKey, KindPillPremiereFgBrushKey),
            _                  => (KindPillVideoBgBrushKey,    KindPillVideoFgBrushKey),
        };
        var kindPill = BuildKindPill(entry.KindLabel, pillBgKey, pillFgKey);

        var notifiedAtText = new TextBlock
        {
            Text              = entry.NotifiedAt.ToString(NotifiedAtFormat),
            FontSize          = MetaFontSize,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground        = (Brush)TryFindResource(TextSecondaryBrushKey)
        };

        var metaRow = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = MetaRowMargin };
        metaRow.Children.Add(kindPill);
        metaRow.Children.Add(notifiedAtText);

        var titleText = new TextBlock
        {
            Text         = entry.Title,
            FontSize     = TitleFontSize,
            TextWrapping = TextWrapping.Wrap,
            Foreground   = (Brush)TryFindResource(TextPrimaryBrushKey)
        };

        var channelNameText = new TextBlock
        {
            Text         = entry.ChannelName,
            FontSize     = MetaFontSize,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground   = (Brush)TryFindResource(TextSecondaryBrushKey)
        };

        var infoPanel = new StackPanel { Margin = InfoPanelMargin, VerticalAlignment = VerticalAlignment.Center };
        infoPanel.Children.Add(metaRow);
        infoPanel.Children.Add(titleText);
        infoPanel.Children.Add(channelNameText);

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
            Background      = (Brush)TryFindResource(SurfaceElevatedBrushKey),
            BorderBrush     = (Brush)TryFindResource(CardBorderBrushKey),
            Cursor          = Cursors.Hand,
            Child           = row
        };
        card.MouseLeftButtonUp += async (_, eventArgs) =>
        {
            eventArgs.Handled = true;
            await OpenNotificationHistoryVideoAsync(entry);
        };
        return card;
    }

    /// <summary>
    /// 新着履歴の動画を、トースト通知のクリックと同じ処理（チャンネルの未読を消して動画を開く）で開く。
    /// チャンネルが削除済みなどで見つからない場合は、動画のURLをそのままブラウザで開く
    /// </summary>
    private async Task OpenNotificationHistoryVideoAsync(NotificationHistoryEntry entry)
    {
        var videoUrl = YouTubeConstants.WatchUrlBase + entry.VideoId;
        try
        {
            var channel = _settingsService.Channels.GetChannelsSnapshot()
                .FirstOrDefault(c => c.ChannelId == entry.ChannelId);
            if (channel != null && NotificationService.OpenVideoFromToast != null)
            {
                await NotificationService.OpenVideoFromToast(channel, videoUrl);
                return;
            }

            BrowserLaunchHelper.OpenUrl(videoUrl);
        }
        catch (Exception ex)
        {
            AppLogger.Log(LogMsg.NotifyFailed, null, ex.Message);
        }
    }

    private static void LoadNotificationHistoryThumbnail(NotificationHistoryEntry entry, Image image)
    {
        if (ImageCacheService.TryGetCachedThumbnail(entry.ChannelId, entry.Kind, entry.VideoId, out var cached) && cached != null)
        {
            image.Source = cached;
            return;
        }

        if (string.IsNullOrEmpty(entry.ThumbnailUrl)) return;

        var thumbnailUrl = entry.ThumbnailUrl;
        Task.Run(async () =>
        {
            var bitmap = await ImageCacheService.GetOrDownloadThumbnailAsync(thumbnailUrl, entry.ChannelId, entry.Kind, entry.VideoId);
            if (bitmap == null) return;
            await image.Dispatcher.InvokeAsync(() => image.Source = bitmap);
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
