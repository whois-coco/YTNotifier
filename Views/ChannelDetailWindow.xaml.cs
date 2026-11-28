using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ComboBox    = System.Windows.Controls.ComboBox;
using Brush       = System.Windows.Media.Brush;
using Brushes     = System.Windows.Media.Brushes;
using Color       = System.Windows.Media.Color;
using Orientation = System.Windows.Controls.Orientation;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using VerticalAlignment   = System.Windows.VerticalAlignment;
using YTNotifier.Constants;
using YTNotifier.Models;
using YTNotifier.Services;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace YTNotifier.Views;

public partial class ChannelDetailWindow : Window
{
    private readonly ChannelInfo _channel;
    private readonly List<FocusTabPanel> _tabPanels = new();
    private int _selectedTab = 0;

    /// <summary>画面を開いた時点の設定の控え（取り消し・変更ログの比較元）</summary>
    private readonly ChannelSettingsSnapshot _snapshot;

    /// <summary>保存または取り消しが済んだか。どの方法で閉じても編集内容が実データに残らないようにするための印</summary>
    private bool _isSaveOrRevertCompleted = false;

    private const double TabLabelFontSize = 12; // タブのラベル
    private static readonly Thickness TabPadding     = new(14, 0, 14, 0);
    private static readonly Thickness TabUnderline   = new(0, 0, 0, 2);
    private static readonly Thickness KindIconMargin = new(0, 0, 5, 0);

    /// <summary>種類タブの見出しに並べる種類アイコンの表示サイズ</summary>
    private const double KindTabIconSize = 14;

    /// <summary>種類タブの見出しに並べる種類アイコンの描画座標系（キャンバス）の一辺の大きさ</summary>
    private const double KindTabIconCanvasSize = 24;

    /// <summary>プレミアの通知方法を持つタブ（動画タブ）の位置</summary>
    private const int PremiereUpcomingTabIndex = 0;

    /// <summary>ライブの通知方法を持つタブ（ライブ配信タブ）の位置</summary>
    private const int LiveUpcomingTabIndex = 2;

    /// <summary>クォータ超過の警告の最後の行（保存時に監視間隔が自動で変更されることの案内）</summary>
    private const string QuotaExceededAutoAdjustNote = "保存すると、上限内に収まるよう監視間隔が自動で変更されます";

    private readonly SettingsService _settingsService;
    private readonly MonitorService  _monitorService;

    public ChannelDetailWindow(ChannelInfo channel, Window owner, SettingsService settingsService, MonitorService monitorService)
    {
        _settingsService = settingsService;
        _monitorService  = monitorService;
        InitializeComponent();
        WindowScaleService.ApplyToNewWindow(this);
        Owner    = owner;
        _channel = channel;
        WindowCornerHelper.ApplyOnLoaded(this);

        ChannelNameText.Text = channel.ChannelName;
        var cat = _settingsService.Channels.Categories
            .FirstOrDefault(c => c.CategoryId == channel.CategoryId);
        CategoryText.Text = cat?.CategoryName ?? "未設定";

        _snapshot = ChannelSettingsEditService.CaptureSnapshot(channel);

        // 監視設定タブ初期化：種別（NotifyKind）ごとに集めたスロットからタブを作る
        foreach (var kindSlots in ChannelSettingsEditService.BuildKindSlotGroups(channel))
            _tabPanels.Add(new FocusTabPanel(kindSlots, _settingsService));

        // upcoming（プレミア／ライブ）通知方法をタブ内へ配置：プレミアは動画タブ(0)、ライブはライブ配信タブ(2)
        _tabPanels[0].EnableUpcomingSection(
            channel.PremiereUpcomingNotifyMode, channel.PremiereUpcomingNotifyLeadMinutes);
        _tabPanels[2].EnableUpcomingSection(
            channel.LiveUpcomingNotifyMode, channel.LiveUpcomingNotifyLeadMinutes);

        BuildTabUI();
        SelectTab(0);
        UpdateEstimate();
    }

    // ===== タブUI構築 =====

