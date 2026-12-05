using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace AssocClean
{
    public class ItemVm : INotifyPropertyChanged
    {
        public CleanItem Item { get; set; }

        bool _isChecked;
        public bool IsChecked
        {
            get { return _isChecked; }
            set { _isChecked = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked))); }
        }

        public string Status => Item.Status;
        public string Kind => Item.Kind;
        public string Display => Item.Display;
        public string Target => Item.Target;
        public string Location => Item.Hive + "\\" + Item.SubKey +
            (Item.View == Microsoft.Win32.RegistryView.Registry32 ? "  (32位)" : "") +
            (string.IsNullOrEmpty(Item.ValueName) ? "" : "  [值: " + Item.ValueName + "]");

        public event PropertyChangedEventHandler PropertyChanged;
    }

    public partial class ScanPage : UserControl
    {
        readonly ObservableCollection<ItemVm> _all = new ObservableCollection<ItemVm>();
        readonly List<ItemVm> _cached = new List<ItemVm>();
        bool _busy;

        public ScanPage()
        {
            InitializeComponent();
            List.ItemsSource = _all;
            Loaded += delegate { RunScan(); };
        }

        void SetBusy(bool busy)
        {
            _busy = busy;
            ScanBtn.IsEnabled = !busy;
            AllBtn.IsEnabled = !busy;
            NoneBtn.IsEnabled = !busy;
            ReportBtn.IsEnabled = !busy;
            CleanBtn.IsEnabled = !busy;
            BusyBar.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        }

        public void AppendLogLines(List<string> lines)
        {
            LogHub.AppendLines(lines);
        }

        System.Threading.Tasks.Task<bool> ShowBox(string title, string content, string ok)
        {
            return UiBox.Show(title, content, ok);
        }

        // ---------- 扫描 ----------

        async void RunScan()
        {
            if (_busy) return;
            SetBusy(true);
            StatusLabel.Text = "正在扫描…";
            _all.Clear();
            _cached.Clear();
            try
            {
                List<CleanItem> result = await Task.Run(() =>
                    Engine.Scan(msg => Dispatcher.Invoke(() => StatusLabel.Text = msg)));
                foreach (CleanItem it in result.OrderBy(i => i.Status != "可清理").ThenBy(i => i.Kind).ThenBy(i => i.Display))
                    _cached.Add(new ItemVm { Item = it, IsChecked = it.Status == "可清理" });
                int c = result.Count(i => i.Status == "可清理");
                int s = result.Count(i => i.Status == "需确认");
                ApplyFilter();
                StatusLabel.Text = "扫描完成:可清理 " + c + " 项,需确认 " + s + " 项";
            }
            catch (Exception ex)
            {
                StatusLabel.Text = "扫描失败: " + ex.Message;
            }
            SetBusy(false);
        }

        // 按"仅显示可清理"开关,从完整缓存重建可见列表
        void ApplyFilter()
        {
            _all.Clear();
            foreach (ItemVm vm in _cached)
            {
                if (OnlyCleanToggle.IsChecked == true && vm.Status != "可清理") continue;
                _all.Add(vm);
            }
        }

        void ScanClick(object sender, RoutedEventArgs e) => RunScan();

        void OnlyToggleChanged(object sender, RoutedEventArgs e) => ApplyFilter();

        void AllClick(object sender, RoutedEventArgs e) { foreach (ItemVm vm in _all) vm.IsChecked = true; }
        void NoneClick(object sender, RoutedEventArgs e) { foreach (ItemVm vm in _all) vm.IsChecked = false; }

        // ---------- 详情条 ----------

        void ListSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (List.SelectedItem is ItemVm vm)
            {
                DetailLine1.Text = vm.Display + "  ·  " + vm.Kind + "  ·  " + vm.Status +
                    (string.IsNullOrEmpty(vm.Target) ? "" : "  ·  " + vm.Target);
                DetailLine2.Text = vm.Item.Describe();
            }
            else
            {
                DetailLine1.Text = "选择列表中的条目查看详情";
                DetailLine2.Text = "";
            }
        }

        // ---------- 清理 ----------

        async void CleanClick(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            List<CleanItem> sel = _all.Where(v => v.IsChecked).Select(v => v.Item).ToList();
            if (sel.Count == 0)
            {
                await ShowBox("AssocClean", "请先勾选要清理的条目。", "确定");
                return;
            }
            bool backup = Engine.BackupBeforeClean;
            string backupDir = backup
                ? Path.Combine(Engine.BackupRoot(), DateTime.Now.ToString("yyyyMMdd-HHmmss"))
                : null;
            int c = sel.Count(i => i.Status == "可清理");
            int s = sel.Count(i => i.Status == "需确认");
            string summary = "即将清理 " + sel.Count + " 项(可清理 " + c + ",需确认 " + s + ")\n" +
                (backup
                    ? "备份目录: " + backupDir + "\n\n确定继续吗?清理后可在 [备份恢复] 页还原。"
                    : "未开启备份:清理后无法还原。\n\n确定继续吗?");
            if (!await UiBox.Confirm("确认清理", summary, "清理", "取消")) return;

            SetBusy(true);
            StatusLabel.Text = "正在清理…(HKLM 项会弹出 UAC 提权)";
            List<string> log = await Task.Run(() => DoClean(sel, backupDir));
            LogHub.AppendLines(log);
            // 仅在备份目录确实由 RunClean 创建成功时才写日志文件
            if (backup && Directory.Exists(backupDir))
            {
                try
                {
                    File.WriteAllLines(Path.Combine(backupDir, "clean-log.txt"), log.ToArray(), Encoding.UTF8);
                }
                catch { }
            }
            int ok = log.Count(l => l.StartsWith("清理OK"));
            int fail = log.Count(l => l.StartsWith("清理FAIL"));
            SetBusy(false);
            await ShowBox("AssocClean",
                "清理完成:成功 " + ok + " 项,失败 " + fail + " 项。" +
                (backup ? "\n日志: " + Path.Combine(backupDir, "clean-log.txt") : ""),
                "确定");
            RunScan();
        }

        List<string> DoClean(List<CleanItem> sel, string backupDir)
        {
            List<string> log = new List<string>();
            try
            {
                bool backup = !string.IsNullOrEmpty(backupDir);
                bool admin = Engine.IsAdmin();
                List<CleanItem> hkcu = sel.Where(i => i.Hive == "HKCU").ToList();
                List<CleanItem> hklm = sel.Where(i => i.Hive == "HKLM").ToList();
                if (admin)
                {
                    Engine.RunClean(sel, backupDir, log, backup);
                }
                else
                {
                    if (hkcu.Count > 0) Engine.RunClean(hkcu, backupDir, log, backup);
                    if (hklm.Count > 0)
                        UiFlow.CleanElevated(hklm, backupDir, log);
                }
            }
            catch (Exception ex)
            {
                log.Add("清理过程异常: " + ex.Message);
            }
            return log;
        }

        // ---------- 导出 ----------

        async void ExportClick(object sender, RoutedEventArgs e)
        {
            if (_all.Count == 0)
            {
                await ShowBox("AssocClean", "请先扫描。", "确定");
                return;
            }
            Microsoft.Win32.SaveFileDialog dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "导出扫描报告",
                Filter = "文本文件 (*.txt)|*.txt",
                FileName = "AssocClean-report-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt"
            };
            if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
            try
            {
                File.WriteAllText(dlg.FileName,
                    Engine.BuildReport(_all.Select(v => v.Item).ToList()), Encoding.UTF8);
                await ShowBox("AssocClean", "已导出: " + dlg.FileName, "确定");
            }
            catch (Exception ex)
            {
                await ShowBox("AssocClean", "导出失败: " + ex.Message, "确定");
            }
        }
    }
}
