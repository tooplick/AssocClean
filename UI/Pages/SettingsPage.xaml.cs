using System.IO;
using System.Windows;
using System.Windows.Controls;
using Wpf.Ui.Appearance;

namespace AssocClean
{
    public partial class SettingsPage : UserControl
    {
        public SettingsPage()
        {
            InitializeComponent();
            BackupDirText.Text = Engine.BackupRoot();
            BackupBeforeClean.IsChecked = Engine.BackupBeforeClean;
            VersionText.Text = "AssocClean v" + (System.Reflection.Assembly.GetExecutingAssembly()
                .GetName().Version?.ToString(3) ?? "2.0.0");
        }

        void BackupOptionChanged(object sender, RoutedEventArgs e)
        {
            if (!IsLoaded) return;
            Engine.BackupBeforeClean = BackupBeforeClean.IsChecked == true;
        }

        void ThemeChanged(object sender, RoutedEventArgs e)
        {
            if (!IsLoaded) return;
            if (ReferenceEquals(sender, ThemeSystem))
                ApplicationThemeManager.ApplySystemTheme();
            else if (ReferenceEquals(sender, ThemeLight))
                ApplicationThemeManager.Apply(ApplicationTheme.Light);
            else if (ReferenceEquals(sender, ThemeDark))
                ApplicationThemeManager.Apply(ApplicationTheme.Dark);
        }

        void OpenBackupClick(object sender, RoutedEventArgs e)
        {
            string root = Engine.BackupRoot();
            Directory.CreateDirectory(root);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "\"" + root + "\"")
            {
                UseShellExecute = true
            });
        }

        void RepoLinkClick(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Uri.AbsoluteUri)
                {
                    UseShellExecute = true
                });
            }
            catch { }
            e.Handled = true;
        }
    }
}