    private void BuildTabUI()
    {
        FocusTabNav.Children.Clear();
        for (int kindSlotIndex = 0; kindSlotIndex < AppConstants.KindSlotCount; kindSlotIndex++)
        {
            int idx = kindSlotIndex;
            var tab = _tabPanels[kindSlotIndex];
            tab.FixedKind = AppConstants.KindSlotKinds[kindSlotIndex];

            var lbl = new TextBlock
            {
                Text              = AppConstants.KindSlotLabels[kindSlotIndex],
                FontSize          = TabLabelFontSize,
                VerticalAlignment = VerticalAlignment.Center
            };
            var (iconElement, setIconColor) = BuildKindIcon(kindSlotIndex);
            var headerPanel = new StackPanel
            {
                Orientation       = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            headerPanel.Children.Add(iconElement);
            headerPanel.Children.Add(lbl);
            var border = new Border
            {
                Padding         = TabPadding,
                Cursor          = System.Windows.Input.Cursors.Hand,
                Background      = Brushes.Transparent,
                BorderThickness = TabUnderline,
                Tag             = kindSlotIndex,
                Child           = headerPanel
            };
            border.MouseLeftButtonUp += (_, _) => SelectTab(idx);
            tab.NavBorder       = border;
            tab.NavLabel        = lbl;
            tab.SetNavIconColor = setIconColor;
            SetTabBorderStyle(tab, false);
            FocusTabNav.Children.Add(border);

            tab.OnEnabledChanged = () =>
            {
                SetTabBorderStyle(tab, tab.NavBorder!.Tag is int tabIndexTag && tabIndexTag == _selectedTab);
                UpdateEstimate();
            };
            tab.OnModeChanged = () =>
            {
                SetTabBorderStyle(tab, tab.NavBorder!.Tag is int tabIndexTag && tabIndexTag == _selectedTab);
            };
        }
    }

    private void SelectTab(int idx)
    {
        _selectedTab = idx;
        for (int kindSlotIndex = 0; kindSlotIndex < AppConstants.KindSlotCount; kindSlotIndex++)
            SetTabBorderStyle(_tabPanels[kindSlotIndex], kindSlotIndex == idx);

        FocusTabContent.Children.Clear();
        _tabPanels[idx].ResetContent();
        FocusTabContent.Children.Add(_tabPanels[idx].BuildContent());
        AppLogger.Log(LogMsg.ChannelDetailTabSwitched, _channel.ChannelName, AppConstants.KindSlotLabels[idx]);
    }

    private void SetTabBorderStyle(FocusTabPanel tab, bool selected)
    {
        var res = System.Windows.Application.Current.Resources;
        if (tab.NavBorder == null || tab.NavLabel == null) return;

        tab.ApplyNavStyle(selected);

        if (tab.SetNavIconColor != null)
        {
            var iconBrushKey = !tab.IsEnabled ? "TextMutedBrush"
                : tab.SlotData.SlotMode switch
                {
                    MonitorMode.LowFreq => "WarningBrush",
                    MonitorMode.Focus   => "SuccessBrush",
                    _                   => "PrimaryBrush"
                };
            tab.SetNavIconColor((Brush)res[iconBrushKey]);
        }
    }

    private static (System.Windows.UIElement icon, Action<Brush> setColor) BuildKindIcon(int tabIndex)
    {
        var kind = AppConstants.KindSlotKinds[tabIndex];
        var (icon, setColor) = KindIconFactory.Build(kind, KindTabIconSize, KindTabIconCanvasSize);
        ((FrameworkElement)icon).Margin = KindIconMargin;
        return (icon, setColor);
    }

    private void RevertAndClose()
    {
        RevertChanges();
        _isSaveOrRevertCompleted = true;
        Close();
    }

    /// <summary>編集内容を取り消して実データを元の値に戻し、保存・ログ・一覧更新を行う（ウィンドウは閉じない）</summary>
    private void RevertChanges()
    {
        ChannelSettingsEditService.RestoreSnapshot(_channel, _snapshot, _settingsService);
        if (Owner is MainWindow mainWindow)
            mainWindow.Dispatcher.BeginInvoke(mainWindow.RefreshChannelList);
    }

    /// <summary>Alt+F4 等、×ボタン・キャンセル・Esc 以外の方法で閉じられた場合も編集内容を取り消す</summary>
    private void ChannelDetailWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs eventArgs)
    {
        if (_isSaveOrRevertCompleted) return;
        RevertChanges();
        _isSaveOrRevertCompleted = true;
    }

