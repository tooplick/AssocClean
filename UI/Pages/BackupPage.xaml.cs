using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace AssocClean
{
    public class BackupVm
    {
        public string Display { get; set; }
        public int FileCount { get; set; }
        public string Path { get; set; }
    }

    public partial class BackupPage : UserControl
    {
        public BackupPage()
        {
            InitializeComponent();
            Loaded += delegate { Refresh(); };
        }

        void Refresh()
        {
            List.Items.Clear();
            string root = Engine.BackupRoot();
            if (!Directory.Exists(root)) return;

            string[] dirs;
            try
            {
                dirs = Directory.GetDirectories(root);
            }
            catch
            {
                return;
            }

            foreach (string dir in dirs.OrderByDescending(d => d))
            {
                string name = Path.GetFileName(dir);
                // 目录名为 yyyyMMdd-HHmmss,显示为 yyyy-MM-dd HH:mm:ss
                string display = name;
                if (DateTime.TryParseExact(name, "yyyyMMdd-HHmmss",
                    null, System.Globalization.DateTimeStyles.None, out DateTime t))
                    display = t.ToString("yyyy-MM-dd HH:mm:ss");

                int count = 0;
                try { count = Directory.GetFiles(dir, "*.reg").Length; }
                catch { /* 单个目录不可读时计 0,不影响其他条目 */ }

                List.Items.Add(new BackupVm { Display = display, FileCount = count, Path = dir });
            }
        }

        void RefreshClick(object sender, RoutedEventArgs e) => Refresh();

        void OpenClick(object sender, RoutedEventArgs e)
        {
            string root = Engine.BackupRoot();
            Directory.CreateDirectory(root);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "\"" + root + "\"")
            {
                UseShellExecute = true
            });
        }

        void ListSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            bool has = List.SelectedItem is BackupVm;
            RestoreBtn.IsEnabled = has;
            DeleteBtn.IsEnabled = has;
        }

        async void RestoreClick(object sender, RoutedEventArgs e)
        {
            if (List.SelectedItem is not BackupVm vm) return;
            string[] regs;
            try
            {
                regs = Directory.GetFiles(vm.Path, "*.reg");
            }
            catch (Exception ex)
            {
                await UiBox.Show("无法读取备份目录: " + ex.Message);
                return;
            }
            if (regs.Length == 0)
            {
                await UiBox.Show("该备份组内没有 .reg 文件。");
                return;
            }
            if (!await UiBox.Confirm("确认还原",
                "将导入 " + vm.Display + " 的全部 " + regs.Length + " 个 .reg 备份,覆盖当前注册表值。\n确定继续吗?",
                "还原", "取消")) return;

            RestoreBtn.IsEnabled = false;
            List<string> log = UiFlow.RestoreRegFiles(regs, out _);
            RestoreBtn.IsEnabled = true;
            LogHub.AppendLines(log);
        }

        async void DeleteClick(object sender, RoutedEventArgs e)
        {
            if (List.SelectedItem is not BackupVm vm) return;
            if (!await UiBox.Confirm("确认删除",
                "删除备份组 " + vm.Display + "?删除后将无法从该备份恢复。",
                "删除", "取消")) return;
            try
            {
                Directory.Delete(vm.Path, true);
            }
            catch (Exception ex)
            {
                await UiBox.Show("删除失败: " + ex.Message);
            }
            Refresh();
        }
    }

}
