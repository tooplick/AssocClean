# AssocClean

AssocClean 是一个面向 Windows 的文件关联残留清理工具。它扫描注册表中指向已不存在程序的文件关联、`OpenWithProgids`、`UserChoice` 和右键菜单命令，并在清理前自动导出备份。

## 功能

- 扫描系统级和用户级文件关联，以及 32 位注册表视图中的残留项
- 扫描 ProgID 和目录背景右键菜单中的失效命令
- 支持命令行扫描和报告输出

## 安装与运行

从 GitHub Releases 下载最新版本的压缩包，解压后运行 `AssocClean.exe`。  

首次清理前建议确认扫描结果。默认会在清理前自动备份，备份目录为：

```text
%LocalAppData%\AssocClean\Backups\<时间戳>\
```

## 贡献与开发

源码构建、发布命令、项目结构和贡献规范请参阅 [CONTIRBUTER.md](CONTIRBUTER.md)。

## 安全边界与限制

- 只处理命令目标明确指向不存在程序的项目，正常文件关联不会被主动修改
- 开启备份时，每个清理项目都会先备份对应注册表键；备份失败时不会因为该失败覆盖已有备份，并会跳过该项清理
- 关闭备份时直接清理，不生成任何备份文件
- `msiexec`、UNC 网络路径和 `DelegateExecute` 等无法可靠判断的命令会被跳过
- `rundll32.exe`、未就绪磁盘和其他不确定目标会标记为“需确认”，不会默认清理
- UWP、MSI 和 COM 处理器无法完整判断时会保留原状
- `SystemFileAssociations` 下嵌套的 `OpenWithList` 不在当前扫描范围
- `UserChoice` 受 Windows 哈希保护，个别项目删除失败时会记录在 `%LocalAppData%\AssocClean\Logs\assocclean.log`

AssocClean 不保证所有注册表项都能安全判定。清理前请检查列表；建议保持备份开启。

## 开源许可

本项目采用 [MIT License](LICENSE) 发布。
