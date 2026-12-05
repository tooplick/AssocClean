using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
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
                    "log" => new LogPage(),
                    _ => new SettingsPage()
                };
                _pages[key] = page;
            }
            NavHost.Content = page;
        }

        void NavSelectionChanged(object sender, SelectionChangedEventArgs args)
        {
            if (NavList.SelectedItem is ListBoxItem item && item.Tag is string key)
                NavigateTo(key);
        }
    }
}
