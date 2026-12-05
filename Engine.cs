// Engine.cs — AssocClean 扫描与清理引擎
// 扫描 Windows 文件关联与右键菜单中指向"已不存在程序"的残留注册表项,
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace AssocClean
{
    public enum OpType { ClearDefault = 0, RemoveOWPValue = 1, DeleteUserChoice = 2, DeleteProgIdKey = 3, DeleteVerbKey = 4 }

    public class CleanItem
    {
        public OpType Op;
        public string Hive;        // HKLM / HKCU
        public RegistryView View;   // Default / Registry32
        public string SubKey;      // 含 Software\Classes 前缀的完整子键路径
        public string ValueName;   // 值操作时的值名
        public string Display;     // 扩展名或 ProgID
        public string Target;      // 失效目标路径
        public string Kind;        // 关联 / 右键菜单 / ProgID
        public string Status;      // 可清理 / 需确认

        public string Describe()
        {
            string opName = Op switch
            {
                OpType.ClearDefault => "清除扩展名默认值",
                OpType.RemoveOWPValue => "移除 OpenWithProgids 引用",
                OpType.DeleteUserChoice => "删除 UserChoice",
                OpType.DeleteProgIdKey => "删除孤儿 ProgID 键",
                _ => "删除失效右键菜单动词"
            };
            string view = View == RegistryView.Registry32 ? "(32)" : "";
            string loc = Hive + view + "\\" + SubKey;
            if (!string.IsNullOrEmpty(ValueName)) loc += "  [值: " + ValueName + "]";
            return opName + " @ " + loc;
        }

        public string Serialize()
        {
            char s = '\u001F';
            return (int)Op + "" + s + Hive + s + SubKey + s + (ValueName ?? "") + s + Display + s + (Target ?? "") + s + Kind + s + (Status ?? "") + s + (int)View;
        }

        public static CleanItem Deserialize(string line)
        {
            char s = '\u001F';
            string[] f = line.Split(s);
            if (f.Length < 8) return null;
            if (!int.TryParse(f[0], out int op)) return null;
            RegistryView view = RegistryView.Default;
            if (f.Length >= 9 && int.TryParse(f[8], out int viewValue))
                view = (RegistryView)viewValue;
            return new CleanItem
            {
                Op = (OpType)op,
                Hive = f[1],
                SubKey = f[2],
                ValueName = f[3].Length == 0 ? null : f[3],
                Display = f[4],
                Target = f[5],
                Kind = f[6],
                Status = f[7],
                View = view
            };
        }
    }

    // 命令解析:判断一条 shell 命令指向的 exe 是否还存在
    public class Verdict
    {
        public string Status; // ok | skip | missing | suspect
        public string Target;
    }

    public static class Cmd
    {
        static readonly Verdict _ok = new Verdict { Status = "ok" };
        static readonly Verdict _skip = new Verdict { Status = "skip" };

        public static Verdict Ok() => _ok;
        public static Verdict Skip() => _skip;
        public static Verdict Missing(string t) => new Verdict { Status = "missing", Target = t };
        public static Verdict Suspect(string t) => new Verdict { Status = "suspect", Target = t };

        // 按引号规则切分命令行
        static string[] Tokenize(string s)
        {
            List<string> list = new List<string>();
            StringBuilder sb = new StringBuilder();
            bool inQ = false, any = false;
            foreach (char ch in s)
            {
                if (ch == '"')
                {
                    if (any) { list.Add(sb.ToString()); sb.Length = 0; any = false; }
                    inQ = !inQ;
                }
                else if ((ch == ' ' || ch == '\t') && !inQ)
                {
                    if (any) { list.Add(sb.ToString()); sb.Length = 0; any = false; }
                }
                else { sb.Append(ch); any = true; }
            }
            if (any) list.Add(sb.ToString());
            return list.ToArray();
        }

        public static Verdict Analyze(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return Skip();
            string c = Environment.ExpandEnvironmentVariables(raw).Trim();
            if (c.Length == 0) return Skip();
            if (c.IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) >= 0) return Skip();
            if (c.IndexOf("://", StringComparison.Ordinal) >= 0) return Skip();

            string[] toks = Tokenize(c);
            if (toks.Length == 0) return Skip();

            // rundll32 特判:其加载的 dll/exe 缺失 → 需确认(不自动删)
            string t0 = toks[0];
            if (t0.IndexOf(':') < 0 && t0.IndexOf('\\') < 0 && t0.ToLowerInvariant().StartsWith("rundll32"))
            {
                if (toks.Length >= 2)
                {
                    string arg = toks[1].TrimStart(',');
                    bool dllish = arg.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                               || arg.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                               || arg.EndsWith(".cpl", StringComparison.OrdinalIgnoreCase);
                    if (dllish && arg.IndexOf(':') >= 0)
                        return File.Exists(arg) ? Ok() : Suspect(arg);
                }
                return Ok();
            }

            string exe = null;
            if (c.StartsWith("\""))
            {
                exe = toks[0];
            }
            else
            {
                // 不带引号:按 CreateProcess 规则,逐段累加找第一个"存在的文件"前缀
                List<string> segs = new List<string>();
                foreach (string t in toks)
                    if (t.IndexOf('%') < 0 && t.Length > 0) segs.Add(t);
                if (segs.Count == 0) return Skip();
                for (int i = 1; i <= segs.Count; i++)
                {
                    string cand = string.Join(" ", segs.Take(i).ToArray());
                    if (File.Exists(cand)) { exe = cand; break; }
                }
                if (exe == null)
                {
                    // 无前缀存在 → 找以 .exe 结尾的段,还原"声明路径"
                    int idx = -1;
                    for (int i = 0; i < segs.Count; i++)
                        if (segs[i].EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) { idx = i; break; }
                    if (idx >= 0) exe = string.Join(" ", segs.Take(idx + 1).ToArray());
                    else
                    {
                        string cand = segs[0];
                        if (Path.GetExtension(cand).Length == 0)
                        {
                            if (File.Exists(cand + ".exe")) return Ok();
                            exe = cand + ".exe";
                        }
                        else exe = cand;
                    }
                }
            }
            if (exe != null && exe.IndexOf('%') >= 0) return Skip(); // "%1" %* 之类的自执行形式
            return Classify(exe);
        }

        static Verdict Classify(string exe)
        {
            if (string.IsNullOrEmpty(exe)) return Skip();
            if (File.Exists(exe)) return Ok();
            // 相对名:在系统目录解析(regedit.exe / PrintBrmUI.exe 等)
            if (exe.IndexOf('\\') < 0 && exe.IndexOf(':') < 0)
            {
                string windir = Environment.GetEnvironmentVariable("windir");
                if (string.IsNullOrEmpty(windir)) windir = "C:\\Windows";
                List<string> dirs = new List<string>
                {
                    Environment.CurrentDirectory,
                    windir,
                    Path.Combine(windir, "System32"),
                    Path.Combine(windir, "System32", "WindowsPowerShell", "v1.0"),
                    Path.Combine(windir, "SysWOW64"),
                    Path.Combine(windir, "SysWOW64", "WindowsPowerShell", "v1.0")
                };
                string path = Environment.GetEnvironmentVariable("PATH");
                if (!string.IsNullOrEmpty(path))
                    dirs.AddRange(path.Split(Path.PathSeparator));

                bool hasExtension = Path.HasExtension(exe);
                foreach (string directory in dirs)
                {
                    if (string.IsNullOrWhiteSpace(directory)) continue;
                    string basePath = directory.Trim().Trim('"');
                    if (File.Exists(Path.Combine(basePath, exe))) return Ok();
                    if (!hasExtension && File.Exists(Path.Combine(basePath, exe + ".exe"))) return Ok();
                }
                return Missing(exe);
            }
            if (exe.StartsWith("\\\\")) return Skip();          // UNC 网络路径无法验证
            if (exe.Length >= 2 && exe[1] == ':')
            {
                try
                {
                    DriveInfo di = new DriveInfo(exe.Substring(0, 1));
                    if (!di.IsReady) return Suspect(exe);       // 盘不存在/未插
                }
                catch { }
            }
            return Missing(exe);
        }
    }

    public class Root
    {
        public string Hive;
        public RegistryView View;
        public string SubBase;
        public string Display;
    }

    public static class Engine
    {
        public const string FileExtsSubKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\FileExts";

        public static string BackupRoot()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AssocClean-Backup");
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
                log.Add("清理终止(无法创建备份目录): " + backupDir + " :: " + ex.Message);
                foreach (CleanItem it in items)
                    log.Add("清理跳过(备份目录不可用): " + it.Describe());
                return;
            }

            Dictionary<string, bool> backups = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (CleanItem it in items)
            {
                string keyPath = BackupKeyFor(it);
                if (backups.ContainsKey(keyPath)) continue;

                string file = Path.Combine(backupDir, Sanitize(keyPath) + ".reg");
                backups[keyPath] = RegExport(keyPath, file, log);
            }

            foreach (CleanItem it in items)
            {
                string keyPath = BackupKeyFor(it);
                if (backups.TryGetValue(keyPath, out bool backedUp) && backedUp)
                    ApplyItem(it, log);
                else
                    log.Add("清理跳过(备份失败): " + it.Describe());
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
            // 32 位视图在 reg.exe 中对应 WOW6432Node 路径,必须区分,否则会备份/还原到错误的键
            string wow = it.View == RegistryView.Registry32 ? "\\WOW6432Node" : "";
            return it.Hive + wow + "\\" + sub;
        }

        public static bool RegExport(string keyPath, string file, List<string> log)
        {
            try
            {
                // 不预先删除旧文件,导出失败时保留原有备份;成功时 /y 覆盖
                ProcessStartInfo psi = new ProcessStartInfo("reg.exe", "export \"" + keyPath + "\" \"" + file + "\" /y")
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
                        log.Add("备份失败(操作超时): " + keyPath);
                        return false;
                    }
                    if (p.ExitCode == 0)
                    {
                        log.Add("备份OK: " + keyPath);
                        return true;
                    }
                    log.Add("备份失败(键可能不存在): " + keyPath);
                    return false;
                }
            }
            catch (Exception ex)
            {
                log.Add("备份失败: " + keyPath + " :: " + ex.Message);
                return false;
            }
        }

        public static void RegImport(string file, List<string> log)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("reg.exe", "import \"" + file + "\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (Process p = Process.Start(psi))
                {
                    string err = p.StandardError.ReadToEnd();
                    p.StandardOutput.ReadToEnd();
                    p.WaitForExit(15000);
                    if (p.ExitCode == 0) log.Add("还原OK: " + Path.GetFileName(file));
                    else log.Add("还原失败: " + Path.GetFileName(file) + " :: " + err.Trim());
                }
            }
            catch (Exception ex) { log.Add("还原失败: " + file + " :: " + ex.Message); }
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
                        log.Add("清理跳过(目标已不存在): " + it.Describe());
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
                log.Add("清理OK: " + it.Describe());
            }
            catch (Exception ex)
            {
                log.Add("清理FAIL: " + it.Describe() + " :: " + ex.Message);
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
            catch (Exception ex) { log.Add("读取清理列表失败: " + ex.Message); }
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
            catch (Exception ex) { log.Add("读取还原列表失败: " + ex.Message); }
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
