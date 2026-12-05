using System;
using System.Collections.Generic;

namespace AssocClean
{
    // 全局日志总线:页面写入,日志页展示
    // 保留最近 MaxLines 行,新订阅者可回放历史
    internal static class LogHub
    {
        const int MaxLines = 2000;

        static readonly object _gate = new object();
        static readonly Queue<string> _buffer = new Queue<string>();

        public static event Action<string> Appended;

        public static void Append(string line)
        {
            if (line == null) return;
            lock (_gate)
            {
                _buffer.Enqueue(line);
                while (_buffer.Count > MaxLines) _buffer.Dequeue();
            }
            Appended?.Invoke(line);
        }

        public static void AppendLines(IEnumerable<string> lines)
        {
            if (lines == null) return;
            foreach (string line in lines) Append(line);
        }

        // 返回当前缓冲快照,供新打开的日志页回放
        public static string[] Snapshot()
        {
            lock (_gate) return _buffer.ToArray();
        }

        public static void Clear()
        {
            lock (_gate) _buffer.Clear();
        }
    }
}
