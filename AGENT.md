# AssocClean Agent Guide

## 项目概况

- 项目类型：Windows WPF 桌面应用。
- 目标框架：`.NET 10`，`net10.0-windows`。
- UI 框架：WPF-UI `4.3.0`，主题由 WPF-UI 管理。
- 应用入口：[App.xaml](App.xaml) 和 [App.xaml.cs](App.xaml.cs)。
- 主要页面：`ScanPage`、`BackupPage`、`SettingsPage`。
- 核心逻辑：[Core/Engine.cs](Core/Engine.cs)；提权流程：[Core/UiFlow.cs](Core/UiFlow.cs)。
- 领域模型位于 `Core/Models`，命令判定位于 `Core/Scanning`。

## 常用命令

在 Windows 和 .NET 10 SDK 环境下运行：

```powershell
dotnet restore .\AssocClean.csproj
dotnet build .\AssocClean.csproj -c Release
```

发布 GitHub Release 使用 win-x64 自包含单文件：

```powershell
dotnet publish .\AssocClean.csproj -c Release -r win-x64 `
  --self-contained true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:PublishSingleFile=true -o .\release
```

发布包不应依赖用户另外安装 .NET Desktop Runtime。发布工作流位于 `.github/workflows/`。

## 代码约定

- 保持现有项目设置：`Nullable` 为 `disable`，`ImplicitUsings` 为 `enable`。
- 遵循现有 C# 风格，保持公共 API 和现有页面导航结构稳定。
- 修改 XAML 时优先复用 `App.xaml` 中的资源、样式和 WPF-UI 主题画刷。
- 所有弹窗使用 `DialogWindow` 和 `UiBox`；不要重新引入默认 `WPF-UI MessageBox`。
- 主题相关颜色使用 `DynamicResource`。不要为弹窗或页面写死只适用于深色主题的颜色。
- 代码注释只用于解释非显而易见的行为，不添加描述性废话。

## 注册表清理安全边界

- `Engine.Scan` 只应报告明确指向不存在目标的项目；不确定的目标必须标记为“需确认”或跳过。
- 修改清理判定逻辑时，同时检查绝对路径、相对命令、系统目录、Windows `PATH` 和 Windows PowerShell 等系统命令，避免误报系统自带程序。
- 不要扩大清理范围，不要把正常文件关联、未知协议、UNC 路径、`msiexec` 或不确定的 `rundll32` 命令当作可自动清理项。
- 清理前默认备份注册表；备份失败时应跳过对应清理项并记录日志。
- 修改注册表操作时保留 HKCU/HKLM、默认注册表视图和 32 位注册表视图的区分。
- 任何涉及真实注册表删除的测试都应先确认目标、备份策略和日志结果；优先使用只读扫描或 `/scan` 输出验证。

## 验证要求

- 修改 C# 或 XAML 后至少执行：

```powershell
dotnet build .\AssocClean.csproj -c Release --no-restore
```

- 修改扫描判定逻辑时，额外使用无界面扫描模式验证：

```powershell
AssocClean.exe /scan <报告路径>
```

- 修改发布配置时，使用独立输出目录执行一次 `dotnet publish`，避免正在运行的程序锁定默认输出文件。
- 构建产物位于 `bin/`、`obj/` 和 `release/`，不得提交到 Git；提交前检查 `git status --short`。

## 提交规范

- 提交信息和提交正文不得附带 Agent、Copilot、自动化工具或其他工具作者署名。
- 不得添加 `Co-authored-by`、`Co-Authored-By` 等工具署名行。
- Git 提交作者使用仓库已配置的真实开发者身份，不要修改为工具或 Agent 身份。

## 版本与发布

- `AssocClean.csproj` 中的 `<Version>` 是唯一版本来源，设置页从程序集版本读取显示值。
- 版本使用三段式格式，例如 `1.0.1`；发布标签格式为 `v1.0.1`。
- 包含 `AssocClean.csproj` 的提交推送到 `main` 后，`.github/workflows/auto-tag.yml` 会从生成的 `AssocClean.dll` 读取程序集版本并创建标签。
- 标签推送后，`.github/workflows/release.yml` 会构建并上传 GitHub Release。
- 不要手工修改设置页中的版本字符串来伪造版本，也不要覆盖已有版本标签，除非用户明确要求重发该版本。
- 未经用户明确要求，不执行 `git reset --hard`、删除远端标签、强制改写远端历史或提交代码。
