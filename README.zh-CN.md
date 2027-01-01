# WattLedger

[English](README.md) · **简体中文**

**面向 Windows 和 Linux 笔记本的本地能量账本。**

本项目由 Nara-F 独立维护，基于 [dazi9/WattLedger](https://github.com/dazi9/WattLedger)，沿用原项目的 [MIT 许可证](LICENSE)。

WattLedger 记录电池实际输出了多少能量，将活跃使用与睡眠分开，在硬件支持时把系统功率拆成 package / CPU / GPU / DRAM，并保存长期的电池健康历史。基础电池读数不需要内核驱动或管理员权限，不联网，也不含遥测。

当前源码：**0.4.0** · [更新日志](CHANGELOG.md) · [Releases](https://github.com/Nara-F/WattLedger/releases)

## 安装与查看历史

从[最新稳定版](https://github.com/Nara-F/WattLedger/releases/latest)下载适合你系统的安装包，无需安装 SDK。

- **Windows x64**　解压 `wattledger-desktop-win-x64.zip` 后打开 `WattLedger.exe`。也可退出程序后运行 `Install.cmd`，安装到当前用户的 `%LocalAppData%\Programs\WattLedger` 并创建开始菜单快捷方式。更新时同样操作。删除程序和快捷方式会保留账本。
- **Ubuntu / Debian x64**　下载 `wattledger-linux-x64.deb`，在下载目录运行 `sudo apt install ./wattledger-linux-x64.deb`，然后从应用菜单启动。

进入**用电记录**，可查看最近一次完整睡眠或采样间隔。展开**近 30 天历史**查看每日总量。跨午夜的能量按时长分摊到各天，完整记录只供对照，不重复相加。命令行使用 `wattledger history --days 7`，加 `--json` 获取结构化数据，天数范围为 1 至 366。

## 昨晚的待机耗电比平常高吗？

睡眠前后保持 WattLedger 运行。从 0.4 开始，软件将最近一次已确认的电池供电睡眠与近 30 天内最多 7 次符合条件的历史睡眠比较。积累至少 3 次历史记录后，概览会提示异常耗电。打开**用电记录**查看比较结果和可用的唤醒线索，或在命令行运行 `wattledger standby --json`。

需要系统提醒时，在**设置 → 通知 → 待机耗电异常提醒**中开启，默认关闭。唤醒线索只能帮助判断设备为何醒来，无法据此认定谁消耗了电量。详见[比较方法](docs/standby-analysis.md)。

![Linux 桌面端的待机耗电分析和用电记录（合成数据）](docs/standby.png)

[概览](docs/desktop-overview.png) · [Windows 用电记录](docs/history.png) · 均为合成演示数据

展开「选区分析」，输入 HH:mm 或 HH:mm:ss 格式的时间，按回车计算。两个桌面端均内置[离线字体](src/WattLedger.Desktop/Fonts/README.md)。Windows 遵循系统动画设置。Linux 启动时读取 GNOME 动画偏好，也可在启动前设置 `WATTLEDGER_REDUCE_MOTION=1` 关闭新增的过渡效果。

## 为什么还要另一个电池工具？

Windows 只显示一个百分比，`powercfg /batteryreport` 只给静态快照。HWiNFO 和 MSI Afterburner 是优秀的传感器面板，但它们不是电池账本：它们回答不了“今天的 Wh 都去哪了”，也回答不了“待机一夜掉了多少电”。

WattLedger 刻意做得窄：

- **实时功率**：电池放电 / 充电功率、电压、剩余能量、预计剩余时间。
- **能量核算**：对电池功率做梯形积分，并用电池剩余容量计数器校准。
- **会话账本**　显示接电、充电、电池、已确认睡眠和推断间隔的起止电量、时长、Wh 和平均功率。
- **硬件拆分**：在支持的 Intel / AMD 机器上，用 Windows Energy Meter（RAPL）计数器读取 package、CPU、GPU 和 DRAM 功率。
- **电池健康**：设计容量、满充容量、循环次数和保存的健康历史。
- **长期历史**：SQLite，本地保存，可导出 CSV、JSON 或 Markdown。
- **桌面端 + CLI**：Windows 用 WPF 仪表盘，Linux 用 Avalonia 桌面端，另有一个可脚本化的命令行工具。
- **英文与简体中文界面**：在「设置 → 外观」中选择 System、English 或 简体中文；System 跟随系统语言，选择会保存。

### 对比

| 工具 | 实时功率 | 长期账本 | 待机核算 | 按应用能耗 | 免驱动 / 管理员 |
|---|---|---|---|---|---|
| Windows 设置 / battery report | 部分 | 否 | 部分 | 较新版本 | 是 |
| HWiNFO64 | 是 | 仅 CSV | 手动 | 否 | 部分 |
| MSI Afterburner | 偏重 GPU | 否 | 否 | 否 | 是 |
| Powir | 否 | 电池报告 | 否 | 否 | 是 |
| Watt's Left | 是 | 30 分钟 | 否 | 否 | 是 |
| **WattLedger** | **是** | **是** | **是** | 按 CPU 占比估算 | **是** |

第三方工具的信息来自其公开文档；使用前请核对当前版本。

## 系统要求

- Windows 10 或 11，x64。
- Ubuntu 24.04 或 Debian 12 / 13，x64。GNOME 是已测试桌面；其他桌面需要安装 [Linux 显示后端](docs/linux-display-backends.md) 中列出的原生库。
- 从源码构建需要 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)。
- 笔记本电池提供受支持的 Windows 电池接口，或 Linux sysfs 电池条目。

Linux 桌面支持原生 Wayland（实验性）和 X11。自动选择会在 Wayland 会话中优先使用 Wayland；X11 / XWayland 兼容使用 `--backend=x11`。托盘图标可选，需要 StatusNotifier / AppIndicator 宿主；没有宿主时保持应用窗口打开。

基础电池读数不需要管理员权限或内核驱动。Linux 传感器可用性取决于可读的内核 sysfs 接口。

## 从源码运行

Windows 上，在 PowerShell 或终端中：

```sh
git clone https://github.com/Nara-F/WattLedger.git
cd WattLedger

dotnet build WattLedger.slnx -c Release

# 单次状态
dotnet run --project src/WattLedger.Cli -- status

# 持续记录（Ctrl+C 停止）
dotnet run --project src/WattLedger.Cli -- watch

# 今天的账本
dotnet run --project src/WattLedger.Cli -- today

# JSON / Markdown / CSV 导出
dotnet run --project src/WattLedger.Cli -- export --format md --output report.md
dotnet run --project src/WattLedger.Cli -- export --format csv --output samples.csv

# 硬件 / 数据库诊断
dotnet run --project src/WattLedger.Cli -- diag

# 桌面端（托盘 + 仪表盘）
dotnet run --project src/WattLedger.App
```

Linux 上使用平台专用解决方案和桌面项目：

```sh
dotnet build WattLedger.Linux.slnx -c Release
dotnet run --project src/WattLedger.Cli -- status
dotnet run --project src/WattLedger.Linux
```

Linux 桌面接受 `--db <path>`、`--tray` 和 `--backend auto|wayland|x11`。省略命令行参数时，`WATTLEDGER_BACKEND` 提供默认值。原生库、回退行为和当前限制见 [Linux 显示后端](docs/linux-display-backends.md)。数据默认写入 `$XDG_DATA_HOME/wattledger`（或 `~/.local/share/wattledger`）。

`wattledger status` 只读传感器：不创建数据库、不记录采样，也不取得采样器的写入租约；桌面端或 `watch` 正在记录时仍可使用。桌面端的 `--db` 路径在启动时会转为绝对路径，因此开启登录自启动后仍使用同一个数据库。如果另一个采样器占用了数据库，Windows 应用即使以 `--tray` 启动也会报告启动失败并显示 `NOT RECORDING`。

## 图表操作

图表按实际采样时间展开，绿色为带符号功率，蓝色虚线为电池百分比。正功率表示放电，负功率表示充电，实时卡片和托盘提示使用同一方向。

- **缩放**：在图上滚动滚轮、在精密触控板上捏合、使用 Ctrl + 滚轮、**+/−** 按钮或按键；**Fit today**、双击或 Home 显示今天已加载的范围。
- **平移**：在 **Pan** 模式下左键拖动图表。Shift + 拖动或中键拖动可临时平移；方向键和横向滚动也可平移。
- **选择**：切到 **Select** 后在采样点之间拖动，或在 From / To 输入本地时间（`HH:mm:ss`）并点击 **Calculate**。**Fit selection** 放大到该区间；Escape 清除选区。
- **跟随**：按 End 或 **Follow live**。拖动或导航会暂停跟随。
- **查看**：悬停显示原始采样的时间、功率和电量。

原生 Wayland 捏合使用随包构建的 Avalonia 补丁后端，需要 compositor 暴露 pointer gestures。X11 / XWayland 保留滚轮、Ctrl + 滚轮、按钮和键盘缩放。

图表绘制会把采样点压缩到可用像素，但保留每个像素列的极值；区间计算始终使用原始采样，而不是压缩后的曲线。

范围统计是功率估算，和经过容量校准的账本合计是两套口径。缺失功率、超过 60 秒的间隔，以及已记录的睡眠缺口（包括已确认的短睡眠）不参与积分；平均功率只使用有覆盖的秒数。没有可用功率的区间显示为不可用。

报告和导出在后台运行。图表历史增量加载，窗口隐藏或最小化时推迟报告 / 图表刷新，恢复后补齐。

## Linux 电池读数

Linux 电池值来自内核 sysfs，并从微单位转换为 WattLedger 内部的 mWh、mW 和 mV。缺失的 sysfs 值保持不可用。`power_now` 缺失或为零时，回退到可用的 `current_now` 和电压。电池没有可用功率时，用容量变化估算能量；量化步长和固件更新频率会让短区间看起来为零。

Linux 在权限允许时读取 powercap 能量计数器，不采集屏幕亮度或前台进程。睡眠事件来自 logind。

基础实时读数和界面启动已在 Ubuntu 24.04.5 GNOME 上检查。具体机型的传感器覆盖和睡眠行为见 [硬件支持](docs/supported-hardware.md)，后端设计见 [Linux 显示后端](docs/linux-display-backends.md)。

## 数据存放位置

Windows 桌面端和 CLI 共用同一个数据库：

```text
%LocalAppData%\WattLedger\wattledger.db
```

Linux 默认数据库为 `$XDG_DATA_HOME/wattledger/wattledger.db`，未设置时为 `~/.local/share/wattledger/wattledger.db`。两个平台都接受 `--db` 指定位置。

复制或删除数据库前，先退出桌面端和 `watch`。备份时复制整个数据目录，包括仍存在的 `-wal` 和 `-shm` 文件；需要在线备份时使用 SQLite 的备份接口。删除文件即可重置历史；想保留时先导出。

## 演示数据

本 README 的截图来自合成数据，不是真实用户的历史：

```sh
python tools/seed-demo.py --db demo.db
dotnet run --project src/WattLedger.App -- --db demo.db
```

脚本默认拒绝写入名为 `wattledger.db` 的数据库，除非加 `--force`。

## 自包含构建

Linux x64：

```sh
dotnet publish src/WattLedger.Cli -c Release -r linux-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/cli-linux-x64
dotnet publish src/WattLedger.Linux -c Release -r linux-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/desktop-linux-x64
bash tools/package-linux.sh artifacts/cli-linux-x64 artifacts/desktop-linux-x64 artifacts/wattledger-linux-x64.deb
```

Windows x64，在 PowerShell 中：

```powershell
dotnet publish src/WattLedger.Cli -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/cli-win-x64
dotnet publish src/WattLedger.App -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/desktop-win-x64
```

Debian 打包脚本需要 `dpkg-deb` 和 Python 3，生成 `amd64` 包。Linux 构建仍需要 [Linux 显示后端](docs/linux-display-backends.md) 中列出的图形、字体和显示库。

## 工作原理

```text
Windows battery IOCTL + Energy Meter/RAPL ─┐
Linux sysfs battery + logind events ───────┼─> sampler / session tracker
Windows power events ──────────────────────┘            │
                                                       ▼
                                            SQLite (local WAL database)
                                                       │
                                  ┌────────────────────┴───────────────────┐
                                  ▼                                        ▼
                          CLI reports/exports                    WPF / Avalonia desktops
```

- **电池**：Windows 上用 SetupAPI 枚举，并通过 `IOCTL_BATTERY_QUERY_STATUS` / `IOCTL_BATTERY_QUERY_INFORMATION` 读取 mWh、mW、mV、设计容量、满充容量和循环次数；Linux 读取 sysfs。
- **系统功率**：电池放电率是基准。Intel / AMD 机器上，Windows Energy Meter 性能计数器无需驱动即可提供 package、CPU、GPU 和 DRAM 功率。
- **能量**：对每个采样区间的净电池功率做梯形积分；固件不提供速率时回退到剩余容量变化。
- **睡眠与间隔**　Windows 和 Linux 均区分成对的睡眠及恢复事件与超过 60 秒的采样中断。只有时间戳的间隔和旧版 `ModernStandby` 记录均标为推断。容量缺失时显示不可用，JSON 请检查 `HasEnergy`。
- **存储**：SQLite WAL 模式，每个采样一行、每个会话一行、每天一个健康快照。

公式和边界情况见 [docs/METHODOLOGY.md](docs/METHODOLOGY.md)。

## 项目结构

```text
src/WattLedger.Core/      原生读取、能量引擎、SQLite、报告
src/WattLedger.Desktop/   共享的无 UI 图表数学 / 状态、仪表盘加载、主题偏好
src/WattLedger.Cli/       可脚本化 CLI（status / watch / today / history / apps / export / diag）
src/WattLedger.App/       Windows WPF 托盘应用与仪表盘
src/WattLedger.Linux/     Linux Avalonia 桌面应用
tests/                    积分与会话状态单元测试
docs/                     方法、隐私、硬件与平台说明
```

核心库不依赖 UI；CLI 和两个桌面端都是同一引擎的轻客户端。共享图表数学和交互状态位于 `WattLedger.Desktop`。

## 隐私

WattLedger 按本地优先设计：

- 不建立网络连接；
- 没有账户或遥测；
- 没有后台云同步。

本地数据包括 SQLite 数据库、偏好设置、SQLite WAL / SHM 文件、日志、登录自启动项和 .NET 解压缓存。不收集文档内容、窗口标题或网址。Windows 会在采样中记录前台进程名；Linux 不采集。`wattledger diag` 可能包含设备名、路径、行数和固件序列号，分享前请检查。

详见 [docs/PRIVACY.md](docs/PRIVACY.md)。

## 路线图

- **0.1**：Windows 能量账本、托盘应用、CLI、CSV / JSON / Markdown 导出、电池健康。
- **0.2.x**：共享图表导航与统计、主题、日边界安全报告、原生 Wayland 后端、精密触控板捏合、英文 / 简体中文界面。
- **0.3**　用电记录页展示完整跨夜记录和近 30 天历史。
- **0.4**　个人待机耗电基线、唤醒线索与可选系统提醒。
- **后续**　多日图表浏览、更多打包方式与架构、标准化电池放电测试。

## 限制

- 电池固件采样粒度粗：有些机器按 1% 步进更新容量，功率读数也有噪声。WattLedger 显示硬件实际提供的数据，并区分测量值与估算值。
- 有些笔记本不提供放电率，此时使用剩余容量回退。
- RAPL / Energy Meter 的可用性因 CPU 和固件而异。`wattledger diag` 会显示你的机器暴露了哪些值。
- 原生 Wayland 捏合取决于 compositor 是否暴露 pointer gestures；X11 / XWayland 保留滚轮、Ctrl + 滚轮、按钮和键盘缩放。
- Windows 精密触控板手势取决于设备和 Windows 实际传递的输入；滚轮、Ctrl + 滚轮、按钮和键盘缩放始终可用。
- 应用能耗按观测到的 CPU 时间占比估算。屏幕、存储、GPU 等功耗不能精确归到单个应用。
- 应用关闭期间没有采样，无法重建整段睡眠。建议让桌面端保持运行。单独的 CLI 采集器只能推断采样间隔。
- Windows 主要在 MECHREVO WUJIE（Intel Core Ultra 5 226V，Windows 11 build 26200）上测试。Linux 启动已在 Ubuntu 24.04.5 GNOME 上检查。其他机型见 [硬件支持](docs/supported-hardware.md)，欢迎提交报告。

## 贡献

欢迎贡献。请先阅读 [CONTRIBUTING.md](CONTRIBUTING.md)。提交 bug 时请附上：

```sh
dotnet run --project src/WattLedger.Cli -- diag
```

以及笔记本型号和 Windows 版本。未经检查，不要上传个人数据库文件。

## 许可证

MIT。参见 [LICENSE](LICENSE)。

## 按类别查看应用用量

在「设置 → 隐私」中开启「记录应用用量」（默认关闭）。下一个整分钟后，运行 `wattledger apps-report --categories` 或在两端桌面的「应用用量」勾选「按类别汇总」。悬停可查看组内成员。两个视图都包含全部已记录应用。蓝条表示该行占今日已记录 CPU 时间的比例，计算时也包含缺少能耗读数的应用。分类仅依据可执行文件名，未识别项归到「其他」。

桌面端使用 Windows Energy Meter 的 CPU 域或可读的 Linux powercap 计数器，按 CPU 时间占比估算 Wh。硬件不支持时仍能比较 CPU 时间。独立的命令行采集器 `wattledger watch --apps` 在两端都能记录 CPU 时间，仅在 Linux 上采集能耗。请勿对同一数据库同时运行两个采集器。横线表示没有估算，部分估算表示有采样时段未覆盖。这些数字不会加入实测电池总量。

## 托盘行为

再次启动 WattLedger 可唤回已运行的窗口。两个桌面端的托盘菜单都展示最新电量和采样异常，支持单击的托盘宿主可直接打开预览，Windows 双击可返回主窗口。再次以 --tray 启动时，已运行的窗口保持原状。Linux 仅在 StatusNotifier 确认存在托盘宿主后隐藏窗口。面板或总线消失时，隐藏的窗口会恢复。

从侧栏打开的「快速预览」可以保留在桌面上。从托盘打开的预览会在失去焦点时收起。小窗跟随实时采样更新，不加载整份报告，也不会启动第二个采样器。按 Esc 关闭小窗，或选择「打开 WattLedger」返回主界面。

## 设置

点击侧栏或托盘菜单的「设置」，或按 **Ctrl+,**，即可调整外观、启动和隐私偏好。修改立即生效，按 Esc 或点「完成」可返回上一个页面。导出与打开数据目录在「更多操作」中。窗口较窄时，侧栏自动折叠成图标。

[Windows 概览](docs/overview-windows.png) · [应用用量](docs/applications.png) · [设计核对表](docs/desktop-design.md) · [Windows 设置](docs/settings-windows.png) · [Linux 设置](docs/settings-linux.png) · [快速预览](docs/quick-preview.png) · [能耗估算方法](docs/METHODOLOGY.md#8-application-usage-estimates)

### 登录时自动启动

自启仅为当前用户注册，由你主动开启。登录后会尝试以托盘模式运行。程序移动、数据库路径或 Linux 显示后端发生变化时，可修复或移除旧启动项。Windows 使用当前用户的 Run 注册项，系统「启动应用」仍可能单独禁用它。Linux 使用 XDG 自启文件并识别 Hidden 和 GNOME 禁用标记。没有托盘宿主时主窗口保持可见。
