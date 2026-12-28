# Glaze Status

把 [GlazeWM](https://github.com/glzr-io/glazewm) 的工作区和当前平铺方向放在 Windows 原生任务栏的空白处。沿用开始菜单、已固定的应用和托盘，不占用桌面工作区。

![连接 GlazeWM 的实际任务栏，显示 1 到 9 和左右平铺](docs/images/connected.png)

任务栏和工作区面板都用图标表示平铺方向。图标跟随焦点所在的最近一层分屏变化，悬停可查看方向和操作提示。

## 下载与使用

适用于 Windows x64。已在 Windows 11 原生任务栏和 GlazeWM 3.10.1 上验证。请先安装 GlazeWM，再按电脑上的运行环境选择一个版本。两个版本功能一致，都有便携 ZIP 和当前用户 MSI。

从 [GitHub Releases](https://github.com/SoraShu/glaze-status/releases/latest) 获取最新版，也可以在下表直接下载 v0.0.1。

| 版本 | 适用环境 | 便携 ZIP | 安装 MSI |
| --- | --- | --- | --- |
| Lite 轻量版 | 已安装 [Windows x64 的 .NET 8 桌面运行时](https://dotnet.microsoft.com/download/dotnet/8.0/runtime) | [约 332 KB](https://github.com/SoraShu/glaze-status/releases/download/v0.0.1/GlazeStatus-0.0.1-win-x64-lite-portable.zip) | [约 320 KB](https://github.com/SoraShu/glaze-status/releases/download/v0.0.1/GlazeStatus-0.0.1-win-x64-lite.msi) |
| 独立版 | 已包含 .NET 桌面运行时 | [约 58 MB](https://github.com/SoraShu/glaze-status/releases/download/v0.0.1/GlazeStatus-0.0.1-win-x64-portable.zip) | [约 57 MB](https://github.com/SoraShu/glaze-status/releases/download/v0.0.1/GlazeStatus-0.0.1-win-x64.msi) |

如果不确定电脑是否满足要求，直接选独立版。Lite 不自动下载运行时。可以运行 `dotnet --list-runtimes`，检查是否有 x64 的 `Microsoft.WindowsDesktop.App 8.0.x`。下载后可用 [SHA-256 校验文件](https://github.com/SoraShu/glaze-status/releases/download/v0.0.1/SHA256SUMS.txt) 核对完整性。

| 方式 | 只启动小工具 | 一起启动 GlazeWM |
| --- | --- | --- |
| 便携版 ZIP | 解压后运行 `GlazeStatus.exe` | 运行 `Start-with-GlazeWM.cmd` |
| 当前用户安装版 MSI | 在开始菜单打开 **Glaze Status** | 打开 **Glaze Status with GlazeWM** |

使用和 Explorer 相同的普通用户身份运行。小工具会连接已有 GlazeWM，断开后自动重连。一起启动时沿用 GlazeWM 的原配置。退出小工具不会停止 GlazeWM。程序不添加开机启动项，也不改写窗口管理器配置。

若配置中有 `startup_commands: ['shell-exec zebar']`，GlazeWM 仍会按配置启动 Zebar。如不需要顶部栏，可自行注释这条命令，并按喜好调整 `gaps.outer_gap.top`。小工具本身不需要预留顶部空间。

## 操作

| 区域 | 单击 | 滚轮 |
| --- | --- | --- |
| 工作区 | 单击其他工作区切换，单击当前项展开完整列表 | 在未被隐藏的工作区之间循环 |
| 方向图标 | 切换左右和上下平铺，等同于默认快捷键 Alt + V | 上滚设为左右，下滚设为上下 |
| 浮动或全屏标识 | 打开工作区面板，可选择恢复平铺 | |
| 快捷键模式 | 仅在启用模式时出现，单击退出该模式 | |
| 更多选项（…） | 调整位置、外观、暂停或恢复窗口管理、退出小工具 | |

**Shift + 单击其他工作区** 将当前窗口移入目标工作区，焦点留在原工作区。空工作区也能设置下一次平铺方向。点击已选中的工作区只展开面板，避免触发 GlazeWM 的重复聚焦行为。

实色背景表示当前工作区，小圆点表示该工作区有窗口。隐藏空工作区后，当前项始终保留，点击它仍能访问所有工作区。右键短条或托盘图标可随时打开设置。紧凑模式缩小工作区按钮间距，收起更多选项按钮。以下预览来自模拟数据。

![紧凑模式](docs/images/compact.png)

<p>
  <img src="docs/images/workspaces.png" width="325" alt="工作区和方向选择"/>
  <img src="docs/images/settings.png" width="325" alt="位置、主题、显示偏好和暂停控制"/>
</p>

## 工作区、显示器和设置

- GlazeWM 默认会停用未显示的空工作区。小工具从 `%USERPROFILE%\.glzr\glazewm\config.yaml` 读取名称、显示名和显示器绑定，再和实时数据合并。无法读取配置时仍显示已激活的工作区。
- 若使用自定义配置文件，为 GlazeWM 和小工具设置同一个 `GLAZEWM_CONFIG_PATH`。使用 GlazeWM 的重载命令后，小工具会接收解析好的最新工作区列表。命令按空白字符分词，建议用简短无空格的 `name`，另用 `display_name` 自定义显示名。
- 多显示器按屏幕句柄和坐标匹配各自的 Windows 任务栏。已激活的工作区跟随实际所在屏幕。未激活的工作区按绑定的屏幕显示，没有有效绑定时跟随焦点屏幕。
- 任务栏在左侧或右侧时按钮自动纵向排列，文字保持正向。悬停提示朝桌面一侧弹出。空间紧张时优先保留当前项及相邻项，还可以使用托盘图标。开始菜单暂时隐藏系统按钮读数时，保留已经确认过的原位置。
- 小工具只将显示偏好写入 `%LOCALAPPDATA%\GlazeStatus\settings.json`。预览模式中的更改不会写入磁盘。更新前请从右键菜单退出。安装版可通过 Windows 已安装的应用卸载，便携版退出后删除解压目录即可。发布文件未经代码签名。

![左右侧竖排预览](docs/images/vertical.png)

## 连接与启动参数

使用本机 WebSocket `ws://127.0.0.1:6123` 订阅 GlazeWM 事件，并定期校对状态。方向和移动操作使用目标窗口标识，断线后未执行的操作会丢弃。若一直离线，可在终端运行 `glazewm query monitors` 检查服务。小工具不上传或记录窗口标题。

~~~powershell
.\GlazeStatus.exe
.\GlazeStatus.exe --start
.\GlazeStatus.exe --demo
.\GlazeStatus.exe --exit
~~~

分别用于只启动小工具、同时启动 GlazeWM、离线预览、只退出小工具。每个 Windows 会话只运行一个实例，重复启动会打开设置。试用预览前先退出已有实例。

## 构建与测试

在 Windows 上使用 .NET 8 SDK 和 PowerShell 7.2 或更高版本。

~~~powershell
dotnet restore GlazeStatus.sln
dotnet build GlazeStatus.sln -c Release --no-restore
$tests = '.\tests\GlazeStatus.Tests\bin\Release\net8.0-windows\GlazeStatus.Tests.exe'
& $tests
.\scripts\publish.ps1
.\scripts\package.ps1
~~~

也可以在 [Windows release check](https://github.com/SoraShu/glaze-status/actions/workflows/windows.yml) 手动选择分支或标签构建。该检查在干净的 Windows 环境中验证两个安装包的安装、相互替换、快捷方式与卸载，并逐个比对 ZIP 和已安装文件。通过后可在运行页面下载 `windows-x64`，检查本身没有发布权限。

默认测试使用模拟状态与临时本机 WebSocket 服务。发布脚本将轻量版放在 `dist`，加 `-SelfContained` 可单独生成独立版。打包脚本会生成两种版本各自的 ZIP、MSI 和共用的 SHA-256 校验文件，默认输出到 `artifacts/release/版本号`。两个安装包使用同一升级标识，切换版本时会替换已安装的一份。构建时的 ICE61 提示对应这项同版本替换设置。

.NET 8 不支持对 WPF 和 WinForms 应用启用 `PublishTrimmed`。独立版通过 [Standalone.targets](src/GlazeStatus/Standalone.targets) 省去未使用的设计器、Visual Basic、Ribbon 等整项组件和多余的语言资源，保留简繁中文和默认语言。ZIP 和 MSI 均启用高压缩。Lite 直接使用本机运行时。

要验证解压后的成品，请先退出已运行的小工具。在使用默认显示偏好的交互式桌面上运行 `.\scripts\test-portable.ps1 -Executable .\dist\GlazeStatus.exe`。脚本只操作临时预览，并检查方向图标、工作区切换和正常退出。

可选的桌面检查需要交互式 Windows 会话。

| 测试参数 | 范围 |
| --- | --- |
| `--probe` | 检查原生任务栏、可用空位和已运行的小工具 |
| `--live` | 只读核对 GlazeWM 真实焦点和方向 |
| `--desktop` | 在任务栏临时嵌入模拟数据，验证交互、弹窗和提示，截图存入 .local |
| `--sides` | 使用临时窗口模拟左右停靠、动态换边和缩放 |
| `--live-switch` | 实际切到未使用的工作区，测试方向并返回。需有未激活的工作区，原工作区需有窗口 |

## 实现与许可

沿用 [Komorebi Status](https://github.com/SoraShu/komorebi-status) 的 MIT 授权任务栏宿主与相关测试，使用 WPF、Win32 和 UI Automation 创建透明子窗口。不替换 Explorer，不注入 DLL。Windows 未提供稳定的公开任务栏插件接口，系统更新或第三方改造可能影响嵌入，托盘图标可作为备用入口。

- [GlazeWM 3.10.1 的本地通信接口](https://github.com/glzr-io/glazewm/blob/v3.10.1/packages/wm/src/ipc_server.rs)
- [GlazeWM 平铺方向处理](https://github.com/glzr-io/glazewm/blob/v3.10.1/packages/wm/src/commands/container/toggle_tiling_direction.rs)
- [YamlDotNet 授权声明](docs/YamlDotNet.LICENSE.txt)

Glaze Status 是独立的第三方项目，使用 [MIT 许可证](LICENSE)。
