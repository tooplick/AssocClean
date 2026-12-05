using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace AssocClean
{
    // 跨页面共享流程:HKLM 提权清理 / 提权还原
    internal static class UiFlow
    {
        public static string ExePath => Environment.ProcessPath
            ?? Process.GetCurrentProcess().MainModule?.FileName
            ?? "AssocClean.exe";

        static string CreatePrivateTempFile(string prefix, IEnumerable<string> lines)
        {
            string path = Path.Combine(Path.GetTempPath(), prefix + Guid.NewGuid().ToString("N") + ".txt");
            using (FileStream stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            using (StreamWriter writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                foreach (string line in lines) writer.WriteLine(line);
            }

            FileSecurity security = new FileSecurity();
            security.SetAccessRuleProtection(true, false);
            SecurityIdentifier user = WindowsIdentity.GetCurrent().User;
            security.AddAccessRule(new FileSystemAccessRule(
                user,
                FileSystemRights.Read | FileSystemRights.Write | FileSystemRights.Delete,
                AccessControlType.Allow));
            // .NET Core 起 File.SetAccessControl 已移除,改用 FileInfo 扩展方法
            new FileInfo(path).SetAccessControl(security);
            return path;
        }

        static void DeleteTempFile(string path)
        {
            try { if (!string.IsNullOrEmpty(path)) File.Delete(path); }
            catch { }
            try { if (!string.IsNullOrEmpty(path)) File.Delete(path + ".result"); }
            catch { }
        }

        // HKLM 项需管理员:写入清单后以 runas 启动自身 /autoclean
        public static void CleanElevated(List<CleanItem> hklm, string backupDir, List<string> log)
        {
            List<string> lines = new List<string> { "ASSOCCLEAN-ITEMS-V1" };
            // backupDir 为 null 表示不备份,不写 BACKUP= 行
            if (!string.IsNullOrEmpty(backupDir)) lines.Add("BACKUP=" + backupDir);
            foreach (CleanItem i in hklm) lines.Add(i.Serialize());
            string itemsFile = null;
            try
            {
                itemsFile = CreatePrivateTempFile("AssocClean-clean-", lines);
                ProcessStartInfo psi = new ProcessStartInfo(ExePath, "/autoclean \"" + itemsFile + "\"")
                {
                    UseShellExecute = true,
                    Verb = "runas"
                };
                using (Process p = Process.Start(psi))
                {
                    if (p.WaitForExit(180000))
                    {
                        string rf = itemsFile + ".result";
                        if (File.Exists(rf))
                            foreach (string line in File.ReadAllLines(rf, Encoding.UTF8))
                                if (!line.StartsWith("ASSOCCLEAN")) log.Add(line);
                    }
                    else log.Add("Elevated clean TIMED OUT.");
                }
            }
            catch (System.ComponentModel.Win32Exception wex)
            {
                log.Add("HKLM clean CANCELLED (UAC not authorized): " + wex.Message);
            }
            catch (Exception ex)
            {
                log.Add("HKLM clean START FAILED: " + ex.Message);
            }
            finally
            {
                DeleteTempFile(itemsFile);
            }
        }

        // 还原 .reg 文件;含 HKLM 内容且未提权时弹 UAC,否则本进程直接导入
        public static List<string> RestoreRegFiles(string[] files, out bool elevated)
        {
            List<string> log = new List<string>();
            elevated = false;
            bool needsLm = false;
            foreach (string f in files)
            {
                try
                {
                    if (File.ReadAllText(f).Contains("HKEY_LOCAL_MACHINE")) { needsLm = true; break; }
                }
                catch { }
            }
            if (needsLm && !Engine.IsAdmin())
            {
                elevated = true;
                string listFile = null;
                try
                {
                    listFile = CreatePrivateTempFile("AssocClean-restore-", files);
                    ProcessStartInfo psi = new ProcessStartInfo(ExePath, "/autorestore \"" + listFile + "\"")
                    {
                        UseShellExecute = true,
                        Verb = "runas"
                    };
                    using (Process p = Process.Start(psi)) { p.WaitForExit(180000); }
                    string rf = listFile + ".result";
                    if (File.Exists(rf))
                        foreach (string line in File.ReadAllLines(rf, Encoding.UTF8))
                            if (!line.StartsWith("ASSOCCLEAN")) log.Add(line);
                }
                catch (System.ComponentModel.Win32Exception wex)
                {
                    log.Add("Restore CANCELLED (UAC not authorized): " + wex.Message);
                }
                catch (Exception ex)
                {
                    log.Add("Elevated restore START FAILED: " + ex.Message);
                }
                finally
                {
                    DeleteTempFile(listFile);
                }
            }
            else
            {
                foreach (string f in files) Engine.RegImport(f, log);
            }
            return log;
        }
    }
}
