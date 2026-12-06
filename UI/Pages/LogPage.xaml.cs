using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace AssocClean
{
    public partial class LogPage : UserControl
    {
        public LogPage()
        {
            InitializeComponent();
            Loaded += delegate { RefreshLog(); };
        }

        void RefreshClick(object sender, RoutedEventArgs e) => RefreshLog();

        void RefreshLog()
        {
            string content = LogHub.ReadAll();
            string[] lines = string.IsNullOrEmpty(content)
                ? new string[0]
                : content.Split(new[] { "\r\n", "\n" }, System.StringSplitOptions.RemoveEmptyEntries);
            LogListBox.ItemsSource = lines;
            if (lines.Length > 0)
                LogListBox.ScrollIntoView(lines[lines.Length - 1]);
        }

        async void ClearClick(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(LogHub.ReadAll())) return;
            if (!await UiBox.Confirm("清空日志", "确定要清空本机运行日志吗?此操作无法撤销。")) return;

            if (LogHub.Clear())
                RefreshLog();
            else
                await UiBox.Show("AssocClean", "日志清空失败，请稍后重试。", "确定");
        }

        void OpenClick(object sender, RoutedEventArgs e)
        {
            Directory.CreateDirectory(LogHub.LogDirectoryPath);
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + LogHub.LogDirectoryPath + "\"")
            {
                UseShellExecute = true
            });
        }
    }
}