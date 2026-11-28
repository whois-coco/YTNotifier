using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Brush   = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using System.Windows.Media.Imaging;
using YTNotifier.Constants;
using YTNotifier.Models;
using YTNotifier.Services;

namespace YTNotifier.Views;

public partial class AddChannelWindow : Window
{
    private readonly YouTubeApiClient _youtubeClient;
    // 追加候補。チャンネルが見つかり、かつ未登録の場合だけ保持する（登録済み・見つからない・エラー時は null）
    private ChannelInfo? _previewChannel;
    // 二重実行防止：検索中／追加処理中（確認ダイアログ表示中を含む）
    private bool _isSearching;
    private bool _isAdding;
    private readonly Action? _onChannelAdded;
    private readonly bool _isDormant;

    private readonly List<FocusTabPanel> _detailTabPanels = new();
    private int _selectedDetailTab = 0;

    private bool _notifyVideo = true;
    private bool _notifyShort = true;
    private bool _notifyLive  = true;
    private readonly Border[] _kindToggleBorders = new Border[AppConstants.KindSlotCount];

    public bool ChannelAdded { get; private set; } = false;

    /// <summary>プレビューサムネイルのデコード幅（px）</summary>
    private const int PreviewIconDecodeWidth = 76;

    // 検索／追加ボタンの表示（候補の有無で切り替える）
    private const string SearchButtonLabel = "検索";
    private const string AddButtonLabel    = "追加";

    private const string DormantKindMonitoringUnavailableTooltip = "休眠リストでは種別ごとの監視を行わないため設定できません";

    private const double KindToggleCornerRadius   = 4;   // 種別トグルの角丸
    private const double KindToggleBorderThickness = 1;  // 種別トグルの枠線
    private const double KindToggleLabelFontSize  = 11;  // 種別トグルのラベル
    private const double DetailTabLabelFontSize   = 12;  // 詳細設定タブのラベル
    private const double DimmedOpacity            = 0.4; // 休眠・カテゴリ無しのときの薄さ

    private static readonly Thickness KindTogglePadding    = new(4);
    private static readonly Thickness KindToggleLabelMargin = new(4, 0, 12, 0);
    private static readonly Thickness DetailTabPadding      = new(14, 0, 14, 0);
    private static readonly Thickness DetailTabUnderline    = new(0, 0, 0, 2);

    private readonly SettingsService _settingsService;
    private readonly MonitorService  _monitorService;

    public AddChannelWindow(SettingsService settingsService, MonitorService monitorService, Action? onChannelAdded = null, bool isDormant = false)
    {
        _settingsService = settingsService;
        _monitorService  = monitorService;
        _youtubeClient   = new YouTubeApiClient(_settingsService);
        InitializeComponent();
        WindowScaleService.ApplyToNewWindow(this);
        WindowCornerHelper.ApplyOnLoaded(this);
        _onChannelAdded = onChannelAdded;
        _isDormant      = isDormant;

        // 連続追加モードの前回値を復元（デフォルトON）
        ContinuousAddCheckBox.IsChecked = _settingsService.Settings.ContinuousAddMode;

        // カテゴリコンボボックスを初期化
        PopulateCategoryComboBox();

        // 種別トグルアイコンを構築
        BuildKindToggles();

        // チャンネルアイコンプレビューを円形にクリップ（チャンネル一覧の BuildIconBorder と同方式）
        var previewIconSize = (double)FindResource("PreviewIconSize");
        PreviewIconBorder.CornerRadius = new CornerRadius(previewIconSize / 2);
        PreviewIconBorder.Clip = new EllipseGeometry(
            new System.Windows.Point(previewIconSize / 2, previewIconSize / 2),
            previewIconSize / 2, previewIconSize / 2);

        ChannelInputBox.Focus();
    }

