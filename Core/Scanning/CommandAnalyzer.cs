using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace AssocClean
{
    // 命令解析:判断一条 shell 命令指向的 exe 是否还存在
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
            if (IsWindowsSystemPath(exe)) return Suspect(exe);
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

        static bool IsWindowsSystemPath(string path)
        {
            if (string.IsNullOrEmpty(path) || path.StartsWith("\\\\")) return false;
            try
            {
                string windir = Environment.GetEnvironmentVariable("windir");
                if (string.IsNullOrEmpty(windir)) windir = "C:\\Windows";
                string fullPath = Path.GetFullPath(path).TrimEnd('\\');
                string fullWindows = Path.GetFullPath(windir).TrimEnd('\\');
                return fullPath.Equals(fullWindows, StringComparison.OrdinalIgnoreCase)
                    || fullPath.StartsWith(fullWindows + "\\", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }
    }
}
