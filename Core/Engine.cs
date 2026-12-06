// Engine.cs — AssocClean 扫描与清理引擎
// 扫描 Windows 文件关联与右键菜单中指向"已不存在程序"的残留注册表项,
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace AssocClean
{
    public static class Engine
    {
        public const string FileExtsSubKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\FileExts";

        public static string BackupRoot()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AssocClean", "Backups");
        }

        // 清理前是否备份:默认开启,可在设置页关闭
        public static bool BackupBeforeClean
        {
            get
            {
                try
                {
                    using RegistryKey k = Registry.CurrentUser.OpenSubKey("Software\\AssocClean");
                    object v = k == null ? null : k.GetValue("BackupBeforeClean");
                    return v == null || Convert.ToInt32(v) != 0;
                }
                catch { return true; }
            }
            set
            {
                try
                {
                    using RegistryKey k = Registry.CurrentUser.CreateSubKey("Software\\AssocClean");
                    if (k != null) k.SetValue("BackupBeforeClean", value ? 1 : 0, RegistryValueKind.DWord);
                }
                catch { }
            }
        }

        public static bool IsAdmin()
        {
            try { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); }
            catch { return false; }
        }

        static RegistryKey OpenBaseKey(string hive, RegistryView view)
        {
            return hive == "HKLM"
                ? RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view)
                : RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, view);
        }

        static RegistryKey OpenSub(string hive, RegistryView view, string path)
        {
            using RegistryKey b = OpenBaseKey(hive, view);
            return b.OpenSubKey(path);
        }

        static List<Root> Roots()
        {
            List<Root> list = new List<Root>
            {
                new Root { Hive = "HKLM", View = RegistryView.Default, SubBase = "Software\\Classes", Display = "HKLM\\Software\\Classes" },
                new Root { Hive = "HKCU", View = RegistryView.Default, SubBase = "Software\\Classes", Display = "HKCU\\Software\\Classes" }
            };
            if (Environment.Is64BitOperatingSystem)
            {
                using RegistryKey k = OpenSub("HKLM", RegistryView.Registry32, "Software\\Classes");
                if (k != null)
                    list.Add(new Root { Hive = "HKLM", View = RegistryView.Registry32, SubBase = "Software\\Classes", Display = "HKLM\\Software\\Classes (32-bit)" });
            }
            return list;
        }

        // 缓存键:同一 ProgID 在不同根/视图下必须分开判断
        static string RootKey(Root root, string pid)
        {
            return root.Hive + "\u001F" + (int)root.View + "\u001F" + pid;
        }

        // ProgID → 最终版本(跟随 CurVer),只在指定根/视图内查找
        static string FollowCurVer(Root root, string pid)
        {
            string cur = pid;
            for (int hop = 0; hop < 3; hop++)
            {
                string newer = null;
                using (RegistryKey k = OpenSub(root.Hive, root.View, root.SubBase + "\\" + cur))
                {
                    if (k == null) break; // 键不存在,停止跟随
                    using RegistryKey cvk = k.OpenSubKey("CurVer");
                    if (cvk != null)
                    {
                        string v = cvk.GetValue(null) as string;
                        if (!string.IsNullOrEmpty(v)) newer = v;
                    }
                }
                if (string.IsNullOrEmpty(newer) || string.Equals(newer, cur, StringComparison.OrdinalIgnoreCase)) break;
                cur = newer;
            }
            return cur;
        }

        // 查 ProgID 的 shell\open\command(含 Applications\ 回退),只在指定根/视图内查找
        static string GetOpenCommand(Root root, string pid)
        {
            string path = root.SubBase + "\\" + pid;
            RegistryKey k = OpenSub(root.Hive, root.View, path);
            if (k == null)
            {
                path = root.SubBase + "\\Applications\\" + pid;
                k = OpenSub(root.Hive, root.View, path);
            }
            if (k == null) return null;
            using (k)
            using (RegistryKey ck = k.OpenSubKey("shell\\open\\command"))
            {
                if (ck != null)
                {
                    object o = ck.GetValue(null);
                    if (o != null) return o as string;
                }
            }
            return null;
        }

        static Verdict Resolve(Root root, string pid, Dictionary<string, Verdict> cache)
        {
            string key = RootKey(root, pid);
            if (cache.TryGetValue(key, out Verdict cached)) return cached;
            string final = FollowCurVer(root, pid);
            string cmd = GetOpenCommand(root, final);
            Verdict v = cmd == null ? Cmd.Skip() : Cmd.Analyze(cmd);
            cache[key] = v;
            return v;
        }

        static bool IsProtectedSystemProgId(Root root, string pid)
        {
            if (root.Hive != "HKLM" || string.IsNullOrEmpty(pid)) return false;
            if (pid.StartsWith("Windows.", StringComparison.OrdinalIgnoreCase)) return true;

            switch (pid.ToLowerInvariant())
            {
                case "batfile":
                case "cmdfile":
                case "comfile":
                case "exefile":
                case "dllfile":
                case "drvfile":
                case "ocxfile":
                case "cplfile":
                case "regfile":
                case "inffile":
                case "txtfile":
                case "vbsfile":
                case "vbefile":
                case "jsfile":
                case "jsefile":
                case "wsffile":
                case "wshfile":
                case "scriptletfile":
                case "zapfile":
                case "shcmdfile":
                case "shell.cdburn":
                case "directory":
                case "folder":
                case "drive":
                case "unknown":
                    return true;
                default:
                    return false;
            }
        }

        static CleanItem NewItem(OpType op, string hive, RegistryView view, string subKey, string valueName,
            string display, string target, string kind, string status)
        {
            return new CleanItem
            {
                Op = op, Hive = hive, View = view, SubKey = subKey, ValueName = valueName,
                Display = display, Target = target, Kind = kind, Status = status
            };
        }

        public static List<CleanItem> Scan(Action<string> progress)
        {
            List<CleanItem> items = new List<CleanItem>();
            Dictionary<string, Verdict> cache = new Dictionary<string, Verdict>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> staleProgIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<Root> roots = Roots();

            // ---- 1. 扩展名引用(HKLM / HKCU / WOW64) ----
            foreach (Root root in roots)
            {
                string[] exts;
                using (RegistryKey rk = OpenSub(root.Hive, root.View, root.SubBase))
                {
                    if (rk == null) continue;
                    try { exts = rk.GetSubKeyNames(); }
                    catch { continue; }
                }
                int n = 0;
                foreach (string ext in exts)
                {
                    if (!ext.StartsWith(".") || ext.Length > 33) continue;
                    n++;
                    if (n % 300 == 0 && progress != null) progress("扫描扩展名: " + root.Display + "  (" + n + ")");
                    RegistryKey ek = null;
                    try { ek = OpenSub(root.Hive, root.View, root.SubBase + "\\" + ext); }
                    catch { }
                    if (ek == null) continue;
                    using (ek)
                    {
                        try
                        {
                            object def = ek.GetValue(null);
                            string pid = def as string;
                            if (!string.IsNullOrEmpty(pid))
                                AddRefItem(root, ext, pid, false, items, cache, staleProgIds);
                            using RegistryKey ow = ek.OpenSubKey("OpenWithProgids");
                            if (ow != null)
                                foreach (string v in ow.GetValueNames())
                                    AddRefItem(root, ext, v, true, items, cache, staleProgIds);
                        }
                        catch { }
                    }
                }
            }

            // ---- 2. 用户级 FileExts(UserChoice / OpenWithProgids) ----
            using (RegistryKey feRoot = OpenSub("HKCU", RegistryView.Default, FileExtsSubKey))
            {
                if (feRoot != null)
                {
                    string[] exts;
                    try { exts = feRoot.GetSubKeyNames(); }
                    catch { exts = new string[0]; }
                    foreach (string ext in exts)
                    {
                        if (!ext.StartsWith(".")) continue;
                        using RegistryKey ek = feRoot.OpenSubKey(ext);
                        if (ek == null) continue;
                        using (RegistryKey uc = ek.OpenSubKey("UserChoice"))
                        {
                            string pid = uc == null ? null : uc.GetValue("ProgId") as string;
                            if (!string.IsNullOrEmpty(pid)) AddFileExtsItem(ext, pid, true, items, cache, staleProgIds);
                        }
                        using (RegistryKey ow = ek.OpenSubKey("OpenWithProgids"))
                        {
                            if (ow != null)
                                foreach (string vn in ow.GetValueNames())
                                    AddFileExtsItem(ext, vn, false, items, cache, staleProgIds);
                        }
                    }
                }
            }

            // ---- 3. 孤儿 ProgID 键(宿主键本身) ----
            foreach (string staleKey in staleProgIds)
            {
                string[] parts = staleKey.Split('\u001F');
                if (parts.Length != 3) continue;
                string hive = parts[0];
                RegistryView view = (RegistryView)int.Parse(parts[1]);
                string pid = parts[2];
                Root root = roots.FirstOrDefault(r => r.Hive == hive && r.View == view);
                if (root == null) continue;

                RegistryKey k = null;
                try { k = OpenSub(root.Hive, root.View, root.SubBase + "\\" + pid); }
                catch { }
                if (k == null) continue;
                k.Dispose();
                items.Add(NewItem(OpType.DeleteProgIdKey, root.Hive, root.View, root.SubBase + "\\" + pid, null,
                    pid, "<失效关联的宿主键>", "ProgID", "可清理"));
            }

            HashSet<string> deleteMarked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (CleanItem it in items)
                if (it.Op == OpType.DeleteProgIdKey)
                    deleteMarked.Add(it.Hive + "\u001F" + (int)it.View + "\u001F" + it.SubKey);

            // ---- 4. 右键菜单动词 ----
            foreach (Root root in roots)
            {
                string[] pids;
                using (RegistryKey rk = OpenSub(root.Hive, root.View, root.SubBase))
                {
                    if (rk == null) continue;
                    try { pids = rk.GetSubKeyNames(); }
                    catch { continue; }
                }
                int n = 0;
                foreach (string pid in pids)
                {
                    if (pid.StartsWith(".") || pid.IndexOf('{') >= 0) continue;
                    n++;
                    if (n % 300 == 0 && progress != null) progress("扫描右键菜单: " + root.Display + "  (" + n + ")");
                    if (deleteMarked.Contains(root.Hive + "\u001F" + (int)root.View + "\u001F" + root.SubBase + "\\" + pid)) continue;
                    ScanVerbsUnder(root, root.SubBase + "\\" + pid + "\\shell", pid, items);
                    if (string.Equals(pid, "Directory", StringComparison.OrdinalIgnoreCase))
                        ScanVerbsUnder(root, root.SubBase + "\\" + pid + "\\Background\\shell", pid, items);
                }
            }

            // ---- 去重 ----
            List<CleanItem> uniq = new List<CleanItem>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (CleanItem it in items)
            {
                string key = (int)it.Op + "\u001F" + it.Hive + "\u001F" + (int)it.View + "\u001F" + it.SubKey + "\u001F" + (it.ValueName ?? "");
                if (seen.Add(key)) uniq.Add(it);
            }
            return uniq;
        }

        static void AddRefItem(Root root, string ext, string pid, bool fromOwp,
            List<CleanItem> items, Dictionary<string, Verdict> cache, HashSet<string> staleProgIds)
        {
            if (IsProtectedSystemProgId(root, pid)) return;
            Verdict v;
            try { v = Resolve(root, pid, cache); }
            catch { return; }
            if (v.Status != "missing" && v.Status != "suspect") return;
            string status = v.Status == "missing" ? "可清理" : "需确认";
            if (v.Status == "missing") staleProgIds.Add(RootKey(root, pid));
            if (fromOwp)
                items.Add(NewItem(OpType.RemoveOWPValue, root.Hive, root.View,
                    root.SubBase + "\\" + ext + "\\OpenWithProgids", pid, ext, v.Target, "关联", status));
            else
                items.Add(NewItem(OpType.ClearDefault, root.Hive, root.View,
                    root.SubBase + "\\" + ext, null, ext, v.Target, "关联", status));
        }

        static void AddFileExtsItem(string ext, string pid, bool fromUserChoice,
            List<CleanItem> items, Dictionary<string, Verdict> cache, HashSet<string> staleProgIds)
        {
            Root root = new Root { Hive = "HKCU", View = RegistryView.Default, SubBase = "Software\\Classes" };
            Verdict v;
            try { v = Resolve(root, pid, cache); }
            catch { return; }
            if (v.Status != "missing" && v.Status != "suspect") return;
            string status = v.Status == "missing" ? "可清理" : "需确认";
            if (v.Status == "missing") staleProgIds.Add(RootKey(root, pid));
            if (fromUserChoice)
                items.Add(NewItem(OpType.DeleteUserChoice, "HKCU", RegistryView.Default,
                    FileExtsSubKey + "\\" + ext + "\\UserChoice", null, ext, v.Target, "关联", status));
            else
                items.Add(NewItem(OpType.RemoveOWPValue, "HKCU", RegistryView.Default,
                    FileExtsSubKey + "\\" + ext + "\\OpenWithProgids", pid, ext, v.Target, "关联", status));
        }

        static void ScanVerbsUnder(Root root, string shellPath, string pid, List<CleanItem> items)
        {
            if (IsProtectedSystemProgId(root, pid)) return;
            RegistryKey sh = null;
            try { sh = OpenSub(root.Hive, root.View, shellPath); }
            catch { }
            if (sh == null) return;
            using (sh)
            {
                string[] verbs;
                try { verbs = sh.GetSubKeyNames(); }
                catch { return; }
                foreach (string verb in verbs)
                {
                    if (verb.Equals("shellex", StringComparison.OrdinalIgnoreCase)) continue;
                    RegistryKey ck = null;
                    try { ck = sh.OpenSubKey(verb + "\\command"); }
                    catch { }
                    if (ck == null) continue;
                    using (ck)
                    {
                        object o = ck.GetValue(null);
                        string cmd = o as string;
                        if (string.IsNullOrEmpty(cmd)) continue;
                        Verdict v = Cmd.Analyze(cmd);
                        string status = v.Status == "missing" ? "可清理" : (v.Status == "suspect" ? "需确认" : null);
                        if (status == null) continue;
                        items.Add(NewItem(OpType.DeleteVerbKey, root.Hive, root.View,
                            shellPath + "\\" + verb, null, pid + " \u200b " + verb, v.Target, "右键菜单", status));
                    }
                }
            }
        }

        // ---------- 清理(备份 + 应用) ----------

        public static void RunClean(List<CleanItem> items, string backupDir, List<string> log)
        {
            RunClean(items, backupDir, log, BackupBeforeClean);
        }

        public static void RunClean(List<CleanItem> items, string backupDir, List<string> log, bool backup)
        {
            if (!backup)
            {
                // 不备份:直接清理,不创建备份目录
                foreach (CleanItem it in items) ApplyItem(it, log);
                return;
            }

            try
            {
                Directory.CreateDirectory(backupDir);
            }
            catch (Exception ex)
            {
                log.Add("Clean STOPPED (cannot create backup directory): " + backupDir + " :: " + ex.Message);
                foreach (CleanItem it in items)
                    log.Add("Clean SKIPPED (backup directory unavailable): " + it.Describe());
                return;
            }

            Dictionary<string, bool> backups = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (CleanItem it in items)
            {
                string keyPath = BackupKeyFor(it);
                string backupId = BackupIdFor(it, keyPath);
                if (backups.ContainsKey(backupId)) continue;

                string file = Path.Combine(backupDir, Sanitize(keyPath) + ViewFileSuffix(it.View) + ".reg");
                backups[backupId] = RegExport(keyPath, it.View, file, log);
            }

            foreach (CleanItem it in items)
            {
                string keyPath = BackupKeyFor(it);
                string backupId = BackupIdFor(it, keyPath);
                if (backups.TryGetValue(backupId, out bool backedUp) && backedUp)
                    ApplyItem(it, log);
                else
                    log.Add("Clean SKIPPED (backup failed): " + it.Describe());
            }
        }

        static string BackupKeyFor(CleanItem it)
        {
            string sub = it.SubKey;
            string suffix = it.Op switch
            {
                OpType.RemoveOWPValue => "\\OpenWithProgids",
                OpType.DeleteUserChoice => "\\UserChoice",
                _ => null
            };
            if (suffix != null && sub.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                sub = sub.Substring(0, sub.Length - suffix.Length);
            return it.Hive + "\\" + sub;
        }

        static string BackupIdFor(CleanItem it, string keyPath)
        {
            return it.Hive + "\u001F" + (int)it.View + "\u001F" + keyPath;
        }

        static string ViewFileSuffix(RegistryView view)
        {
            if (view == RegistryView.Registry32) return "__reg32";
            if (view == RegistryView.Registry64) return "__reg64";
            return Environment.Is64BitOperatingSystem ? "__reg64" : "__default";
        }

        static string RegViewSwitch(RegistryView view)
        {
            if (view == RegistryView.Registry32) return "/reg:32";
            if (view == RegistryView.Registry64) return "/reg:64";
            return Environment.Is64BitOperatingSystem ? "/reg:64" : null;
        }

        static RegistryView ImportView(string file)
        {
            string name = Path.GetFileNameWithoutExtension(file);
            if (name.EndsWith("__reg32", StringComparison.OrdinalIgnoreCase)
                || name.IndexOf("_WOW6432Node_", StringComparison.OrdinalIgnoreCase) >= 0)
                return RegistryView.Registry32;
            if (name.EndsWith("__reg64", StringComparison.OrdinalIgnoreCase))
                return RegistryView.Registry64;
            return RegistryView.Default;
        }

        static Encoding RegOutputEncoding()
        {
            try
            {
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                return Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
            }
            catch
            {
                return Encoding.UTF8;
            }
        }

        static string ViewLogSuffix(RegistryView view)
        {
            if (view == RegistryView.Registry32) return " (32-bit)";
            if (view == RegistryView.Registry64) return " (64-bit)";
            return "";
        }

        public static bool RegExport(string keyPath, RegistryView view, string file, List<string> log)
        {
            try
            {
                // 不预先删除旧文件,导出失败时保留原有备份;成功时 /y 覆盖
                string viewSwitch = RegViewSwitch(view);
                string args = "export \"" + keyPath + "\" \"" + file + "\" /y";
                if (!string.IsNullOrEmpty(viewSwitch)) args += " " + viewSwitch;
                ProcessStartInfo psi = new ProcessStartInfo("reg.exe", args)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (Process p = Process.Start(psi))
                {
                    p.StandardOutput.ReadToEnd();
                    p.StandardError.ReadToEnd();
                    if (!p.WaitForExit(15000))
                    {
                        log.Add("Backup FAILED (operation timed out): " + keyPath + ViewLogSuffix(view));
                        return false;
                    }
                    if (p.ExitCode == 0)
                    {
                        log.Add("Backup OK: " + keyPath + ViewLogSuffix(view));
                        return true;
                    }
                    log.Add("Backup FAILED (registry key may not exist): " + keyPath + ViewLogSuffix(view));
                    return false;
                }
            }
            catch (Exception ex)
            {
                log.Add("Backup FAILED: " + keyPath + ViewLogSuffix(view) + " :: " + ex.Message);
                return false;
            }
        }

        public static void RegImport(string file, List<string> log)
        {
            try
            {
                RegistryView view = ImportView(file);
                string viewSwitch = RegViewSwitch(view);
                string args = "import \"" + file + "\"";
                if (!string.IsNullOrEmpty(viewSwitch)) args += " " + viewSwitch;
                ProcessStartInfo psi = new ProcessStartInfo("reg.exe", args)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = RegOutputEncoding(),
                    StandardErrorEncoding = RegOutputEncoding()
                };
                using (Process p = Process.Start(psi))
                {
                    Task<string> errorTask = p.StandardError.ReadToEndAsync();
                    Task<string> outputTask = p.StandardOutput.ReadToEndAsync();
                    if (!p.WaitForExit(15000))
                    {
                        try { p.Kill(true); } catch { }
                        log.Add("Restore FAILED: " + Path.GetFileName(file) + " :: 操作超时 (15 秒)");
                        return;
                    }
                    Task.WaitAll(errorTask, outputTask);
                    string error = errorTask.Result.Trim();
                    string output = outputTask.Result.Trim();
                    if (p.ExitCode == 0)
                        log.Add("Restore OK: " + Path.GetFileName(file));
                    else
                    {
                        string detail = string.IsNullOrEmpty(error) ? output : error;
                        if (string.IsNullOrEmpty(detail)) detail = "reg.exe exit code " + p.ExitCode;
                        log.Add("Restore FAILED: " + Path.GetFileName(file) +
                            " [exit " + p.ExitCode + "] :: " + detail);
                    }
                }
            }
            catch (Exception ex) { log.Add("Restore FAILED: " + file + " :: " + ex.Message); }
        }

        static void ApplyItem(CleanItem it, List<string> log)
        {
            try
            {
                using RegistryKey b = OpenBaseKey(it.Hive, it.View);
                if (it.Op == OpType.ClearDefault)
                {
                    // 只删除默认值,不重建键:CreateSubKey 会把已不存在的键重新创建出来
                    using RegistryKey k = b.OpenSubKey(it.SubKey, true);
                    if (k == null)
                    {
                        log.Add("Clean SKIPPED (target no longer exists): " + it.Describe());
                        return;
                    }
                    k.DeleteValue(null, false);
                }
                else if (it.Op == OpType.RemoveOWPValue)
                {
                    using RegistryKey k = b.OpenSubKey(it.SubKey, true);
                    if (k != null && it.ValueName != null) k.DeleteValue(it.ValueName, false);
                }
                else
                {
                    b.DeleteSubKeyTree(it.SubKey, false);
                }
                log.Add("Clean OK: " + it.Describe());
            }
            catch (Exception ex)
            {
                log.Add("Clean FAILED: " + it.Describe() + " :: " + ex.Message);
            }
        }

        static string Sanitize(string s)
        {
            char[] bad = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder();
            foreach (char ch in s)
                sb.Append(Array.IndexOf(bad, ch) >= 0 ? '_' : ch);
            string r = sb.ToString();
            if (r.Length > 150) r = r.Substring(0, 150);
            return r;
        }

        // ---------- 无界面模式 ----------

        public static void AutoClean(string itemsFile)
        {
            List<string> log = new List<string>();
            string backupDir = null;
            List<CleanItem> items = new List<CleanItem>();
            try
            {
                foreach (string line in File.ReadAllLines(itemsFile, Encoding.UTF8))
                {
                    if (line.StartsWith("BACKUP=", StringComparison.Ordinal)) { backupDir = line.Substring(7); continue; }
                    if (line.StartsWith("ASSOCCLEAN", StringComparison.Ordinal)) continue;
                    CleanItem it = CleanItem.Deserialize(line);
                    if (it != null) items.Add(it);
                }
            }
            catch (Exception ex) { log.Add("Read clean list FAILED: " + ex.Message); }
            // 有 BACKUP= 行才备份;没有则直接清理(调用方已选择不备份)
            RunClean(items, backupDir, log, backupDir != null);
            WriteResult(itemsFile, log);
        }

        public static void AutoRestore(string listFile)
        {
            List<string> log = new List<string>();
            try
            {
                foreach (string file in File.ReadAllLines(listFile, Encoding.UTF8))
                {
                    string f = file.Trim();
                    if (f.Length == 0 || f.StartsWith("ASSOCCLEAN")) continue;
                    RegImport(f, log);
                }
            }
            catch (Exception ex) { log.Add("Read restore list FAILED: " + ex.Message); }
            WriteResult(listFile, log);
        }

        static void WriteResult(string baseFile, List<string> log)
        {
            try
            {
                List<string> outLines = new List<string> { "ASSOCCLEAN-RESULT-V1" };
                outLines.AddRange(log);
                File.WriteAllLines(baseFile + ".result", outLines.ToArray(), Encoding.UTF8);
            }
            catch { }
        }

        public static string BuildReport(List<CleanItem> items)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("AssocClean 扫描报告  " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("================================================");
            List<CleanItem> cleanable = items.Where(i => i.Status == "可清理").ToList();
            List<CleanItem> suspect = items.Where(i => i.Status == "需确认").ToList();
            sb.AppendLine("可清理: " + cleanable.Count + " 项;  需确认: " + suspect.Count + " 项");
            sb.AppendLine();
            sb.AppendLine("---------------- 可清理 ----------------");
            foreach (CleanItem it in cleanable)
                sb.AppendLine("[" + it.Kind + "] " + it.Display + "\r\n    目标: " + it.Target + "\r\n    操作: " + it.Describe());
            sb.AppendLine("---------------- 需确认 ----------------");
            foreach (CleanItem it in suspect)
                sb.AppendLine("[" + it.Kind + "] " + it.Display + "\r\n    目标: " + it.Target + "\r\n    操作: " + it.Describe());
            return sb.ToString();
        }

        public static void ScanToFile(string outFile)
        {
            List<CleanItem> items = Scan(null);
            File.WriteAllText(outFile, BuildReport(items), Encoding.UTF8);
        }
    }
}
