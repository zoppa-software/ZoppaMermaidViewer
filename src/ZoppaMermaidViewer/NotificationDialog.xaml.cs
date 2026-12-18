using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace ZoppaMermaidViewer
{
    internal partial class NotificationDialog : Window
    {
        private NotificationDialog(Window owner, string title, string message)
        {
            InitializeComponent();
            Owner = owner;
            Title = title;
            Message.Text = message;
            Loaded += (_, _) => Dismiss.Focus();
        }

        public static void ShowError(Window owner, string title, string message)
        {
            new NotificationDialog(owner, title, message).ShowDialog();
        }

        public static bool ConfirmDiscard(Window owner)
        {
            var dialog = new NotificationDialog(owner, "変更の確認", "保存していないコードや設定の変更を破棄しますか？");
            dialog.Symbol.Text = "\uE7BA";
            dialog.Symbol.Foreground = new SolidColorBrush(Color.FromRgb(176, 93, 0));
            dialog.Discard.Visibility = Visibility.Visible;
            dialog.Dismiss.Content = "キャンセル";
            return dialog.ShowDialog() == true;
        }

        private void AcceptDiscard(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
        }

        private void DragHeader(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                DragMove();
            }
        }
    }
}