    private void PopulateCategoryComboBox()
    {
        var svc          = _settingsService;
        var noCategoryMode = svc.Settings.NoCategoryMode;

        CategoryComboBox.Items.Clear();
        CategoryComboBox.Items.Add(new System.Windows.Controls.ComboBoxItem
        {
            Content = "(未設定)", Tag = null
        });
        var categories = _isDormant ? svc.Channels.DormantCategories : svc.Channels.Categories;
        foreach (var cat in categories.OrderBy(c => c.SortOrder))
        {
            CategoryComboBox.Items.Add(new System.Windows.Controls.ComboBoxItem
            {
                Content = cat.CategoryName, Tag = cat.CategoryId
            });
        }
        CategoryComboBox.SelectedIndex = 0;

        // カテゴリなし表示モードでは選択を無効化
        CategoryComboBox.IsEnabled = !noCategoryMode;
        CategoryComboBox.Opacity   = noCategoryMode ? DimmedOpacity : 1.0;
        CategoryComboBox.ToolTip   = noCategoryMode ? "カテゴリなし表示モードが有効なため選択できません" : null;
    }

    private void NewCategoryButton_Click(object sender, RoutedEventArgs eventArgs)
    {
        AppLogger.Log(LogMsg.AddChannelNewCategoryPanelOpened);
        NewCategoryPanel.Visibility = Visibility.Visible;
        NewCategoryInput.Text       = "";
        NewCategoryInput.Focus();
    }

    private void NewCategoryCancel_Click(object sender, RoutedEventArgs eventArgs)
    {
        NewCategoryPanel.Visibility = Visibility.Collapsed;
        NewCategoryInput.Text       = "";
    }

    private void NewCategoryConfirm_Click(object sender, RoutedEventArgs eventArgs)
    {
        CreateNewCategory();
    }

    private void NewCategoryInput_KeyDown(object sender, System.Windows.Input.KeyEventArgs eventArgs)
    {
        if (eventArgs.Key == System.Windows.Input.Key.Enter)
        {
            CreateNewCategory();
        }
        if (eventArgs.Key == System.Windows.Input.Key.Escape)
        {
            NewCategoryCancel_Click(sender, eventArgs);
            eventArgs.Handled = true;
        }
    }

    private void CreateNewCategory()
    {
        var name = NewCategoryInput.Text.Trim();
        if (string.IsNullOrEmpty(name)) return;

        var svc = _settingsService;
        var cat = _isDormant ? svc.Channels.AddDormantCategory(name) : svc.Channels.AddCategory(name);
        AppLogger.Log(LogMsg.CategoryAdded, null, name);
        NewCategoryPanel.Visibility = Visibility.Collapsed;
        NewCategoryInput.Text       = "";

        PopulateCategoryComboBox();
        var item = CategoryComboBox.Items
            .OfType<System.Windows.Controls.ComboBoxItem>()
            .FirstOrDefault(i => i.Tag as string == cat.CategoryId);
        if (item != null) CategoryComboBox.SelectedItem = item;
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs eventArgs)
        => WindowTitleBarHelper.CaptionDragOnPress(this, eventArgs);

    private void CloseButton_Click(object sender, RoutedEventArgs eventArgs)
    {
        AppLogger.Log(LogMsg.AddChannelWindowClosed);
        Close();
    }

    private void AddChannelWindow_KeyDown(object sender, KeyEventArgs eventArgs)
    {
        if (eventArgs.Key == Key.Escape) CloseButton_Click(sender, eventArgs);
    }

