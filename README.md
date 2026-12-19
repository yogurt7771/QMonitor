<div align="center">

# QMonitor

**住在 Windows 11 任务栏里的硬件监控**

CPU · 内存 · GPU · 显存 · 网络 · 磁盘 · 温度，一眼看完，不占桌面。

![Windows 11](https://img.shields.io/badge/Windows%2011-x64-0078D4?logo=windows11&logoColor=white)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![NVIDIA](https://img.shields.io/badge/GPU-NVIDIA%20NVML-76B900?logo=nvidia&logoColor=white)
[![build](https://github.com/yogurt7771/QMonitor/actions/workflows/build.yml/badge.svg)](https://github.com/yogurt7771/QMonitor/actions/workflows/build.yml)
[![release](https://img.shields.io/github/v/release/yogurt7771/QMonitor)](https://github.com/yogurt7771/QMonitor/releases/latest)

<img src="docs/panel.png" alt="QMonitor 任务栏面板" width="640">

</div>

## 特性

- **嵌进任务栏的空位**：通过 UI Automation 读取开始按钮、应用图标和托盘的实际位置，自动避开它们，不会盖住开始按钮。空间不够时先压缩宽度，再不够就移到任务栏左上方。
- **五列 11 个读数**：每秒采集一次，每个读数下面都有自己的 30 秒细趋势线。
- **该注意时才显眼**：占用率和温度超过阈值显示橙底或红底，网络、磁盘速率按大小变绿、橙、红。
- **悬停看明细**：鼠标停在任意一格上，弹出最近 30 秒的大图和详细数值。
- **全部可调**：列的顺序和内容、缩放、嵌入或浮动、主题、每个阈值和每种颜色都能在设置窗口里改，改动即时预览。
- **自动更新**：启动后和每天检查一次 GitHub Releases，有新版本时在托盘提示，一键下载、校验并重启。
- **权限分离**：主界面以普通权限运行。温度由一个独立的只读助手读取，只通过单向管道把读数发给主界面。
- 跟随系统深色 / 浅色主题，DPI 感知，只允许运行一个实例。

## 面板一览

默认布局如下，可在设置里调整：

| 列 | 上 | 下 | 说明 |
| --- | --- | --- | --- |
| 1 | CPU 利用率 | 内存占用 | 处理器一组，蓝色曲线 |
| 2 | GPU 利用率 | 显存占用 | 显卡一组，橙色曲线 |
| 3 | 上传 ↑ | 下载 ↓ | 网络速率 |
| 4 | 读 | 写 | 磁盘速率 |
| 5 | CPU / GPU / 主板温度 | 三条温度合在一张图 | 标签颜色和曲线颜色对应 |

速率单位 `B` `K` `M` `G` 分别表示每秒字节、千字节、兆字节、吉字节（十进制）。读数缺失时显示 `—`。

### 悬停详情

<p align="center">
  <img src="docs/popup-cpu-ram.png" alt="处理器与内存详情" width="360">
  &nbsp;
  <img src="docs/popup-gpu-vram.png" alt="显卡与显存详情" width="360">
</p>

处理器与显卡的详情页同时显示设备温度，内存与显存一行显示已用 / 总量 GB。网络与磁盘的详情页显示两组的完整速率和曲线，温度详情页显示三条温度曲线的放大图。

### 颜色提示

以下是默认值，都可以在设置里修改。数值按四舍五入后的整数判断。颜色只是提示，曲线颜色不变，也没有提示音或弹窗。

| 指标 | 橙底 | 红底 |
| --- | --- | --- |
| CPU、GPU、内存、显存占用 | ≥ 85% | ≥ 95% |
| CPU 温度 | ≥ 85 °C | ≥ 95 °C |
| GPU 温度 | ≥ 80 °C | ≥ 88 °C |
| 主板温度 | ≥ 60 °C | ≥ 75 °C |

速率数字按未取整的每秒字节数变色，低于第一档时用普通字色：

| 方向 | 绿 | 橙 | 红 |
| --- | --- | --- | --- |
| 上传 | 500 KB/s | 2 MB/s | 8 MB/s |
| 下载 | 1 MB/s | 10 MB/s | 30 MB/s |
| 磁盘读 / 写 | 1 MB/s | 10 MB/s | 100 MB/s |

## 系统要求

- Windows 11 x64，面板显示在主屏任务栏上
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)
- GPU 指标需要 NVIDIA 显卡和驱动（通过 NVML 读取第一张卡）
- CPU 和主板温度需要目标电脑已安装 [PawnIO](https://pawnio.eu/) 驱动；没有时其他读数照常显示

## 下载

从 [Releases](https://github.com/yogurt7771/QMonitor/releases/latest) 下载 `QMonitor-vX.Y.Z-win-x64.zip` 并解压。压缩包和源码仓库的目录结构相同：

```
QMonitor-vX.Y.Z-win-x64/
├─ artifacts/
│  ├─ app/        主程序 QMonitor.exe
│  └─ reader/     温度读取器
├─ Configure-Startup.ps1
├─ TemperatureShortcut.ps1
└─ README.md
```

可以把 `artifacts\app` 复制到任意可写目录使用（例如 `D:\Apps\QMonitor`），下面两个脚本用 `-Directory` 指向它。

## 从源码构建

需要 .NET 10 SDK。在项目根目录运行：

```powershell
dotnet restore QMonitor.csproj --locked-mode
dotnet publish QMonitor.csproj -c Release --no-restore
dotnet restore sensors/QMonitor.Sensors.csproj --locked-mode
dotnet publish sensors/QMonitor.Sensors.csproj -c Release --no-restore
```

主程序输出到 `artifacts\app`，温度读取器输出到 `artifacts\reader`。请使用全新的输出目录，避免混入旧构建文件。要指定主程序目录，在第一条发布命令末尾加 `-o <目录>`，并给下面两个脚本传入相同的 `-Directory <目录>`。

## 使用

1. 打开主程序目录里的 `QMonitor.exe`，面板会出现在任务栏空位上。
2. 悬停任意一格查看 30 秒明细。
3. 单击托盘图标显示或隐藏面板；右击面板或托盘图标可以打开设置、检查更新、查看传感器状态、连接温度助手或退出。

### 设置

右击面板或托盘图标，选择「设置…」。改动会立即显示在面板上，点「确定」保存，点「取消」或关闭窗口则恢复原样。

| 页 | 可以调整 |
| --- | --- |
| 布局 | 面板列的顺序、增删，每列上下两行各显示哪个指标（也可以只放一行），一键切换「按设备分组」或「按用量 / 占用分组」；内容缩放；自动嵌入任务栏空位或始终浮在任务栏上方；主题跟随系统、浅色或深色 |
| 提示阈值 | 四项占用率和三项温度的橙底、红底阈值；上传、下载、磁盘读、磁盘写的绿、橙、红三档速率 |
| 颜色 | 每个指标的曲线颜色，读数文字、标签文字、浮动背景和速率三档颜色（浅色、深色主题各一套），橙底、红底提示的底色与文字 |
| 常规 | 采样间隔、曲线时长、是否自动检查更新 |

设置保存在 `%APPDATA%\QMonitor\settings.json`。文件缺失或某项无效时使用默认值；删除这个文件即恢复全部默认。

可选：在目标电脑上运行 `.\TemperatureShortcut.ps1` 生成「QMonitor（含温度）」快捷方式。生成的 `.lnk` 可能包含电脑名和绝对路径，不要一起分发。

### 开机自启与温度助手

在管理员 PowerShell 中运行：

```powershell
.\Configure-Startup.ps1
```

脚本会在任务计划程序根目录注册两个任务，都不保存密码：

| 任务 | 作用 |
| --- | --- |
| `QMonitor Login` | 当前用户登录 8 秒后，以普通权限运行 `QMonitor.exe --sensors` |
| `QMonitor Sensors` | 没有触发器，只允许按需以该账号最高权限运行 `Program Files\QMonitor\Sensors\QMonitor.Sensors.exe` |

读取器被安装到只有管理员和 SYSTEM 可写的系统目录。之后不论是自启还是手动打开，主界面都能连上温度助手，不会反复弹 UAC。主界面退出后助手自行退出，它不接收任何外部命令。脚本不会改动系统 UAC、驱动或其他软件的启动项，也拒绝覆盖已有同名任务或哈希不一致的读取器。

### 更新

QMonitor 启动 30 秒后和之后每天检查一次 [GitHub Releases](https://github.com/yogurt7771/QMonitor/releases)（只请求 GitHub 的公开接口，不发送任何本机信息），发现新版本时弹出一次托盘通知，右键菜单显示「更新到 vX.Y.Z…」。确认后，QMonitor 下载发布包，按 GitHub 提供的 SHA-256 校验，替换主程序目录里的文件，然后自动重启；被替换的旧文件在下次启动时清理。也可以随时在右键菜单里点「检查更新」，或在设置里关闭自动检查。

应用内更新只替换主界面，不动受保护的温度读取器和计划任务。主程序目录需要当前用户可写；装在不可写的位置时，更新会失败并提示打开发布页手动下载。

手动更新：

1. 从托盘退出正在运行的实例，并备份原目录。
2. 用新构建的 `artifacts\app` 替换主程序目录里的文件。
3. 运行 `QMonitor.exe`，或在任务计划程序中运行 `QMonitor Login`。

只更新主界面时不需要重新注册任务。新版构建去掉了调试与版本元数据，读取器哈希可能和已安装版本不同。如需升级读取器，先撤销原任务，请管理员核对、备份并移出旧读取器目录，再重新安装。

### 关闭自启与撤销授权

- 只关自启：在任务计划程序中禁用 `QMonitor Login`，手动启动时仍有温度。
- 撤销两项授权：先退出主界面，再在项目根目录的管理员 PowerShell 中运行：

```powershell
.\Configure-Startup.ps1 -Remove
```

这会注销两个任务，保留受保护的读取器文件，以后可以重新注册。

## 数据从哪里来

| 指标 | 来源 |
| --- | --- |
| CPU、内存 | 系统时间差值、`GlobalMemoryStatusEx` |
| GPU、显存、GPU 温度 | NVML，驱动报告的第一张 NVIDIA 卡 |
| 网络 | 活动的以太网和 Wi-Fi 接口按字节差统计，排除名称或描述含 Virtual 的接口 |
| 磁盘 | PDH `PhysicalDisk` 总计 |
| CPU、主板温度 | [LibreHardwareMonitorLib](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) 0.9.6 + PawnIO；优先封装温度，主板只认明确命名的系统温度 |

KB、MB 等速度单位用十进制，内存容量按 1024 进制换算。

## 已知限制

- 多网卡、VPN 或 Hyper-V 可能影响流量统计。
- 未授权、硬件不支持或缺少传感器驱动的机器上，温度可能不可用。
- 任务栏自动隐藏、全屏或任务栏重建期间，面板可能短暂隐藏；按钮刚移动时，面板位置可能有短暂延迟。
- 打开开始菜单时系统可能暂时不提供按钮坐标。只要任务栏句柄、位置、尺寸和 DPI 都没变，面板会沿用上次确认的空位。

## 开发

- 推送到 `main` 或提交 PR 时，GitHub Actions 会构建主程序和读取器、运行布局测试，并上传打包好的 zip。
- 发版：推送 `v1.2.3` 这样的标签，Actions 会用标签版本号构建、打包并创建 GitHub Release（带 `-` 的标签如 `v1.2.3-beta` 标为预发布，不会推送给应用内更新）。本地构建的版本号是 `0.0.0`。

```powershell
git tag v1.2.3
git push origin v1.2.3
```

- 布局测试：`dotnet run --project tests/LayoutTests.csproj`
- 诊断：`.\artifacts\app\QMonitor.exe --diagnose --sensors` 会在启动后 90 秒内，把传感器值、面板位置、面板和详情图像写入当前目录的 `local\diagnostics`。常规启动不写任何诊断文件。

### 分享构建

只分享新发布的两个目录和需要的脚本。调试符号、快捷方式、诊断记录和旧部署目录都可能带有本机信息。打包当前已提交的源码可以用：

```powershell
git archive --format=zip -o QMonitor-source.zip 'HEAD^{tree}'
```

归档不包含 Git 历史、提交注释或被忽略的本地文件。
