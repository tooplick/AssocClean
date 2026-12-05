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
}