    private void ChannelInputBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs eventArgs)
    {
        if (ChannelInputPlaceholder != null)
            ChannelInputPlaceholder.Visibility =
                string.IsNullOrEmpty(ChannelInputBox.Text) ? Visibility.Visible : Visibility.Collapsed;

        // 入力が変わったら候補を取り消す（手入力・貼り付け・連続追加後の自動クリアすべて）
        ResetCandidate();
    }

    /// <summary>
    /// 候補を取り消し、検索前の状態に戻す。
    /// 候補の破棄・ボタンを「検索」表示へ・アイコンプレビューを初期表示へ・拡張エリアを閉じて詳細設定をリセット・ステータス文言を空にする
    /// </summary>
    private void ResetCandidate()
    {
        _previewChannel = null;
        UpdateSearchOrAddButton();

        PreviewThumbnail.Visibility  = Visibility.Collapsed;
        PreviewEmptyState.Visibility = Visibility.Visible;
        ExpandedArea.Visibility      = Visibility.Collapsed;
        DetailExpander.IsExpanded    = false;
        _detailTabPanels.Clear();
        DetailFocusTabNav.Children.Clear();
        DetailFocusTabContent.Children.Clear();
        PreviewStatusText.Text = "";
    }

    /// <summary>候補の有無と処理中フラグに応じて、検索／追加ボタンの表示と押せる状態を更新する</summary>
    private void UpdateSearchOrAddButton()
    {
        SearchOrAddButton.Content   = _previewChannel != null ? AddButtonLabel : SearchButtonLabel;
        SearchOrAddButton.IsEnabled = !_isSearching && !_isAdding;
    }

    /// <summary>追加処理中は入力欄と貼り付けボタンを操作できないようにする（途中で候補が取り消されるのを防ぐ）</summary>
    private void SetChannelInputEnabled(bool isEnabled)
    {
        ChannelInputBox.IsEnabled = isEnabled;
        PasteButton.IsEnabled     = isEnabled;
    }

    /// <summary>追加処理を終えて、ボタン・入力欄を操作できる状態に戻す</summary>
    private void EndAdding()
    {
        _isAdding = false;
        SetChannelInputEnabled(true);
        UpdateSearchOrAddButton();
    }

    private void PasteButton_Click(object sender, RoutedEventArgs eventArgs)
    {
        var text = System.Windows.Clipboard.GetText()?.Trim();
        if (!string.IsNullOrEmpty(text))
        {
            ChannelInputBox.Text = text;
            ChannelInputBox.CaretIndex = text.Length;
        }
        AppLogger.Log(LogMsg.AddChannelPasteClicked);
    }

    private void ContinuousAddCheckBox_Changed(object sender, RoutedEventArgs eventArgs)
    {
        var enabled = ContinuousAddCheckBox.IsChecked == true;
        SettingsChangeService.Apply(_settingsService, settings => settings.ContinuousAddMode = enabled,
            LogMsg.ContinuousAddModeChanged, AppLogger.OnOffText(enabled));
    }

    private void SearchOrAddButton_Click(object sender, RoutedEventArgs eventArgs)
    {
        // 候補ありなら追加、それ以外なら検索
        if (_previewChannel != null)
        {
            AddChannel();
        }
        else
        {
            SearchChannel();
        }
    }

    private async void SearchChannel()
    {
        if (_isSearching) return;

        var input = ChannelInputBox.Text.Trim();
        if (string.IsNullOrEmpty(input)) return;
        AppLogger.Log(LogMsg.AddChannelPreviewClicked, null, input);

        // 検索中に入力欄が書き換えられたかを結果到着時に判定するため、開始時の入力を控える
        var searchStartInputText = ChannelInputBox.Text;
        _isSearching = true;
        UpdateSearchOrAddButton();

        ShowSearchingState();

        try
        {
            if (string.IsNullOrEmpty(_settingsService.Settings.ApiKey))
            {
                PreviewStatusText.Text = "⚠ APIキーが設定されていません。";
                return;
            }

            var fetchedChannel = await _youtubeClient.FetchChannelInfoAsync(input);

            // 検索中に入力欄が書き換えられていたら結果を捨てる（候補にもせず画面にも反映しない）
            if (ChannelInputBox.Text != searchStartInputText) return;

            if (fetchedChannel == null)
            {
                PreviewStatusText.Text = "❌ チャンネルが見つかりませんでした。";
                return;
            }

            if (!string.IsNullOrEmpty(fetchedChannel.ThumbnailUrl))
            {
                ShowPreviewThumbnail(fetchedChannel.ThumbnailUrl);
            }

            var exists = _settingsService.Channels.GetChannelsSnapshot().Any(c => c.ChannelId == fetchedChannel.ChannelId);
            ShowSearchResultStatus(exists);

            // 未登録の場合だけ候補として保持し、拡張エリアを表示
            if (!exists)
            {
                ShowCandidate(fetchedChannel);
            }
        }
        catch (Exception ex)
        {
            // 検索中に入力欄が書き換えられていたらエラーも反映しない
            if (ChannelInputBox.Text == searchStartInputText)
                PreviewStatusText.Text = $"❌ エラー: {ex.Message}";
        }
        finally
        {
            _isSearching = false;
            UpdateSearchOrAddButton();
        }
    }

    /// <summary>検索開始時の表示（取得中の文言・アイコンプレビューを初期表示へ・拡張エリアを閉じる）</summary>
    private void ShowSearchingState()
    {
        PreviewStatusText.Text       = "🔍 チャンネル情報を取得中...";
        PreviewThumbnail.Visibility  = Visibility.Collapsed;
        PreviewEmptyState.Visibility = Visibility.Visible;
        ExpandedArea.Visibility      = Visibility.Collapsed;
    }

    /// <summary>見つかったチャンネルのアイコンをプレビューに表示する（読み込みに失敗したら記録だけ残して初期表示のまま）</summary>
    private void ShowPreviewThumbnail(string thumbnailUrl)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource        = new Uri(thumbnailUrl);
            bmp.CacheOption      = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = PreviewIconDecodeWidth;
            bmp.EndInit();
            PreviewThumbnail.Source      = bmp;
            PreviewThumbnail.Visibility  = Visibility.Visible;
            PreviewEmptyState.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex) { AppLogger.Log(LogMsg.AddChannelPreviewIconFailed, null, ex.Message); }
    }

    /// <summary>検索結果の文言と色（登録済みなら警告、未登録なら成功）</summary>
    private void ShowSearchResultStatus(bool exists)
    {
        PreviewStatusText.Text = exists
            ? "⚠ このチャンネルは既に追加されています。"
            : "✅ 見つかりました。";
        var brushKey = exists ? "WarningBrush" : "SuccessBrush";
        PreviewStatusText.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
    }

    /// <summary>未登録のチャンネルを候補として保持し、種別トグル・詳細設定を初期化して拡張エリアを表示する</summary>
    private void ShowCandidate(ChannelInfo fetchedChannel)
    {
        _previewChannel = fetchedChannel;
        PopulateCategoryComboBox();
        _notifyVideo = true;
        _notifyShort = true;
        _notifyLive  = true;
        RefreshKindToggleIcon(0);
        RefreshKindToggleIcon(1);
        RefreshKindToggleIcon(2);
        BuildDetailTabUI();
        SelectDetailTab(0);
        ExpandedArea.Visibility = Visibility.Visible;

        CheckTargetPanel.IsEnabled = !_isDormant;
        CheckTargetPanel.Opacity   = _isDormant ? DimmedOpacity : 1.0;
        CheckTargetPanel.ToolTip   = _isDormant ? DormantKindMonitoringUnavailableTooltip : null;

        DetailExpander.IsEnabled = !_isDormant;
        DetailExpander.Opacity   = _isDormant ? DimmedOpacity : 1.0;
        DetailExpander.ToolTip   = _isDormant ? DormantKindMonitoringUnavailableTooltip : null;
    }

    private async void AddChannel()
    {
        if (_isAdding || _previewChannel == null) return;

        // 登録完了まで、ボタン・入力欄・貼り付けボタンを操作できないようにする
        _isAdding = true;
        SetChannelInputEnabled(false);
        UpdateSearchOrAddButton();

        // 画面の入力値をチャンネルへ反映（未選択または未設定のカテゴリは null）
        var selectedCat = CategoryComboBox.SelectedItem as System.Windows.Controls.ComboBoxItem;
        ChannelAddService.ApplySettings(_previewChannel, new ChannelAddSettings
        {
            CategoryId  = selectedCat?.Tag as string,
            IsDormant   = _isDormant,
            NotifyVideo = _notifyVideo,
            NotifyShort = _notifyShort,
            NotifyLive  = _notifyLive,
            FocusSlots  = _detailTabPanels.Count == AppConstants.KindSlotCount
                ? _detailTabPanels.SelectMany(p => p.GetSlots()).ToList()
                : null,
        });

        // クォータ事前シミュレーション（休眠チャンネルはスキップ）
        var adjustInterval = false;
        if (!_isDormant)
        {
            var estimate = ChannelAddService.EstimateQuotaAfterAdd(_previewChannel, _settingsService);

            if (estimate.WarningLevel == QuotaWarningLevel.Exceeded)
            {
                var currentInterval = _settingsService.Settings.CheckIntervalMinutes;
                var msg = $"このチャンネルを追加すると、現在の監視間隔({currentInterval}分)では\n" +
                          $"1日のAPIクォータ({ApiQuotaHelper.DailyLimit:N0}ユニット)を超過します。\n\n" +
                          $"推定使用量: {estimate.DailyUnits:N0} ユニット/日({estimate.Percent:F0}%)\n" +
                          $"追加すると監視間隔が {estimate.RecommendedIntervalMinutes}分 に変更されます";
                if (ConfirmDialog.Show(this, "クォータ超過の警告", msg, "追加する") != true)
                {
                    // 取りやめた場合は「追加」を押せる状態に戻す
                    EndAdding();
                    return;
                }
                adjustInterval = true;
            }
            else if (estimate.WarningLevel == QuotaWarningLevel.Caution)
            {
                var msg = $"追加後のAPI推定使用量が {estimate.Percent:F0}% になります。\n追加しますか？";
                if (ConfirmDialog.Show(this, "クォータ使用量の警告", msg, "追加する") != true)
                {
                    // 取りやめた場合は「追加」を押せる状態に戻す
                    EndAdding();
                    return;
                }
            }
        }

        await ChannelAddService.AddAsync(_previewChannel, _isDormant, adjustInterval, _youtubeClient, _settingsService, _monitorService);
        ChannelAdded = true;
        _onChannelAdded?.Invoke();

        if (ContinuousAddCheckBox.IsChecked == true)
        {
            // 連続追加: 操作できる状態に戻し、入力欄を空にして次の入力を待つ
            // （入力欄を空にすると ResetCandidate が走り「検索」状態に戻る。完了文言はその後に表示して消えないようにする）
            EndAdding();
            ChannelInputBox.Text   = "";
            PreviewStatusText.Text = "✅ 追加しました。次のチャンネルを入力してください。";
            ChannelInputBox.Focus();
        }
        else
        {
            Close();
        }
    }

    // ===== 種別トグルアイコン =====

    private void BuildKindToggles()
    {
        KindToggleRow.Children.Clear();
        for (int kindSlotIndex = 0; kindSlotIndex < AppConstants.KindSlotCount; kindSlotIndex++)
        {
            int capturedIdx = kindSlotIndex;
            var border = new Border
            {
                CornerRadius    = new CornerRadius(KindToggleCornerRadius),
                Padding         = KindTogglePadding,
                Cursor          = System.Windows.Input.Cursors.Hand,
                BorderThickness = new Thickness(KindToggleBorderThickness),
                ToolTip         = AppConstants.KindSlotLabels[kindSlotIndex]
            };
            border.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            _kindToggleBorders[kindSlotIndex] = border;
            RefreshKindToggleIcon(kindSlotIndex);
            border.MouseLeftButtonDown += (_, _) =>
            {
                SetKindToggleValue(capturedIdx, !GetKindToggleValue(capturedIdx));
            };

            var lbl = new TextBlock
            {
                Text              = AppConstants.KindSlotLabels[kindSlotIndex],
                FontSize          = KindToggleLabelFontSize,
                VerticalAlignment = VerticalAlignment.Center,
                Margin            = KindToggleLabelMargin
            };
            lbl.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");

            KindToggleRow.Children.Add(border);
            KindToggleRow.Children.Add(lbl);
        }
    }

    private bool GetKindToggleValue(int idx) => idx switch
    {
        0 => _notifyVideo,
        1 => _notifyShort,
        _ => _notifyLive
    };

    private void SetKindToggleValue(int idx, bool value)
    {
        switch (idx)
        {
            case 0: _notifyVideo = value; break;
            case 1: _notifyShort = value; break;
            default: _notifyLive = value; break;
        }
        RefreshKindToggleIcon(idx);
        if (_detailTabPanels.Count == AppConstants.KindSlotCount)
        {
            _detailTabPanels[idx].SetEnabled(value);
            _detailTabPanels[idx].ApplyNavStyle(idx == _selectedDetailTab);
        }
    }

    private void RefreshKindToggleIcon(int idx)
    {
        var border = _kindToggleBorders[idx];
        if (border == null) return;
        bool active = GetKindToggleValue(idx);
        border.SetResourceReference(Border.BackgroundProperty, active ? "PrimaryBrush" : "SurfaceElevatedBrush");
        border.Child = BuildAddWindowKindIcon(AppConstants.KindSlotKinds[idx], active);
    }

    private static UIElement BuildAddWindowKindIcon(VideoKind kind, bool active)
    {
        var color = active
            ? (Brush)System.Windows.Application.Current.Resources["TextOnColorBrush"]
            : (Brush)System.Windows.Application.Current.Resources["TextMutedBrush"];

        return KindIconFactory.BuildToggleIcon(kind, color);
    }

    // ===== 詳細設定タブ =====

    private void BuildDetailTabUI()
    {
        _detailTabPanels.Clear();
        DetailFocusTabNav.Children.Clear();
        DetailFocusTabContent.Children.Clear();
        _selectedDetailTab = 0;

        bool[] kindEnabled = { _notifyVideo, _notifyShort, _notifyLive };

        for (int kindSlotIndex = 0; kindSlotIndex < AppConstants.KindSlotCount; kindSlotIndex++)
        {
            var slot = new FocusSlot
            {
                NotifyKind = AppConstants.KindSlotKinds[kindSlotIndex],
                SlotMode   = MonitorMode.Normal,
                IsEnabled  = kindEnabled[kindSlotIndex]
            };
            var panel = new FocusTabPanel(new List<FocusSlot> { slot }, _settingsService);
            panel.FixedKind = AppConstants.KindSlotKinds[kindSlotIndex];
            _detailTabPanels.Add(panel);

            // 「この設定を有効にする」→ トグルアイコンに同期
            int capturedIdx = kindSlotIndex;
            panel.OnEnabledChanged = () =>
            {
                SetKindToggleValue(capturedIdx, _detailTabPanels[capturedIdx].IsEnabled);
                _detailTabPanels[capturedIdx].ApplyNavStyle(capturedIdx == _selectedDetailTab);
            };

            int idx    = kindSlotIndex;
            var lbl    = new TextBlock { Text = AppConstants.KindSlotLabels[kindSlotIndex], FontSize = DetailTabLabelFontSize, VerticalAlignment = VerticalAlignment.Center };
            var border = new Border
            {
                Padding         = DetailTabPadding,
                Cursor          = System.Windows.Input.Cursors.Hand,
                Background      = Brushes.Transparent,
                BorderThickness = DetailTabUnderline,
                Tag             = kindSlotIndex,
                Child           = lbl
            };
            border.MouseLeftButtonUp += (_, _) => SelectDetailTab(idx);
            panel.NavBorder = border;
            panel.NavLabel  = lbl;
            panel.ApplyNavStyle(false);
            DetailFocusTabNav.Children.Add(border);
        }
    }

    private void SelectDetailTab(int idx)
    {
        _selectedDetailTab = idx;
        for (int tabIndex = 0; tabIndex < _detailTabPanels.Count; tabIndex++)
            _detailTabPanels[tabIndex].ApplyNavStyle(tabIndex == idx);

        DetailFocusTabContent.Children.Clear();
        _detailTabPanels[idx].ResetContent();
        DetailFocusTabContent.Children.Add(_detailTabPanels[idx].BuildContent());
        AppLogger.Log(LogMsg.AddChannelDetailTabSwitched, null, AppConstants.KindSlotLabels[idx]);
    }
}
