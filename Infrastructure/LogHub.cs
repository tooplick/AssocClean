using System;
using System.IO;
using System.Text;

namespace AssocClean
{
    // 跨页面共享的本地日志写入器
    internal static class LogHub
    {
        static readonly object _gate = new object();
        static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        public static string LogDirectoryPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AssocClean", "Logs");

        public static string LogFilePath => Path.Combine(LogDirectoryPath, "assocclean.log");

        public static void Append(string line)
        {
            if (line == null) return;
            lock (_gate)
            {
                try
                {
                    Directory.CreateDirectory(LogDirectoryPath);
                    File.AppendAllText(
                        LogFilePath,
                        "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "] " + line + Environment.NewLine,
                        Utf8NoBom);
                }
                catch
                {
                    // 日志写入失败不应影响清理或还原流程
                }
            }
        }

        public static void AppendLines(IEnumerable<string> lines)
        {
            if (lines == null) return;
            foreach (string line in lines) Append(line);
        }

        public static string ReadAll()
        {
            lock (_gate)
            {
                try
                {
                    return File.Exists(LogFilePath)
                        ? File.ReadAllText(LogFilePath, Utf8NoBom)
                        : "";
                }
                catch
                {
                    return "";
                }
            }
        }

        public static bool Clear()
        {
            lock (_gate)
            {
                try
                {
                    if (File.Exists(LogFilePath))
                        File.WriteAllText(LogFilePath, "", Utf8NoBom);
                    return true;
                }
                catch
                {
                    return false;
                }
            }
        }
    }
}
