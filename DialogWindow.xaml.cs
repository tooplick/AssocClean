using System.Windows;

namespace AssocClean
{
    public partial class DialogWindow : Window
    {
        public DialogWindow(string title, string content, string primaryText, string cancelText)
        {
            InitializeComponent();
            TitleText.Text = title;
            ContentText.Text = content;
            PrimaryButton.Content = primaryText;
            if (!string.IsNullOrEmpty(cancelText))
            {
                CancelButton.Content = cancelText;
                CancelButton.Visibility = Visibility.Visible;
            }
        }

        void PrimaryClick(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
        }

        void CancelClick(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        void CloseClick(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }

    internal static class UiBox
    {
        public static Task<bool> Show(string title, string content, string primaryText)
        {
            return Show(title, content, primaryText, "");
        }

        public static Task<bool> Confirm(string title, string content, string primaryText = "确定", string cancelText = "取消")
        {
            return Show(title, content, primaryText, cancelText);
        }

        public static Task<bool> Show(string content)
        {
            return Show("AssocClean", content, "确定", "");
        }

        static Task<bool> Show(string title, string content, string primaryText, string cancelText)
        {
            DialogWindow dialog = new DialogWindow(title, content, primaryText, cancelText)
            {
                Owner = Application.Current?.MainWindow
            };
            return Task.FromResult(dialog.ShowDialog() == true);
        }
    }
}