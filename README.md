# AssocClean

AssocClean 是一个面向 Windows 的文件关联残留清理工具。它扫描注册表中指向已不存在程序的文件关联、`OpenWithProgids`、`UserChoice` 和右键菜单命令，并在清理前自动导出备份。

## 功能

- 扫描系统级和用户级文件关联，以及 32 位注册表视图中的残留项
- 扫描 ProgID 和目录背景右键菜单中的失效命令
- 支持命令行扫描和报告输出

## 安装与运行

从 GitHub Releases 下载最新版本的压缩包，解压后运行 `AssocClean.exe`。  

发布压缩包为 win-x64 自包含单文件版本，不需要另外安装 .NET 10 Windows Desktop Runtime。

首次清理前建议确认扫描结果。默认会在清理前自动备份，备份目录为：

```text
%LocalAppData%\AssocClean\Backups\<时间戳>\
```

## 从源码构建与发布

需要 .NET 10 SDK 和 Windows 环境。在项目根目录执行：

```powershell
dotnet restore .\AssocClean.csproj
dotnet build .\AssocClean.csproj -c Release
dotnet publish .\AssocClean.csproj -c Release -r win-x64 --self-contained true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:PublishSingleFile=true -o .\release
```

如果只想构建依赖运行时的较小版本，可以使用：

```powershell
dotnet publish .\AssocClean.csproj -c Release -r win-x64 --self-contained false `
  -p:PublishSingleFile=true -o .\release
```

发布版本以 `AssocClean.csproj` 中的 `<Version>` 为唯一来源。推送到 `main` 后，GitHub Actions 会从生成的 `AssocClean.dll` 读取程序集版本，自动创建对应的 `vX.Y.Z` 标签；标签推送后会自动构建并发布 GitHub Release。

## 项目结构

```text
AssocClean/
├── .github/
│   └── workflows/
│       ├── auto-tag.yml     # 从程序集版本自动创建标签
│       └── release.yml      # 标签触发的 GitHub Release 构建
├── AssocClean.csproj        # .NET 10 WPF 项目文件
├── app.manifest             # Windows 清单和 DPI 配置
├── App.xaml                 # 应用入口资源和 WPF-UI 主题
├── App.xaml.cs              # 启动、命令行模式和全局异常处理
├── Core/                    # 注册表扫描、清理和提权流程
│   ├── Engine.cs            # 注册表扫描、备份和清理
│   ├── UiFlow.cs            # UAC 提权清理和还原
│   ├── Models/
│   │   ├── CleanItem.cs
│   │   └── RegistryRoot.cs
│   └── Scanning/
│       ├── CommandAnalyzer.cs
│       └── CommandVerdict.cs
├── Infrastructure/          # 跨页面基础设施
│   └── LogHub.cs             # 本地日志写入
├── UI/                      # WPF 窗口和页面
│   ├── Windows/
│   │   ├── MainWindow.xaml
│   │   ├── MainWindow.xaml.cs
│   │   ├── DialogWindow.xaml
│   │   └── DialogWindow.xaml.cs
│   └── Pages/
│       ├── ScanPage.xaml
│       ├── ScanPage.xaml.cs
│       ├── BackupPage.xaml
│       ├── BackupPage.xaml.cs
│       ├── SettingsPage.xaml
│       └── SettingsPage.xaml.cs
├── README.md                # 项目说明
└── LICENSE                  # MIT 许可证
```

根目录只保留应用入口、项目配置和发布相关文件。页面代码放在 `UI`，注册表处理放在 `Core`，日志写入放在 `Infrastructure`；日志默认保存到 `%LocalAppData%\AssocClean\Logs\assocclean.log`。当前仍使用统一的 `AssocClean` 命名空间，目录整理不会改变现有页面和业务 API。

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
