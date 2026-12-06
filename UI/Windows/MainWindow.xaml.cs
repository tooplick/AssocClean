using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace AssocClean
{
    public partial class MainWindow : FluentWindow
    {
        readonly Dictionary<string, UserControl> _pages = new Dictionary<string, UserControl>();

        public MainWindow()
        {
            InitializeComponent();
            // 主题跟随系统(浅/深实时切换);强制主题模式(截图/预览)下不接管
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASSOCCLEAN_THEME")))
                SystemThemeWatcher.Watch(this);
            Loaded += delegate
            {
                NavList.SelectedIndex = 0;
                NavigateTo("scan");
            };
        }

        void NavigateTo(string key)
        {
            if (!_pages.TryGetValue(key, out UserControl page))
            {
                page = key switch
                {
                    "scan" => new ScanPage(),
                    "backup" => new BackupPage(),
                    "logs" => new LogPage(),
                    _ => new SettingsPage()
                };
                _pages[key] = page;
            }
            NavHost.Content = page;
            Dispatcher.BeginInvoke(new Action(() => ScrollBarReveal.Attach(this)));

            NavHost.Opacity = 0;
            NavHostTransform.X = 14;
            var storyboard = new Storyboard();

            var opacityAnimation = new DoubleAnimation
            {
                To = 1,
                Duration = TimeSpan.FromMilliseconds(240),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            Storyboard.SetTarget(opacityAnimation, NavHost);
            Storyboard.SetTargetProperty(opacityAnimation, new PropertyPath(UIElement.OpacityProperty));
            storyboard.Children.Add(opacityAnimation);

            var slideAnimation = new DoubleAnimation
            {
                To = 0,
                Duration = TimeSpan.FromMilliseconds(240),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            Storyboard.SetTarget(slideAnimation, NavHostTransform);
            Storyboard.SetTargetProperty(slideAnimation, new PropertyPath(TranslateTransform.XProperty));
            storyboard.Children.Add(slideAnimation);
            storyboard.Begin();
        }

        void NavSelectionChanged(object sender, SelectionChangedEventArgs args)
        {
            if (NavList.SelectedItem is ListBoxItem item && item.Tag is string key)
                NavigateTo(key);
        }
    }
}
