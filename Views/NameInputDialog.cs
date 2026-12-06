using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using YTNotifier.Services;
using Application      = System.Windows.Application;
using Button           = System.Windows.Controls.Button;
using Geometry         = System.Windows.Media.Geometry;
using Orientation      = System.Windows.Controls.Orientation;
using Path             = System.Windows.Shapes.Path;
using TextBox          = System.Windows.Controls.TextBox;

namespace YTNotifier.Views;

/// <summary>名前入力ダイアログ（OK／キャンセル）。
/// カテゴリの作成・名称変更、チャンネル名の変更、チャンネル追加画面からのカテゴリ作成で共用する</summary>
internal static class NameInputDialog
{
    private const double DialogWidth        = 360;
    private const double DialogHeight       = 160;
    private const double DialogBorderThickness = 1;
    /// <summary>タイトルアイコンの描画座標系（24×24）の1辺</summary>
    private const double TitleIconCanvasSize = 24;
    /// <summary>タイトルアイコン（フォルダ）の線画</summary>
    private const string TitleIconData = "M20 20a2 2 0 0 0 2-2V8a2 2 0 0 0-2-2h-7.9a2 2 0 0 1-1.69-.9L9.6 3.9A2 2 0 0 0 7.93 3H4a2 2 0 0 0-2 2v13a2 2 0 0 0 2 2Z";

    private static readonly Thickness InputMargin = new(0, 0, 0, 12);
    private static readonly Thickness InputPadding = new(10, 4, 10, 4);
    private static readonly Thickness CancelMargin  = new(8, 0, 0, 0);
    private static readonly Thickness ContentMargin = new(16, 12, 16, 16);

    /// <summary>名前入力ダイアログを表示する。
    /// OK かつ空白でなければ前後の空白を除いた文字列、それ以外は null を返す</summary>
    public static string? Show(Window owner, string title, string defaultValue = "")
    {
        var dialog = new Window
        {
            Width = DialogWidth, Height = DialogHeight, MinWidth = DialogWidth, MaxWidth = DialogWidth, MinHeight = DialogHeight, MaxHeight = DialogHeight,
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            Background = System.Windows.Media.Brushes.Transparent, AllowsTransparency = true,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Owner = owner, ShowInTaskbar = false,
        };

        WindowCornerHelper.ApplyOnLoaded(dialog);

        var root = new Border { CornerRadius = (CornerRadius)Application.Current.Resources["DialogCornerRadius"], BorderThickness = new Thickness(DialogBorderThickness) };
        root.Effect = (System.Windows.Media.Effects.Effect)Application.Current.Resources["DialogShadow"];
        MainWindow.SetDynamicBrush(root, Border.BackgroundProperty,  "SurfaceBrush");
        MainWindow.SetDynamicBrush(root, Border.BorderBrushProperty, "BorderBrush");

        var titleBar = new Border { Height = (double)Application.Current.Resources["TitleBarHeight"], CornerRadius = (CornerRadius)Application.Current.Resources["DialogTitleBarCornerRadius"] };
        MainWindow.SetDynamicBrush(titleBar, Border.BackgroundProperty, "SidebarBrush");
        titleBar.MouseLeftButtonDown += (_, mouseArgs) => WindowTitleBarHelper.DragMoveOnPress(dialog, mouseArgs);
        var titleText = new TextBlock { Text = title, Style = (Style)Application.Current.Resources["TitleBarTitleText"] };

        var titleIconPath = new Path { Data = Geometry.Parse(TitleIconData), Style = (Style)Application.Current.Resources["TitleBarIconPath"] };
        var titleIconCanvas = new Canvas { Width = TitleIconCanvasSize, Height = TitleIconCanvasSize, Children = { titleIconPath } };
        var titleIcon = new Viewbox { Style = (Style)Application.Current.Resources["TitleBarIconBox"], Child = titleIconCanvas };

        titleBar.Child = new StackPanel
        {
            Orientation       = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin            = (Thickness)Application.Current.Resources["TitleBarContentMargin"],
            Children          = { titleIcon, titleText }
        };

        var inputBox = new TextBox { Text = defaultValue, Margin = InputMargin, Padding = InputPadding };
        inputBox.Style = (Style)Application.Current.Resources["ModernTextBox"];

        var btnRow = new Grid();
        btnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        btnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        btnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var cancelBtn = new Button { Content = "キャンセル", Margin = CancelMargin };
        cancelBtn.Style = (Style)Application.Current.Resources["SecondaryButton"];
        cancelBtn.Click += (_, _) => { dialog.DialogResult = false; dialog.Close(); };
        Grid.SetColumn(cancelBtn, 2);

        var okBtn = new Button { Content = "OK" };
        okBtn.Style = (Style)Application.Current.Resources["PrimaryButton"];
        okBtn.Click += (_, _) => { dialog.DialogResult = true; dialog.Close(); };
        Grid.SetColumn(okBtn, 1);

        inputBox.KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Enter)  { dialog.DialogResult = true;  dialog.Close(); }
            if (e.Key == System.Windows.Input.Key.Escape) { dialog.DialogResult = false; dialog.Close(); }
        };

        btnRow.Children.Add(okBtn); btnRow.Children.Add(cancelBtn);
        var content = new StackPanel { Margin = ContentMargin, Children = { inputBox, btnRow } };
        root.Child = new StackPanel { Children = { titleBar, content } };
        dialog.Content = root;

        dialog.Loaded += (_, _) => { inputBox.SelectAll(); inputBox.Focus(); };
        return dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(inputBox.Text)
            ? inputBox.Text.Trim() : null;
    }
}
