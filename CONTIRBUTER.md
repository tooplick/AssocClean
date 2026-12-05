# AssocClean 贡献者指南

感谢你为 AssocClean 提交问题、改进代码或完善文档。本项目是一个运行在 Windows 上的 WPF 桌面应用，用于扫描和清理指向已不存在程序的文件关联与右键菜单注册表项。

## 开发环境

- Windows
- .NET 10 SDK
- Visual Studio 2022 或 Visual Studio Code
- WPF 开发组件

项目目标框架为 `net10.0-windows`，当前使用 WPF-UI `4.3.0`。

首次构建前执行：

```powershell
dotnet restore .\AssocClean.csproj
```

## 项目结构

```text
Core/
├── Engine.cs                 # 注册表扫描、备份和清理
├── UiFlow.cs                 # UAC 提权清理和还原
├── Models/                   # 清理项和注册表根模型
└── Scanning/                 # 命令解析和目标判定

Infrastructure/
└── LogHub.cs                 # 本地日志持久化

UI/
├── Windows/                  # 主窗口和通用弹窗
└── Pages/                    # 扫描、备份恢复和设置页面
```

应用入口位于根目录的 `App.xaml` 和 `App.xaml.cs`。项目文件默认递归编译源文件，因此新增代码应放入对应职责目录，不要重新堆放到根目录。

## 日常开发

修改 C# 或 XAML 后执行：

```powershell
dotnet build .\AssocClean.csproj -c Release --no-restore
```

如果资产文件不存在，先执行 `dotnet restore`。

扫描逻辑修改后，使用无界面模式进行只读验证：

```powershell
.\bin\Release\net10.0-windows\AssocClean.exe /scan .\scan-report.txt
```

`/scan` 只生成报告，不执行注册表删除。真实清理和还原测试应使用专门的测试注册表环境或经过确认的目标，不要直接针对生产系统注册表做破坏性测试。

## 代码约定

- 保持项目现有设置：`Nullable` 为 `disable`，`ImplicitUsings` 为 `enable`。
- 保持现有 `AssocClean` 命名空间和页面导航结构，除非改动确实需要。
- WPF 页面优先复用 `App.xaml` 中的资源、样式和 WPF-UI 主题画刷。
- 弹窗统一使用 `DialogWindow` 和 `UiBox`。
- 主题相关颜色使用 `DynamicResource`，不要写死只适用于某一种主题的颜色。
- 注释只解释非显而易见的行为，不添加重复代码含义的注释。
- 不要把版本字符串硬编码到设置页；版本唯一来源是 `AssocClean.csproj` 的 `<Version>`。

## 注册表安全要求

注册表清理是本项目最敏感的代码区域。任何涉及扫描判定或删除逻辑的改动都必须遵守以下规则：

- 只有明确确认目标程序不存在的项目才能标记为“可清理”。
- 不确定的目标必须标记为“需确认”或直接跳过。
- 必须正确区分 HKCU、HKLM、默认注册表视图和 32 位注册表视图。
- `reg.exe` 导出和导入 32 位视图时使用 `/reg:32`，64 位视图使用 `/reg:64`。
- 清理前默认备份；备份失败时必须跳过对应清理项。
- 不要自动清理正常文件关联、未知协议、UNC 路径、`msiexec`、`DelegateExecute` 或不确定的 `rundll32` 命令。
- Windows 系统目录中的现存程序应视为正常目标；缺失的系统目录目标只能标记为“需确认”。
- Windows 自带 ProgID 和系统右键菜单不能因为命令解析不确定而标记为可清理。
- 任何扩大清理范围的改动都必须在 PR 中说明原因、风险和验证方式。

## 数据目录和日志

应用数据保存在当前用户的 LocalAppData 下：

```text
%LocalAppData%\AssocClean\Backups\
%LocalAppData%\AssocClean\Logs\assocclean.log
```

运行日志使用英文，包含时间戳。日志文件、扫描报告、备份文件和本地构建产物不应提交到 Git。

## UI 开发

- 修改页面布局时同时检查浅色和深色主题。
- 修改窗口或页面尺寸时检查最小窗口尺寸和内容溢出。
- 页面提示可以使用中文；运行日志保持英文，便于统一检索。
- 新增打开目录功能时复用已有的安全启动 Explorer 方式。
- 不要恢复已移除的日志页面；日志通过本地文件查看。

## 发布

生成 win-x64 自包含单文件版本：

```powershell
dotnet publish .\AssocClean.csproj -c Release -r win-x64 `
  --self-contained true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:PublishSingleFile=true -o .\release\FullExe
```

发布包不依赖用户另外安装 .NET Windows Desktop Runtime。版本号只修改 `AssocClean.csproj` 中的 `<Version>`；包含该文件变更的提交推送到 `main` 后，自动打标签工作流会从程序集读取版本并生成 `vX.Y.Z` 标签。

## 提交和 Pull Request

提交前检查：

```powershell
git diff --check
git status --short
```

提交信息使用简洁的英文祈使句，例如：

```text
Fix 32-bit registry backup view
```

Pull Request 应说明：

- 修改解决的问题
- 影响的模块和用户行为
- 执行过的构建或扫描验证
- 是否涉及注册表、UAC、备份或还原行为
- 是否有已知限制或需要手工验证的内容

不要提交以下内容：

- `bin/`
- `obj/`
- `release/`
- `publish/`
- `*.log`
- 本机生成的扫描报告或注册表备份
- 用户数据、凭据或其他敏感信息

## 问题报告

提交问题时尽量包含：

- Windows 版本和系统架构
- AssocClean 版本
- 是否以管理员身份运行
- 执行的操作和预期结果
- 相关英文日志行
- 是否可以通过 `/scan` 复现

请先删除日志中的个人路径、用户名和其他敏感信息，再附加日志内容。
