# QMonitor

Windows 11 主屏任务栏上的五列监控面板，常驻显示 11 个读数。每秒采集一次，保留最近 30 秒。支持本机 x64、.NET 10 Desktop Runtime 和 NVIDIA 显卡。

## 启动

- 打开主程序目录中的 `QMonitor.exe`。主界面以当前用户身份运行，网络、磁盘、内存和 NVIDIA 指标无需额外提权。
- 配置登录任务后，当前账号登录 8 秒后自动启动。手动打开普通版或「QMonitor（含温度）」快捷方式也会连接已授权的温度助手，无需重复确认 UAC。连接失败时可右击面板或托盘图标，选择「连接温度助手」。
- 悬停在各格上看 30 秒明细。单击托盘图标显示或隐藏，右键可查看传感器状态或退出。程序仅允许运行一个主实例。
- 前四列分别是 CPU / GPU、内存 / 显存、网络上传 ↑ / 下载 ↓、磁盘读 / 写，每个读数下方都有自己的细趋势线。速率单位 B、K、M、G 分别表示每秒字节、千字节、兆字节和吉字节，悬停网络或磁盘可看两列的完整速率单位和详细曲线。末列按 CPU、GPU、主板顺序排列三个温度，标签与下方曲线颜色对应。读数缺失时显示「—」。
- 面板与悬停详情按四舍五入后的整数值显示提示。CPU、GPU、内存和显存占用率均在 85% 起显示橙底、95% 起显示红底。CPU 温度对应 85/95 °C，GPU 80/88 °C，主板 60/75 °C。这些是显示偏好，曲线颜色不变，没有提示音或弹窗。
- 速率数字和单位按未取整的每秒字节数变为绿色、橙色、红色。上传三档为 500 KB/s、2 MB/s、8 MB/s，下载为 1、10、30 MB/s，磁盘读写各为 1、10、100 MB/s。达到阈值即变色，低于首档或缺失时使用普通字色。方向标记和曲线颜色固定。
- UI Automation 读取主屏任务栏中开始、应用按钮和托盘的实际范围。面板按原设计的 110% 显示，优先 303.6 逻辑像素宽，可压缩至 204，空间不足时移到任务栏左上方。自动隐藏、全屏或任务栏重建期间可能短暂隐藏。布局异步检测，按钮刚移动时可能有短暂延迟。
- 嵌入面板跟随 Windows 任务栏窗口层级。打开开始菜单时，系统可能暂时不提供按钮坐标。若任务栏句柄、位置、尺寸和 DPI 均未改变且没有检测到冲突，面板沿用上次确认的空位。系统恢复提供坐标后重新计算。

## 数据来源

系统时间差值与 GlobalMemoryStatusEx 获取 CPU 和物理内存。NVML 使用驱动的首张 NVIDIA 卡，显示利用率、已用显存比例与核心温度。活动以太网和 Wi-Fi 接口按字节差统计，排除名称描述含 Virtual 的接口。多网卡、VPN 或 Hyper-V 可能影响流量统计。磁盘通过 PDH PhysicalDisk 总计采样。速度单位 KB、MB 使用十进制，内存容量按 1024 进制换算。

CPU 与主板温度通过 LibreHardwareMonitorLib 0.9.6 和目标电脑已安装的 PawnIO 驱动读取。优先封装温度，主板只认明确定名的系统温度。助手通过限当前用户的单向管道向主界面发送读数，不接收外部命令，主界面退出后助手自行退出。对于未授权、硬件不支持或缺少传感器驱动的机器，温度可能不可用。

## 登录任务与撤销

Windows 任务计划程序根目录中的 `QMonitor Login` 仅在当前用户登录时以普通权限执行主程序目录中的 `QMonitor.exe --sensors`。`QMonitor Sensors` 没有登录触发器，只允许按需以该账号最高权限运行系统 Program Files 下的 `QMonitor\Sensors\QMonitor.Sensors.exe`。读取器和依赖仅管理员与 SYSTEM 可写，两个任务都不保存密码。安装脚本不会改动系统 UAC、驱动或其他软件的启动项。

仅关闭自启可在任务计划程序中禁用 `QMonitor Login`，保留手动启动时的温度。要撤销两项授权，先退出主界面，再从项目根目录的管理员 PowerShell 运行 `.\Configure-Startup.ps1 -Remove`。这将注销两项任务，保留受保护的读取器文件，后续可重新注册。

## 构建与发布

使用 .NET 10 SDK，在项目根目录运行以下 PowerShell 命令。请使用全新的输出目录，避免混入旧构建文件。更新使用中的部署前，先从托盘退出已有实例，并备份原目录。

```powershell
dotnet restore QMonitor.csproj --locked-mode
dotnet publish QMonitor.csproj -c Release --no-restore
dotnet restore sensors/QMonitor.Sensors.csproj --locked-mode
dotnet publish sensors/QMonitor.Sensors.csproj -c Release --no-restore
```

主程序默认输出到 `artifacts\app`，读取器输出到 `artifacts\reader`。在目标电脑上保留这两个目录和脚本的相对位置。若要指定主程序目录，在第一条发布命令末尾添加 `-o <目录>`，并给下列两个脚本传入相同的 `-Directory <目录>`。读取器始终从脚本旁的 `artifacts\reader` 安装到受保护的系统目录。

- 在目标电脑上运行 `.\TemperatureShortcut.ps1` 可选生成本机快捷方式。请勿将生成的 `.lnk` 一起分发，它可能保存电脑名与绝对路径。
- 如需登录自启和温度助手，在目标电脑的管理员 PowerShell 中运行 `.\Configure-Startup.ps1`。脚本拒绝覆盖已有同名任务或哈希不一致的受保护读取器。新版构建移除调试与版本元数据后，哈希可能与已安装版本不同。仅更新主界面时保留已授权的读取器，无需重新注册任务；如需升级读取器，请先撤销原任务并请管理员核对、备份和移出旧读取器目录，再安装新版本。

## 本地验证与分享

运行 `dotnet run --project tests/LayoutTests.csproj` 验证布局。运行 `.\artifacts\app\QMonitor.exe --diagnose --sensors` 会在启动后 90 秒内将传感器值、面板位置与图表图像写入当前目录的 `local\diagnostics`。常规启动不写诊断文件。

分享构建时仅使用新发布的两个目录和需要的脚本。调试符号、快捷方式、诊断记录和旧部署目录都可能带有本机信息。分享当前已提交的源码时可用 `git archive --format=zip -o QMonitor-source.zip 'HEAD^{tree}'`，归档不包含 Git 历史、提交注释或被忽略的本地文件。
