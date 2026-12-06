using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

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

        void DialogSurfaceLoaded(object sender, RoutedEventArgs e)
        {
            DialogSurface.Opacity = 0;
            var storyboard = new Storyboard();

            var opacityAnimation = new DoubleAnimation
            {
                To = 1,
                Duration = TimeSpan.FromMilliseconds(220),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            Storyboard.SetTarget(opacityAnimation, DialogSurface);
            Storyboard.SetTargetProperty(opacityAnimation, new PropertyPath(UIElement.OpacityProperty));
            storyboard.Children.Add(opacityAnimation);

            var scaleXAnimation = new DoubleAnimation
            {
                To = 1,
                Duration = TimeSpan.FromMilliseconds(220),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            Storyboard.SetTarget(scaleXAnimation, DialogScale);
            Storyboard.SetTargetProperty(scaleXAnimation, new PropertyPath(ScaleTransform.ScaleXProperty));
            storyboard.Children.Add(scaleXAnimation);

            var scaleYAnimation = new DoubleAnimation
            {
                To = 1,
                Duration = TimeSpan.FromMilliseconds(220),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            Storyboard.SetTarget(scaleYAnimation, DialogScale);
            Storyboard.SetTargetProperty(scaleYAnimation, new PropertyPath(ScaleTransform.ScaleYProperty));
            storyboard.Children.Add(scaleYAnimation);
            storyboard.Begin();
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