    private void TitleBar_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs eventArgs)
        => WindowTitleBarHelper.DragMoveOnPress(this, eventArgs);
    private void CloseButton_Click(object sender, RoutedEventArgs eventArgs)  => RevertAndClose();
    private void Cancel_Click(object sender, RoutedEventArgs eventArgs) => RevertAndClose();

    private void ChannelDetailWindow_KeyDown(object sender, KeyEventArgs eventArgs)
    {
        if (eventArgs.Key == Key.Escape) RevertAndClose();
    }

    private void UpdateEstimate()
    {
        if (EstimateText == null || DetailQuotaBarBg == null) return;
        var settings       = _settingsService.Settings;
        var channels       = _settingsService.Channels.GetChannelsSnapshot();
        var globalInterval = settings.CheckIntervalMinutes;
        var otherChannels  = channels.Where(c => c.IsEnabled && c.ChannelId != _channel.ChannelId);

        // % 表示用の合計（設定ページと同じ計算式）
        var currentSlots = _tabPanels.SelectMany(p => p.GetSlots()).ToList();
        var totalUnits   = ApiQuotaHelper.EstimateTotalDailyUnitsWithEditedSlots(
            globalInterval, channels, _channel.ChannelId, currentSlots);

        // セグメントバー用の内訳（比率表示のみ。合計は totalUnits に従う）
        var (otherNormal, otherLowFreq, otherFocus) =
            ApiQuotaHelper.EstimateDailyUnitsByMode(globalInterval, otherChannels);

        var (thisNormal, thisLowFreq, thisFocus) =
            ApiQuotaHelper.EstimateDailyUnitsByModeForSlots(currentSlots, globalInterval);

        var normalUnits  = otherNormal  + thisNormal;
        var lowFreqUnits = otherLowFreq + thisLowFreq;
        var focusUnits   = otherFocus   + thisFocus;
        var pct          = Math.Min(100.0, ApiQuotaHelper.ToDailyLimitPercent(totalUnits));
        var pctRounded   = (int)Math.Round(pct);

        EstimateText.Text = $"{pctRounded}%";
        var textColor = pctRounded >= ApiQuotaHelper.QuotaWarnHighThresholdPct ? "QuotaWarnHighBrush"
                      : pctRounded >= ApiQuotaHelper.QuotaWarnLowThresholdPct  ? "QuotaWarnLowBrush"
                                                                                : "SuccessBrush";
        EstimateText.Foreground = (Brush)System.Windows.Application.Current.Resources[textColor];

        void SetSegmentWidths()
        {
            var maxW      = DetailQuotaBarBg.ActualWidth;
            if (maxW <= 0) return;
            var totalBarW = Math.Max(0, maxW * pct / 100.0);

            double normalW = 0, lowFreqW = 0, focusW = 0;
            var breakdownTotal = normalUnits + lowFreqUnits + focusUnits;
            if (breakdownTotal > 0)
            {
                normalW  = Math.Floor(totalBarW * normalUnits  / (double)breakdownTotal);
                lowFreqW = Math.Floor(totalBarW * lowFreqUnits / (double)breakdownTotal);
                focusW   = totalBarW - normalW - lowFreqW;
            }
            else if (totalBarW > 0)
            {
                normalW = totalBarW;
            }

            DetailQuotaBarNormal.Width  = Math.Max(0, normalW);
            DetailQuotaBarLowFreq.Width = Math.Max(0, lowFreqW);
            DetailQuotaBarFocus.Width   = Math.Max(0, focusW);

            var quotaBarSegments = new[] { (DetailQuotaBarNormal, normalW), (DetailQuotaBarLowFreq, lowFreqW), (DetailQuotaBarFocus, focusW) };
            var nonZero = quotaBarSegments.Where(s => s.Item2 > 0).ToList();
            foreach (var (quotaBar, _) in quotaBarSegments) quotaBar.CornerRadius = new CornerRadius(0);
            if (nonZero.Count == 1)
                nonZero[0].Item1.CornerRadius = new CornerRadius(AppConstants.QuotaBarCornerRadius);
            else if (nonZero.Count > 1)
            {
                nonZero[0].Item1.CornerRadius                 = new CornerRadius(AppConstants.QuotaBarCornerRadius, 0, 0, AppConstants.QuotaBarCornerRadius);
                nonZero[nonZero.Count - 1].Item1.CornerRadius = new CornerRadius(0, AppConstants.QuotaBarCornerRadius, AppConstants.QuotaBarCornerRadius, 0);
            }
        }

        if (_detailQuotaBarHandler != null)
            DetailQuotaBarBg.SizeChanged -= _detailQuotaBarHandler;
        _detailQuotaBarHandler = (_, _) => SetSegmentWidths();
        DetailQuotaBarBg.SizeChanged += _detailQuotaBarHandler;

        if (DetailQuotaBarBg.ActualWidth > 0) SetSegmentWidths();
        else Dispatcher.BeginInvoke(SetSegmentWidths, System.Windows.Threading.DispatcherPriority.Render);
    }

    private SizeChangedEventHandler? _detailQuotaBarHandler;

    // ===== 保存 =====
    private void Save_Click(object sender, RoutedEventArgs eventArgs)
    {
        // クォータチェック
        var settings   = _settingsService.Settings;
        var channels   = _settingsService.Channels.GetChannelsSnapshot();
        var daily = ApiQuotaHelper.EstimateTotalDailyUnitsWithEditedSlots(
            settings.CheckIntervalMinutes, channels, _channel.ChannelId,
            _tabPanels.SelectMany(p => p.GetSlots()));
        var pct   = ApiQuotaHelper.ToDailyLimitPercent(daily);
        var quotaWarningLevel = ApiQuotaHelper.EvaluateQuotaWarning(daily);

        if (quotaWarningLevel == QuotaWarningLevel.Exceeded)
        {
            var msg = $"この設定では1日のAPIクォータ({ApiQuotaHelper.DailyLimit:N0}ユニット)を超過します。\n\n" +
                      $"推定使用量: {daily:N0} ユニット/日({pct:F0}%)\n\n" +
                      QuotaExceededAutoAdjustNote;
            if (ConfirmDialog.Show(this, "クォータ超過の警告", msg, "保存する") != true)
                return;
            AppLogger.Log(LogMsg.QuotaExceededOnSave, _channel.ChannelName, _channel.ChannelName, (int)Math.Round(pct));
        }
        else if (quotaWarningLevel == QuotaWarningLevel.Caution)
        {
            var msg = $"この設定後のAPI使用量が {pct:F0}% になります。\nクォータの消費にご注意ください。";
            if (ConfirmDialog.Show(this, "クォータ使用量の警告", msg, "保存する") != true)
                return;
            AppLogger.Log(LogMsg.QuotaWarningOnSave, _channel.ChannelName, _channel.ChannelName, (int)Math.Round(pct));
        }

        // タブの編集結果を詰めて、反映・保存・変更ログはサービスに任せる
        var edit = new ChannelSettingsEdit
        {
            KindSlots                         = _tabPanels.Select(p => p.GetSlots()).ToList(),
            PremiereUpcomingNotifyMode        = _tabPanels[PremiereUpcomingTabIndex].GetUpcomingMode(),
            PremiereUpcomingNotifyLeadMinutes = _tabPanels[PremiereUpcomingTabIndex].GetUpcomingLead(),
            LiveUpcomingNotifyMode            = _tabPanels[LiveUpcomingTabIndex].GetUpcomingMode(),
            LiveUpcomingNotifyLeadMinutes     = _tabPanels[LiveUpcomingTabIndex].GetUpcomingLead(),
        };
        ChannelSettingsEditService.ApplyEdit(_channel, _snapshot, edit, settings.CheckIntervalMinutes, _settingsService);

        if (quotaWarningLevel == QuotaWarningLevel.Exceeded)
            QuotaIntervalService.AdjustIntervalIfOverLimit(_channel, _settingsService, _monitorService);

        _isSaveOrRevertCompleted = true;
        DialogResult = true;
        Close();
    }
}
