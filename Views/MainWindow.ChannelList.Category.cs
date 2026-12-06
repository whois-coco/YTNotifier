using System;
using System.Collections.Generic;
using System.Diagnostics;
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
    private const int    CategoryRowHeight          = 27;
    private const int    CategoryRowHeightCompact   = 24;
    private const int    CategoryBadgeSize          = 18;

    /// <summary>未分類見出し行の Tag 値（開閉状態の識別に使う）</summary>
    private const string UncategorizedRowTag = "uncategorized";

    /// <summary>
    /// カテゴリ開閉アニメーションの所要時間（ミリ秒）。
    /// 検索ボックスの開閉アニメーション（SearchAnimateDurationMs = 200）と同じ体感に揃える。
    /// </summary>
    private const int CategoryToggleAnimDurationMs = 200;

    /// <summary>カテゴリ開閉アニメーションの実行中フラグ（多重クリック抑止）</summary>
    private bool _categoryToggleAnimating = false;

    private const double CategoryHeaderCornerRadius = 4;   // カテゴリ見出しの角丸
    private const double CategoryArrowFontSize      = 9;   // 開閉の▶▼
    private const double CategoryNameFontSize       = 11;  // カテゴリ名
    private const double CategoryBadgeFontSize      = 13;  // 未読バッジの件数
    private const double CategoryDimmedOpacity      = 0.4; // 対象が無いメニュー項目の薄さ

    private static readonly Thickness CategoryHeaderMargin     = new(0, 3, 0, 1);
    private static readonly Thickness CategoryArrowMargin      = new(0, 0, 6, 0);
    private static readonly Thickness CategoryBadgePadding     = new(5, 0, 5, 0);
    private static readonly Thickness CategoryBadgeMargin      = new(6, 0, 0, 0);
    private static readonly Thickness CategoryHeaderPadding    = new(8, 0, 8, 0);

    // ===== カテゴリ行の共通ヘッダー生成 =====
    private Border CreateGroupHeaderRow(string label, int unreadCount, bool isCollapsed, object tag)
    {
        var settings = _settingsService.Settings;
        var rowHeight = settings.CompactMode ? CategoryRowHeightCompact : CategoryRowHeight;
        var row = new Border
        {
            Height              = rowHeight,
            Margin              = CategoryHeaderMargin,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            CornerRadius        = new CornerRadius(CategoryHeaderCornerRadius),
            Cursor              = Cursors.Hand,
            Tag                 = tag
        };
        SetDynamicBrush(row, Border.BackgroundProperty, "SurfaceElevatedBrush");

        var arrow = new TextBlock
        {
            Text              = isCollapsed ? "▶" : "▼",
            FontSize          = CategoryArrowFontSize,
            VerticalAlignment = VerticalAlignment.Center,
            Margin            = CategoryArrowMargin
        };
        SetDynamicBrush(arrow, TextBlock.ForegroundProperty, "TextMutedBrush");

        var nameText = new TextBlock
        {
            Text              = label,
            FontSize          = CategoryNameFontSize,
            FontWeight        = FontWeights.Bold,
            VerticalAlignment = VerticalAlignment.Center,
        };
        SetDynamicBrush(nameText, TextBlock.ForegroundProperty, "TextSecondaryBrush");

        var badgeText = new TextBlock
        {
            Text                = unreadCount.ToString(),
            FontSize            = CategoryBadgeFontSize,
            FontWeight          = FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment   = VerticalAlignment.Center,
            TextAlignment       = TextAlignment.Center,
        };
        SetDynamicBrush(badgeText, TextBlock.ForegroundProperty, "TextOnColorBrush");

        var badge = new Border
        {
            CornerRadius        = new CornerRadius(CategoryBadgeSize / 2),
            Height              = CategoryBadgeSize,
            MinWidth            = CategoryBadgeSize,
            Padding             = CategoryBadgePadding,
            Margin              = CategoryBadgeMargin,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment   = VerticalAlignment.Center,
            Visibility          = unreadCount > 0 ? Visibility.Visible : Visibility.Collapsed,
            Child               = badgeText
        };
        SetDynamicBrush(badge, Border.BackgroundProperty, "AccentBrush");

        row.Child = new StackPanel
        {
            Orientation       = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin            = CategoryHeaderPadding,
            Children          = { arrow, nameText, badge }
        };
        return row;
    }

    private Border CreateUncategorizedRow(int unreadCount, bool isCollapsed)
    {
        var row = CreateGroupHeaderRow(AppConstants.UncategorizedLabel, unreadCount, isCollapsed, UncategorizedRowTag);
        row.MouseLeftButtonUp += (_, _) =>
        {
            if (_categoryToggleAnimating) return;
            AppLogger.Log(LogMsg.CategoryCollapsed, null, AppConstants.UncategorizedLabel, !_uncategorizedCollapsed ? AppConstants.LogCollapsedText : AppConstants.LogExpandedText);
            AnimateCategoryToggle(UncategorizedRowTag, _uncategorizedCollapsed, () =>
            {
                _uncategorizedCollapsed = !_uncategorizedCollapsed;
            });
        };
        row.ContextMenu = BuildUncategorizedContextMenu();
        return row;
    }

    private ContextMenu BuildUncategorizedContextMenu()
    {
        var menu = new ContextMenu();
        WindowScaleService.ApplyScaleToContextMenu(menu, _scaleTransform);

        var clearNewItem = new MenuItem { Header = "🔔 NEWバッジを全て消す" };
        clearNewItem.Click += (_, _) =>
        {
            var channels = _settingsService.Channels.GetChannelsSnapshot()
                .Where(c => string.IsNullOrEmpty(c.CategoryId) && c.HasUnread).ToList();
            foreach (var unreadChannel in channels) unreadChannel.HasUnread = false;
            if (channels.Count > 0)
            {
                _settingsService.MarkDirty();
                RefreshChannelList();
            }
            AppLogger.Log(LogMsg.CategoryContextClearNew, null, AppConstants.UncategorizedLabel);
        };

        menu.Items.Add(clearNewItem);

        menu.Opened += (_, _) =>
        {
            var hasUnread = _settingsService.Channels.GetChannelsSnapshot()
                .Any(c => string.IsNullOrEmpty(c.CategoryId) && c.HasUnread);
            clearNewItem.IsEnabled = hasUnread;
            clearNewItem.Opacity   = hasUnread ? 1.0 : CategoryDimmedOpacity;
        };

        return menu;
    }

    private Border CreateCategoryRow(CategoryInfo cat, int unreadCount)
    {
        var row = CreateGroupHeaderRow(cat.CategoryName, unreadCount, cat.IsCollapsed, cat);
        row.ContextMenu = BuildCategoryContextMenu(cat);

        row.MouseLeftButtonUp += (_, _) =>
        {
            if (_categoryToggleAnimating) return;
            // ログは従来どおり「変更後の状態」を出す（従来は反転後に評価していたため !cat.IsCollapsed と等価）
            AppLogger.Log(LogMsg.CategoryCollapsed, null, cat.CategoryName, !cat.IsCollapsed ? AppConstants.LogCollapsedText : AppConstants.LogExpandedText);
            AnimateCategoryToggle(cat, cat.IsCollapsed, () =>
            {
                cat.IsCollapsed = !cat.IsCollapsed;
                _settingsService.MarkDirty();
            });
        };

        AttachCategoryRowDragEvents(row, cat, MainCategoryDnd);

        return row;
    }

    // ===== カテゴリ名入力ダイアログ =====
    private string? ShowCategoryNameDialog(string title, string defaultValue = "") => NameInputDialog.Show(this, title, defaultValue);

    private ContextMenu BuildCategoryContextMenu(CategoryInfo cat)
    {
        var menu = new ContextMenu();
        WindowScaleService.ApplyScaleToContextMenu(menu, _scaleTransform);

        var clearNewItem = new MenuItem { Header = "🔔 NEWバッジを全て消す" };
        clearNewItem.Click += (_, _) =>
        {
            var channels = _settingsService.Channels.GetChannelsSnapshot()
                .Where(c => c.CategoryId == cat.CategoryId && c.HasUnread).ToList();
            foreach (var unreadChannel in channels) unreadChannel.HasUnread = false;
            if (channels.Count > 0)
            {
                _settingsService.MarkDirty();
                RefreshChannelList();
            }
            AppLogger.Log(LogMsg.CategoryContextClearNew, null, cat.CategoryName);
        };

        var expandAllItem = new MenuItem { Header = "▼ 全てのカテゴリを展開" };
        expandAllItem.Click += (_, _) =>
        {
            _settingsService.Channels.SetAllCategoriesCollapsed(false);
            _uncategorizedCollapsed = false;
            AppLogger.Log(LogMsg.CategoryContextExpandAll);
            RefreshChannelList();
        };

        var collapseAllItem = new MenuItem { Header = "▶ 全てのカテゴリを閉じる" };
        collapseAllItem.Click += (_, _) =>
        {
            _settingsService.Channels.SetAllCategoriesCollapsed(true);
            _uncategorizedCollapsed = true;
            AppLogger.Log(LogMsg.CategoryContextCollapseAll);
            RefreshChannelList();
        };

        var renameItem = new MenuItem { Header = "✏ カテゴリ名を変更" };
        renameItem.Click += (_, _) =>
        {
            var newName = ShowCategoryNameDialog("カテゴリ名を変更", cat.CategoryName);
            if (newName != null) { AppLogger.Log(LogMsg.CategoryRenamed, null, cat.CategoryName, newName); _settingsService.Channels.RenameCategory(cat.CategoryId, newName); RefreshChannelList(); }
        };

        var deleteItem = new MenuItem { Header = "🗑 カテゴリを削除" };
        deleteItem.Click += (_, _) =>
        {
            if (ConfirmDialog.Show(this, "カテゴリ削除", $"「{cat.CategoryName}」を削除しますか？\nチャンネルは未分類に移動されます。", "削除") == true)
            {
                AppLogger.Log(LogMsg.CategoryDeleted, null, cat.CategoryName);
                _settingsService.Channels.RemoveCategory(cat.CategoryId);
                RefreshChannelList();
            }
        };

        menu.Items.Add(clearNewItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(expandAllItem);
        menu.Items.Add(collapseAllItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(renameItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(deleteItem);

        menu.Opened += (_, _) =>
        {
            var hasUnread = _settingsService.Channels.GetChannelsSnapshot()
                .Any(c => c.CategoryId == cat.CategoryId && c.HasUnread);
            clearNewItem.IsEnabled = hasUnread; clearNewItem.Opacity = hasUnread ? 1.0 : CategoryDimmedOpacity;
            expandAllItem.IsEnabled   = true; expandAllItem.Opacity   = 1.0;
            collapseAllItem.IsEnabled = true; collapseAllItem.Opacity = 1.0;
            renameItem.Visibility  = _editMode ? Visibility.Visible : Visibility.Collapsed;
            deleteItem.Visibility  = _editMode ? Visibility.Visible : Visibility.Collapsed;
            // 1つ目のセパレータは常に表示、残りは編集モードのみ
            var separators = menu.Items.OfType<Separator>().ToList();
            for (int separatorIndex = 0; separatorIndex < separators.Count; separatorIndex++)
                separators[separatorIndex].Visibility = (separatorIndex == 0 || _editMode) ? Visibility.Visible : Visibility.Collapsed;
        };
        return menu;
    }

    // ===== カテゴリ開閉アニメーション =====

    /// <summary>
    /// カテゴリ見出し（カテゴリ行 or 未分類行）配下のチャンネル行を、高さ＋透明度のアニメーションで開閉する。
    /// </summary>
    /// <param name="headerTag">見出し行の Tag（CategoryInfo または UncategorizedRowTag）。再構築後の再検索に使う。</param>
    /// <param name="currentlyCollapsed">クリック時点で折り畳み状態か（true = これから展開する）。</param>
    /// <param name="applyNewState">開閉状態を実際に反転する処理（IsCollapsed 反転・必要なら MarkDirty）。</param>
    private void AnimateCategoryToggle(object headerTag, bool currentlyCollapsed, Action applyNewState)
    {
        _categoryToggleAnimating = true;

        if (currentlyCollapsed)
        {
            // ---- 展開: 先に再構築して行を生成 → 畳んだ状態から開く ----
            applyNewState();
            RefreshChannelList();

            var rows = CollectCategoryChildRows(headerTag);
            if (rows.Count == 0) { _categoryToggleAnimating = false; return; }

            RunCategoryRowsAnimation(rows, expand: true, onCompleted: () =>
            {
                foreach (var channelRow in rows)
                {
                    channelRow.BeginAnimation(FrameworkElement.HeightProperty, null);
                    channelRow.BeginAnimation(UIElement.OpacityProperty, null);
                    channelRow.Height        = GetChannelRowTargetHeight();
                    channelRow.Opacity       = 1.0;
                    channelRow.ClipToBounds  = false;
                }
                _categoryToggleAnimating = false;
            });
        }
        else
        {
            // ---- 折り畳み: 現在の行を畳んでから再構築 ----
            var rows = CollectCategoryChildRows(headerTag);
            if (rows.Count == 0)
            {
                applyNewState();
                RefreshChannelList();
                _categoryToggleAnimating = false;
                return;
            }

            RunCategoryRowsAnimation(rows, expand: false, onCompleted: () =>
            {
                // アニメーションのクロックが Border を参照し続けないよう停止してから破棄
                foreach (var channelRow in rows)
                {
                    channelRow.BeginAnimation(FrameworkElement.HeightProperty, null);
                    channelRow.BeginAnimation(UIElement.OpacityProperty, null);
                }
                applyNewState();
                RefreshChannelList();
                _categoryToggleAnimating = false;
            });
        }
    }

    /// <summary>指定タグの見出し行の直後に連続して並ぶチャンネル行（Tag が ChannelInfo の Border）を集める。</summary>
    private List<Border> CollectCategoryChildRows(object headerTag)
    {
        var result = new List<Border>();
        int headerIdx = -1;
        for (int childIndex = 0; childIndex < ChannelList.Children.Count; childIndex++)
        {
            if (ChannelList.Children[childIndex] is Border childBorder && Equals(childBorder.Tag, headerTag)) { headerIdx = childIndex; break; }
        }
        if (headerIdx < 0) return result;

        for (int childIndex = headerIdx + 1; childIndex < ChannelList.Children.Count; childIndex++)
        {
            if (ChannelList.Children[childIndex] is not Border childBorder) break;
            if (childBorder.Tag is ChannelInfo) result.Add(childBorder);
            else break;   // 次のカテゴリ見出し / 未分類見出しに到達
        }
        return result;
    }

    /// <summary>チャンネル行の本来の高さ（コンパクト設定で変わる）。</summary>
    private double GetChannelRowTargetHeight()
        => _settingsService.Settings.CompactMode
            ? ChannelRowHeightCompact
            : ChannelRowHeight;

    /// <summary>チャンネル行群を一括で開閉アニメーションする。最後の行の完了で onCompleted を呼ぶ。</summary>
    private void RunCategoryRowsAnimation(List<Border> rows, bool expand, Action onCompleted)
    {
        var target   = GetChannelRowTargetHeight();
        var duration = TimeSpan.FromMilliseconds(CategoryToggleAnimDurationMs);
        var ease     = new CubicEase { EasingMode = EasingMode.EaseOut };

        for (int rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            var channelRow = rows[rowIndex];
            channelRow.ClipToBounds = true;

            double fromHeight  = expand ? 0.0    : target;
            double toHeight    = expand ? target : 0.0;
            double fromOpacity = expand ? 0.0    : 1.0;
            double toOpacity   = expand ? 1.0    : 0.0;

            if (expand) { channelRow.Height = 0.0; channelRow.Opacity = 0.0; }

            var heightAnim = new DoubleAnimation(fromHeight, toHeight, duration) { EasingFunction = ease };
            var opacityAnim = new DoubleAnimation(fromOpacity, toOpacity, duration) { EasingFunction = ease };

            if (rowIndex == rows.Count - 1)
                heightAnim.Completed += (_, _) => onCompleted();

            channelRow.BeginAnimation(FrameworkElement.HeightProperty, heightAnim);
            channelRow.BeginAnimation(UIElement.OpacityProperty, opacityAnim);
        }
    }
}
