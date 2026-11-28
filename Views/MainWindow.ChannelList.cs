using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using YTNotifier.Constants;
using YTNotifier.Models;
using YTNotifier.Services;
using Application      = System.Windows.Application;
using Brush            = System.Windows.Media.Brush;
using Brushes          = System.Windows.Media.Brushes;
using Button           = System.Windows.Controls.Button;
using Cursors          = System.Windows.Input.Cursors;
using DataObject       = System.Windows.DataObject;
using DragDropEffects  = System.Windows.DragDropEffects;
using DragEventArgs    = System.Windows.DragEventArgs;
using Geometry         = System.Windows.Media.Geometry;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using KeyEventArgs     = System.Windows.Input.KeyEventArgs;
using Orientation      = System.Windows.Controls.Orientation;
using Path             = System.Windows.Shapes.Path;
using TextBox          = System.Windows.Controls.TextBox;

namespace YTNotifier.Views;

public partial class MainWindow : System.Windows.Window
{
    /// <summary>通知に埋め込まれた動画を開いたときに、動作ログへ残す開いた対象の名前</summary>
    private const string ToastVideoLogLabel = "通知動画";

    internal bool _editMode             = false;
    private bool _dormantEditMode       = false;
    private bool _uncategorizedCollapsed         = false;

    // ===== 編集モード =====
    private void EditModeButton_Click(object sender, RoutedEventArgs eventArgs)
    {
        _editMode = !_editMode;
        if (_editMode)
        {
            EditModeButton.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "PrimaryBrush");
            EditModeButton.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "TextOnColorBrush");
        }
        else
        {
            EditModeButton.Background = Brushes.Transparent;
            EditModeButton.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "TextSecondaryBrush");
        }

        AppLogger.Log(_editMode ? LogMsg.EditModeOn : LogMsg.EditModeOff);
        RefreshChannelList();
        RefreshDormantChannelList();
    }

    private void MuteWordButton_Click(object sender, RoutedEventArgs eventArgs)
    {
        new MuteWordSettingsWindow(this, _settingsService).ShowDialog();
    }

    private static void SetDeleteButtonVisibility(Border row, bool visible)
    {
        if (row.Child is not Grid outerGrid) return;
        var contentGrid = outerGrid.Children.OfType<Grid>().FirstOrDefault();
        if (contentGrid == null) return;

        // 通常モード: StackPanel内のButton（actionsパネル）
        foreach (var btn in contentGrid.Children.OfType<StackPanel>().SelectMany(p => p.Children.OfType<Button>()))
            btn.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

        // コンパクトモード: Grid直下のButton（削除ボタン）
        foreach (var btn in contentGrid.Children.OfType<Button>())
            btn.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

        var handle = contentGrid.Children.OfType<Border>()
            .FirstOrDefault(b => b.Tag is string s && s == "DragHandle");
        if (handle != null)
        {
            handle.Opacity = visible ? 1.0 : 0.0;
            handle.Cursor  = visible ? Cursors.SizeAll : Cursors.Arrow;
        }
    }

    private static void SetRowInteractive(Border row, bool enabled)
    {
        if (row.Child is not Grid outerGrid) return;
        var contentGrid = outerGrid.Children.OfType<Grid>().FirstOrDefault();
        if (contentGrid == null) return;

        foreach (var iconBorder in contentGrid.Children.OfType<Border>().Where(b => b.Tag is string s && s == "IconBorder"))
        {
            iconBorder.IsHitTestVisible = enabled;
            iconBorder.Opacity          = enabled ? 1.0 : 0.5;
        }

        // 種別トグルは編集モード中のみ動作するが常にヒットテスト可能
        foreach (var toggle in contentGrid.Children.OfType<StackPanel>()
            .Where(p => Grid.GetColumn(p) == 2)
            .SelectMany(p => p.Children.OfType<StackPanel>())
            .SelectMany(p => p.Children.OfType<Border>()))
        {
            toggle.IsHitTestVisible = true;
            toggle.Opacity          = 1.0;
        }
    }

    // ===== ステータス絞り込み（チャンネルリストのみ） =====

    // BuildStatusRow がカードに表示するステータスに対応する絞り込み項目
    private enum ChannelStatusFilter
    {
        Favorite,
        Video,
        Short,
        Live,
        Premiere,
    }

    private ChannelStatusFilter? _channelStatusFilter;

    private static string GetChannelStatusFilterLabel(ChannelStatusFilter filter) => filter switch
    {
        ChannelStatusFilter.Favorite => "お気に入り",
        ChannelStatusFilter.Video    => "動画",
        ChannelStatusFilter.Short    => "Short",
        ChannelStatusFilter.Live     => "ライブ",
        ChannelStatusFilter.Premiere => "プレミア公開",
        _                            => string.Empty,
    };

    // カード表示（BuildStatusRow）と同じ判定元（ResolveCardStatus）を使い、フィルター結果とカード表示を常に一致させる。
    // ライブとプレミアの同時進行のようにカードへ複数の表示が出るチャンネルは、対応する複数のフィルターすべてに一致する。
    private static bool MatchesChannelStatusFilter(ChannelInfo ch, ChannelStatusFilter filter)
    {
        var cardStatus     = MonitorService.ResolveCardStatus(ch);
        var anyStatusShown = cardStatus.ActiveLiveEntries.Count > 0
                          || cardStatus.ActivePremiereEntries.Count > 0
                          || cardStatus.PendingLiveDisplay != null
                          || cardStatus.PendingPremiereDisplay != null;

        // BuildStatusRow の fallback（種別ピル）が表示される条件と同一
        var kindPillShown = !anyStatusShown
                         && !ch.State.LatestVideoDeleted
                         && !string.IsNullOrEmpty(ch.State.LatestTitle)
                         && ch.State.LatestKind.HasValue;

        return filter switch
        {
            ChannelStatusFilter.Favorite => ch.IsFavorite,
            ChannelStatusFilter.Video    => kindPillShown && ch.State.LatestKind == VideoKind.Video,
            ChannelStatusFilter.Short    => kindPillShown && ch.State.LatestKind == VideoKind.Short,
            ChannelStatusFilter.Live     => cardStatus.ActiveLiveEntries.Count > 0
                                            || cardStatus.PendingLiveDisplay != null
                                            || (kindPillShown && ch.State.LatestKind == VideoKind.Live),
            ChannelStatusFilter.Premiere => cardStatus.ActivePremiereEntries.Count > 0
                                            || cardStatus.PendingPremiereDisplay != null
                                            || (kindPillShown && ch.State.LatestKind == VideoKind.Premiere),
            _                            => false,
        };
    }

    private void FilterButton_Click(object sender, RoutedEventArgs eventArgs)
    {
        FilterButton.ContextMenu ??= BuildChannelFilterMenu();
        FilterButton.ContextMenu.PlacementTarget = FilterButton;
        FilterButton.ContextMenu.Placement       = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        FilterButton.ContextMenu.IsOpen          = true;
    }

    private ContextMenu BuildChannelFilterMenu()
    {
        var menu  = new ContextMenu();
        WindowScaleService.ApplyScaleToContextMenu(menu, _scaleTransform);
        var items = new List<MenuItem>();

        foreach (ChannelStatusFilter filter in Enum.GetValues<ChannelStatusFilter>())
        {
            var item = new MenuItem { Header = GetChannelStatusFilterLabel(filter), IsCheckable = true, Tag = filter };
            item.Click += (_, _) => ApplyChannelStatusFilter(filter);
            items.Add(item);
            menu.Items.Add(item);
        }

        menu.Items.Add(new Separator());

        var clearItem = new MenuItem { Header = "フィルターを解除" };
        clearItem.Click += (_, _) => ClearChannelStatusFilter();
        menu.Items.Add(clearItem);

        menu.Opened += (_, _) =>
        {
            foreach (var item in items)
                item.IsChecked = item.Tag is ChannelStatusFilter itemFilter && _channelStatusFilter == itemFilter;
            clearItem.IsEnabled = _channelStatusFilter.HasValue;
            clearItem.Opacity   = _channelStatusFilter.HasValue ? 1.0 : 0.4;
        };

        return menu;
    }

    private void ApplyChannelStatusFilter(ChannelStatusFilter filter)
    {
        _channelStatusFilter = filter;

        // 検索との排他: 検索クエリをクリアし、検索ボックスも閉じる
        if (_searchExpanded) AnimateSearchCore(MainSearchUi, false);
        if (!string.IsNullOrEmpty(_searchQuery) || !string.IsNullOrEmpty(ChannelSearchBox.Text))
        {
            ChannelSearchBox.Text        = "";
            _searchQuery                 = "";
            SearchPlaceholder.Visibility = Visibility.Visible;
        }

        SetFilterButtonActive(true);
        AppLogger.Log(LogMsg.ChannelFilterApplied, null, GetChannelStatusFilterLabel(filter));
        RefreshChannelList();
    }

    private void ClearChannelStatusFilter()
    {
        if (!_channelStatusFilter.HasValue) return;
        _channelStatusFilter = null;
        SetFilterButtonActive(false);
        AppLogger.Log(LogMsg.ChannelFilterCleared);
        RefreshChannelList();
    }

    private void SetFilterButtonActive(bool active)
    {
        if (active)
        {
            FilterButton.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "PrimaryBrush");
            FilterButton.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "TextOnColorBrush");
        }
        else
        {
            FilterButton.Background = Brushes.Transparent;
            FilterButton.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "TextSecondaryBrush");
        }
    }

    // ===== チャンネル一覧 =====
    internal void RefreshChannelList()
    {
        var settings   = _settingsService.Settings;
        var channels   = _settingsService.Channels.GetChannelsSnapshot();
        var categories = _settingsService.Channels.Categories.OrderBy(c => c.SortOrder);

        ChannelList.Children.Clear();
        var activeCount  = channels.Count(c => !c.IsDormant);
        if (_currentNav == "Watch")
            TitleCountText.Text = $"{activeCount}{AppConstants.ChannelCountUnitSuffix}";
        EmptyState.Visibility = activeCount == 0 ? Visibility.Visible : Visibility.Collapsed;

        // 検索モード: カテゴリなしで部分一致チャンネルのみ表示
        if (!string.IsNullOrEmpty(_searchQuery))
        {
            var matched = channels.Where(c =>
                !c.IsDormant &&
                c.ChannelName.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase)).ToList();
            EmptyState.Visibility = matched.Count == 0 && channels.Count > 0
                ? Visibility.Visible : Visibility.Collapsed;
            foreach (var ch in matched) ChannelList.Children.Add(CreateChannelRow(ch));
            return;
        }

        // フィルターモード: カテゴリなしで該当ステータスのチャンネルのみ表示
        if (_channelStatusFilter.HasValue)
        {
            var matched = channels.Where(c =>
                !c.IsDormant &&
                MatchesChannelStatusFilter(c, _channelStatusFilter.Value)).ToList();
            EmptyState.Visibility = matched.Count == 0 && channels.Count > 0
                ? Visibility.Visible : Visibility.Collapsed;
            foreach (var ch in matched) ChannelList.Children.Add(CreateChannelRow(ch));
            return;
        }

        // カテゴリなし表示（NoCategoryMode）では、見出し行を出さず折りたたみ状態も無視して、
        // カテゴリ表示と同じ並び（カテゴリ順 → カテゴリ内はリスト順 → 未分類）ですべて表示する
        var noCategoryMode = settings.NoCategoryMode;

        foreach (var cat in categories)
        {
            var catChannels = channels.Where(c => !c.IsDormant && c.CategoryId == cat.CategoryId).ToList();
            if (!noCategoryMode)
                ChannelList.Children.Add(CreateCategoryRow(cat, catChannels.Count(c => c.HasUnread)));
            if (noCategoryMode || !cat.IsCollapsed)
                foreach (var ch in catChannels) ChannelList.Children.Add(CreateChannelRow(ch));
        }

        var monCatIds     = new HashSet<string>(categories.Select(c => c.CategoryId));
        var uncategorized = channels.Where(c => !c.IsDormant && (string.IsNullOrEmpty(c.CategoryId) || !monCatIds.Contains(c.CategoryId))).ToList();
        if (noCategoryMode || uncategorized.Count > 0)
        {
            if (!noCategoryMode)
                ChannelList.Children.Add(CreateUncategorizedRow(uncategorized.Count(c => c.HasUnread), _uncategorizedCollapsed));
            if (noCategoryMode || !_uncategorizedCollapsed)
                foreach (var ch in uncategorized) ChannelList.Children.Add(CreateChannelRow(ch));
        }

        if (_editMode)
            foreach (var child in ChannelList.Children.OfType<Border>().Where(b => b.Tag is ChannelInfo))
            {
                SetRowInteractive(child, false);
                SetDeleteButtonVisibility(child, true);
            }

        UpdateNavWatchBadge();
    }

    internal void UpdateNavWatchBadge()
    {
        var count = _settingsService.Channels.GetChannelsSnapshot().Count(c => c.HasUnread);
        if (_navWatchUnreadText   != null) _navWatchUnreadText.Text   = count.ToString();
        if (_navWatchCompactText  != null) _navWatchCompactText.Text  = count.ToString();
        if (_navWatchUnreadBadge  != null)
            _navWatchUnreadBadge.Visibility  = (!_sidebarCollapsed && count > 0)
                ? Visibility.Visible : Visibility.Collapsed;
        if (_navWatchCompactBadge != null)
            _navWatchCompactBadge.Visibility = (_sidebarCollapsed && count > 0)
                ? Visibility.Visible : Visibility.Collapsed;
    }

    // ===== チャンネル操作 =====
    public async Task OpenChannelLatestVideoFromToastAsync(ChannelInfo ch, string? toastUrl = null)
        => await OpenChannelLatestVideoAsync(ch, toastUrl);

    private Task OpenChannelLatestVideoAsync(ChannelInfo ch, string? toastUrl = null)
    {
        if (ch.HasUnread)
        {
            ch.HasUnread = false;
            _settingsService.Channels.UpdateChannelSilent(ch);
            _settingsService.MarkDirty();
            Application.Current.Dispatcher.Invoke(() => RefreshChannelList());
        }

        if (!ch.NotifyVideo && !ch.NotifyShort && !ch.NotifyLive)
        {
            BrowserLaunchHelper.OpenUrl(ch.ChannelUrl);
            AppLogger.Log(LogMsg.OpenChannelPage, ch.ChannelName);
            return Task.CompletedTask;
        }

        // toast に埋め込まれた URL（通知対象の動画）を直接開く
        if (!string.IsNullOrEmpty(toastUrl))
        {
            BrowserLaunchHelper.OpenUrl(toastUrl);
            AppLogger.Log(LogMsg.OpenLatestVideo, ch.ChannelName, ToastVideoLogLabel);
            return Task.CompletedTask;
        }

        // toastUrl がない場合（チャンネル行クリック等）は保存済みの状態から遷移先を判定する
        string url;
        var cardStatus = MonitorService.ResolveCardStatus(ch);
        if (!string.IsNullOrEmpty(cardStatus.ClickTargetVideoId))
        {
            url = YouTubeConstants.WatchUrlBase + cardStatus.ClickTargetVideoId;
            AppLogger.Log(LogMsg.OpenLatestVideo, ch.ChannelName, KindLabel(cardStatus.ClickTargetKind!.Value));
        }
        else
        {
            url = ch.ChannelUrl;
            AppLogger.Log(LogMsg.OpenChannelPage, ch.ChannelName);
        }

        BrowserLaunchHelper.OpenUrl(url);
        return Task.CompletedTask;
    }

    private void ShowRenameDialog(ChannelInfo ch)
    {
        var name = ShowCategoryNameDialog("名称を変更", ch.ChannelName);
        if (name == null) return;
        ch.ChannelName = name;
        _settingsService.Channels.UpdateChannel(ch);
        AppLogger.Log(LogMsg.ChannelRenamed, null, name);
        RefreshChannelList();
    }

    private void ConfirmAndDeleteChannel(ChannelInfo ch)
    {
        if (ConfirmDialog.Show(this, "チャンネルを削除", $"「{ch.ChannelName}」を削除しますか？", "削除") != true) return;
        var oldCategoryId = ch.CategoryId;
        var oldIsDormant  = ch.IsDormant;
        _settingsService.Channels.RemoveChannel(ch.ChannelId);
        AppLogger.Log(LogMsg.ChannelRemoved, ch.ChannelName);
        RefreshChannelList();
        RefreshDormantChannelList();
        CheckCategoryAutoDelete(oldCategoryId, oldIsDormant);
    }

    // ===== カテゴリ自動削除確認 =====
    // 指定カテゴリの所属チャンネルが0件になった場合、削除するかどうかを確認する
    private void CheckCategoryAutoDelete(string? categoryId, bool isDormant)
    {
        if (string.IsNullOrEmpty(categoryId)) return;
        if (_settingsService.Channels.GetChannelsSnapshot().Any(c => c.CategoryId == categoryId && c.IsDormant == isDormant)) return;

        var categories = isDormant ? _settingsService.Channels.DormantCategories : _settingsService.Channels.Categories;
        var cat = categories.FirstOrDefault(c => c.CategoryId == categoryId);
        if (cat == null) return;

        if (ConfirmDialog.Show(this, "カテゴリ削除の確認", $"「{cat.CategoryName}」にはチャンネルがなくなりました。カテゴリを削除しますか？", "削除") != true) return;

        AppLogger.Log(LogMsg.CategoryDeleted, null, cat.CategoryName);
        if (isDormant) _settingsService.Channels.RemoveDormantCategory(cat.CategoryId);
        else           _settingsService.Channels.RemoveCategory(cat.CategoryId);

        if (isDormant) RefreshDormantChannelList();
        else           RefreshChannelList();
    }

    private void DeleteChannel_Click(object sender, RoutedEventArgs eventArgs)
    {
        eventArgs.Handled = true;
        if (sender is not Button btn || btn.Tag is not ChannelInfo ch) return;
        ConfirmAndDeleteChannel(ch);
    }

    // ===== チャンネル追加 =====
    private void AddChannelHeader_Click(object sender, RoutedEventArgs eventArgs)
    {
        AppLogger.Log(LogMsg.AddChannelDialogOpened);
        if (_currentNav == "Dormant")
        {
            var dlg = new AddChannelWindow(
                _settingsService, _monitorService,
                isDormant: true,
                onChannelAdded: () =>
                {
                    Dispatcher.Invoke(RefreshChannelList);
                    Dispatcher.Invoke(RefreshDormantChannelList);
                })
            { Owner = this };
            dlg.ShowDialog();
        }
        else
        {
            var dlg = new AddChannelWindow(_settingsService, _monitorService, onChannelAdded: () =>
            {
                Dispatcher.Invoke(RefreshChannelList);
            })
            { Owner = this };
            dlg.ShowDialog();
        }
    }

    // ===== 手動チェック =====
    private async void ManualCheckButton_Click(object sender, RoutedEventArgs eventArgs)
    {
        if (!_monitorService.IsManualCheckAllowed()) return;

        AppLogger.Log(LogMsg.ManualCheckTriggered);
        InlineCheckButton.IsEnabled = false;
        Nav_Click(NavWatch, eventArgs);
        try
        {
            await _monitorService.ManualCheckAsync();
            RefreshChannelList();
        }
        finally
        {
            InlineCheckButton.IsEnabled = _monitorService.IsManualCheckAllowed();
        }
    }
}
