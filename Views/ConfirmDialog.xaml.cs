using System.Windows;
using YTNotifier.Services;

namespace YTNotifier.Views;

public partial class ConfirmDialog : Window
{
    public ConfirmDialog(Window owner, string title, string message,
                         string okLabel = "OK", string cancelLabel = "キャンセル")
    {
        InitializeComponent();
        WindowScaleService.ApplyToNewWindow(this);
        WindowCornerHelper.ApplyOnLoaded(this);
        Owner          = owner;
        TitleText.Text = title;
        MessageText.Text = message;
        OkButton.Content     = okLabel;
        CancelButton.Content = cancelLabel;
    }

    // OK/キャンセルのみの場合（キャンセル不要）
    public static bool? Show(Window owner, string title, string message,
                              string okLabel = "OK", string cancelLabel = "キャンセル",
                              bool showCancel = true)
    {
        var dlg = new ConfirmDialog(owner, title, message, okLabel, cancelLabel);
        dlg.CancelButton.Visibility = showCancel ? Visibility.Visible : Visibility.Collapsed;
        return dlg.ShowDialog();
    }

    private void TitleBar_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs eventArgs)
        => WindowTitleBarHelper.DragMoveOnPress(this, eventArgs);

    private void Ok_Click(object sender, RoutedEventArgs eventArgs)     { DialogResult = true;  Close(); }
    private void Cancel_Click(object sender, RoutedEventArgs eventArgs) { DialogResult = false; Close(); }
}
