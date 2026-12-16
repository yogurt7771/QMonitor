# QMonitor

Windows 11 主屏任务栏上的四格紧凑曲线。每秒采集一次，保留最近 30 秒。支持本机 x64、.NET 10 Desktop Runtime 和 NVIDIA 显卡。

## 启动

- 打开 `F:\QMonitor\QMonitor.exe`。主界面以当前用户身份运行，网络、磁盘、内存和 NVIDIA 指标无需额外提权。
- 右击面板或托盘图标，选择「启用 CPU 和主板温度（管理员）」并确认 UAC。也可以在程序未运行时使用 `QMonitor.exe --sensors` 或部署目录的「QMonitor（含温度）」快捷方式。只有独立温度进程使用管理员权限。关闭主程序后它随管道断开退出。程序不安装驱动、服务或启动项。
- 悬停在各格上看 30 秒明细。单击托盘图标显示或隐藏，右键可查看传感器状态或退出。程序仅允许运行一个主实例。
- CPU / GPU 与内存 / 显存按百分比展示。第三格上行蓝色上传、橙色下载，下行绿色读取、紫色写入，两行独立缩放。第四格蓝色 CPU、橙色 GPU、绿色主板使用同一摄氏度刻度。缺少的温度显示「—」，不会用 0 或其他传感器替代。
- UI Automation 读取主屏任务栏中开始、应用按钮和托盘的实际范围。优先 276 逻辑像素宽，可压缩至 204；空间不足时移到任务栏左上方。自动隐藏、全屏或任务栏重建期间可能短暂隐藏。布局异步检测，按钮刚移动时可能有短暂延迟。

## 数据来源

系统时间差值与 GlobalMemoryStatusEx 获取 CPU 和物理内存。NVML 使用驱动的首张 NVIDIA 卡，显示利用率、已用显存比例与核心温度。活动以太网和 Wi-Fi 接口按字节差统计，排除名称描述含 Virtual 的接口。多网卡、VPN 或 Hyper-V 可能影响流量统计。磁盘通过 PDH PhysicalDisk 总计采样。速度单位 KB、MB 使用十进制，内存容量按 1024 进制换算。

CPU 与主板温度通过 LibreHardwareMonitorLib 0.9.6 和本机现有 PawnIO 驱动读取。优先封装温度，主板只认明确定名的系统温度。助手使用随机命名、限当前用户、只允许向主程序发送读数的管道。对于未授权、硬件不支持或缺少传感器驱动的机器，温度可能不可用。

## 构建与发布

使用 .NET 10 SDK，在项目根目录运行以下 PowerShell 命令。更新部署前先从托盘退出已有实例，并保留旧部署目录作为备份。

```powershell
dotnet restore QMonitor.csproj --locked-mode
dotnet run --project tests/LayoutTests.csproj
dotnet publish QMonitor.csproj -c Release --no-restore -o F:\QMonitor
.\TemperatureShortcut.ps1 -Directory F:\QMonitor
```

发布目录需要整体保留，包含 runtimes 和依赖 DLL。测试是独立控制台项目，仅验证布局的完整宽度、缩窄、无解三种行为。

从项目根目录运行 `F:\QMonitor\QMonitor.exe --diagnose --sensors` 可在启动后 90 秒内将最新传感器值、面板位置与图表图像写入 `local\diagnostics`。诊断仅用于本地排查，不记录其他窗口内容。常规启动不写诊断文件。
