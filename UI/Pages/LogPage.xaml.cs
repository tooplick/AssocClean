using System;
using System.Windows;
using System.Windows.Controls;

namespace AssocClean
{
    // 独立日志页面:订阅 LogHub,实时展示扫描/清理/恢复输出
    public partial class LogPage : UserControl
    {
        const string Placeholder = "就绪";

        public LogPage()
        {
            InitializeComponent();
            // 回放页面创建前已产生的日志
            string[] history = LogHub.Snapshot();
            if (history.Length > 0)
            {
                LogText.Text = string.Join("\n", history) + "\n";
                LogText.ScrollToEnd();
            }
            LogHub.Appended += OnLogAppended;
            Unloaded += delegate { LogHub.Appended -= OnLogAppended; };
            UpdateCount();
        }

        void OnLogAppended(string line)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(() => OnLogAppended(line)));
                return;
            }
            if (LogText.Text == Placeholder || LogText.Text.Length == 0) LogText.Text = line + "\n";
            else LogText.Text += line + "\n";
            LogText.ScrollToEnd();
            UpdateCount();
        }

        void UpdateCount()
        {
            int lines = LogText.Text.Length == 0 ? 0 : LogText.Text.Split('\n').Length - 1;
            CountText.Text = lines + " 行";
            StatusLabel.Text = lines == 0 ? "暂无日志" : "共 " + lines + " 行";
        }

        void CopyClick(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(LogText.Text)) return;
            try
            {
                Clipboard.SetText(LogText.Text);
                StatusLabel.Text = "已复制到剪贴板";
            }
            catch { /* 剪贴板被占用时忽略 */ }
        }

        void ClearClick(object sender, RoutedEventArgs e)
        {
            LogText.Text = "";
            LogHub.Clear();
            UpdateCount();
            StatusLabel.Text = "日志已清空";
        }
    }
}
