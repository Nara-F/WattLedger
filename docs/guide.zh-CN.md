# WattLedger 使用指南

[返回中文首页](../README.zh-CN.md) · [开始记录](../README.zh-CN.md#开始记录) · [反馈问题](https://github.com/Nara-F/WattLedger/issues/new?template=bug_report_zh.md)

## 新版变化

**0.5.0** 将剩余电量、实时功率和今日用电放到概览顶部。想知道一场会议用了多少电，直接在图上取点。想比较应用，把指针移到圆环上。用电记录可以按天回看近 30 天，每段记录的电量条显示结束时的电量。

在「设置 → 通用」选择关闭窗口后隐藏到托盘或退出应用。设置底部会显示当前版本。0.5.0 支持手动检查更新，安装新版前请先退出应用。更新会保留账本与偏好设置。

## 免安装版与校验值

以下链接直接下载最新稳定版文件，适用于 x64 设备。

| 平台 | 安装包 | 桌面免安装版 | 命令行 |
| --- | --- | --- | --- |
| Windows | [安装程序](https://github.com/Nara-F/WattLedger/releases/latest/download/wattledger-setup-win-x64.exe) | [桌面 ZIP](https://github.com/Nara-F/WattLedger/releases/latest/download/wattledger-desktop-win-x64.zip) | [命令行 ZIP](https://github.com/Nara-F/WattLedger/releases/latest/download/wattledger-cli-win-x64.zip) |
| Linux | [Debian / Ubuntu 包](https://github.com/Nara-F/WattLedger/releases/latest/download/wattledger-linux-x64.deb) | [桌面 ZIP](https://github.com/Nara-F/WattLedger/releases/latest/download/wattledger-desktop-linux-x64.zip) | [命令行 ZIP](https://github.com/Nara-F/WattLedger/releases/latest/download/wattledger-cli-linux-x64.zip) |

完整解压桌面 ZIP。Windows 运行 `WattLedger.exe`，Linux 运行 `./WattLedger.Linux`。Windows 命令行版和桌面版的文件名只差大小写，请分开解压。

[下载 SHA-256 校验值](https://github.com/Nara-F/WattLedger/releases/latest/download/checksums.txt)。在下载目录运行对应命令，将结果和校验文件中同名文件的值逐位对照，大小写不影响结果。如果不一致，请停止安装，重新下载同一版本的文件和校验值。

- Windows PowerShell　`Get-FileHash .\wattledger-setup-win-x64.exe -Algorithm SHA256`
- Linux 终端　`sha256sum wattledger-linux-x64.deb`

## 图表操作

| 想做什么 | 操作 |
| --- | --- |
| 查看今天较早的读数 | 选「平移」后向右拖动，或按左右方向键 |
| 放大某段曲线 | 把指针放在那段曲线上滚动滚轮，或按 `+` 和 `-` |
| 算一段时间的耗电 | 选「取点」后拖过这段时间，或展开「选区分析」输入起止时间 |
| 看今天的全貌 | 双击图表或按 `Home` |
| 清除选区 | 图表获得焦点时按 `Esc` |
| 回到最新读数 | 点「恢复实时」或按 `End` |

平移、缩放和取点只会暂停图表跟随，后台仍在记录。图表只显示今天的数据。跨天对照请看[近 30 天](records-month.png)。

## 应用耗电怎么算

开启「记录应用用量」后，WattLedger 优先读取系统提供的能量计数器，再按同一时间段内各应用使用的 CPU 时间分摊。计数器可能包含接电时的能耗。

当天没有可用的计数器估算时，「整机分摊」会按分钟把电池放电量分给同时运行的应用。屏幕、显卡和系统空闲的耗电也可能被计入。缺少读数的时段无法分摊，横线表示缺少估算值。完全没有可用能耗时，可以比较 CPU 时间。

- **圆环占比**用各项估算值之和作分母。小项可能合并显示为灰色，列表仍可分别查看。
- **折合电量**用最近的有效满充容量作分母。若满充容量为 50 Wh，1.5 Wh 就折合 3%。

两种数值都只用于比较。今日账本不会再加一次应用估算值。

## 待机耗电怎么比较

最近一次睡眠和用来对照的历史睡眠都要持续至少 1 小时，睡前和唤醒时都用电池供电，且有可用的剩余能量读数。请保持应用运行，让它接收到睡眠和唤醒事件。仅凭采样中断推断出的间隔无法参与比较。

WattLedger 将本次平均功率与近 30 天内最近 3 至 7 次符合条件的历史睡眠的中位数比较。比中位数高至少 50%，且差值达到 0.30 W，才会提示耗电偏高。想收到系统通知，可以开启「设置 → 记录与提醒 → 待机耗电异常提醒」。通知可能出现在锁屏上。唤醒线索只能帮助判断电脑为何醒来。

## 数据位置与删除方法

| 系统 | 账本与日志 | 偏好设置 |
| --- | --- | --- |
| Windows | `%LocalAppData%\WattLedger\` | 同目录的 `preferences.json` |
| Linux | `~/.local/share/wattledger/` | `~/.config/wattledger/preferences.json` |

Linux 设置了 `XDG_DATA_HOME` 或 `XDG_CONFIG_HOME` 时，以对应目录下的 `wattledger/` 为准。指定 `--db` 后，数据库位于自选路径。桌面端和命令行默认共用 `wattledger.db`。

备份前先在「更多操作」打开数据目录，然后退出桌面端和命令行记录程序，复制完整目录。卸载会保留历史。若要彻底删除，退出所有记录程序后删除上表中的 WattLedger 专用目录。另存的数据库、备份和导出文件需要单独处理。

账本保存在本机。Windows 常规采样可能记录前台进程名。可选的应用用量记录会按分钟保存程序名、CPU 时间和可用的耗电估算。关闭记录后，已有数据仍会保留。分享诊断信息前请检查设备序列号、本机路径和应用名。

只有手动检查更新时才会向 GitHub 请求最新稳定版本。GitHub 会收到 IP 地址和当前 WattLedger 版本。请求不包含账本、应用列表或设备标识。0.5.0 的「查看新版」会在默认浏览器打开发布页。请先手动升级一次，之后可以在应用内更新。

## 在应用内更新

点击「下载并安装」后，应用会从 GitHub 下载与当前平台及安装方式匹配的文件，并核对大小和 SHA-256。下载期间可以取消。校验失败时不会安装，请重新检查更新。

- **Windows 安装版**会退出并启动安装程序，安装完成后自动重新打开。
- **Debian / Ubuntu 安装版**由系统授权窗口确认，再通过 APT 更新。请确保已安装 `pkexec`，桌面环境支持图形授权。应用不会读取系统密码。
- **免安装版**在原目录替换桌面程序。请确保目录可写。Windows 会在同目录保留上一个程序的备份。

出现「立即重启应用」后，可以点击重启，也可以稍后自行退出再打开。更新不改动账本和偏好设置。

## 显示与托盘

Linux 默认自动选择显示方式。Wayland 窗口无法打开时，可在终端运行 `wattledger-desktop --backend=x11`。在 Wayland 会话中，这需要 XWayland。没有图形环境时可使用命令行记录。

没有托盘图标时请最小化窗口。GNOME 46 至 50 需要 AppIndicator 支持。开启「托盘悬停预览」会为当前用户安装随包提供的扩展。如果系统提示，请注销后重新登录。

## 支持的硬件

支持使用标准电池接口的 Windows 10 / 11 及 Ubuntu 24.04、Debian 12 / 13 笔记本。不同机型的固件会影响功率、电池循环次数和分项能耗能否读取。基础读数无需额外内核驱动或管理员权限。

如果能看到电量百分比却没有功率，请运行 `wattledger diag` 检查传感器。Linux 从 `/sys/class/power_supply` 读取电池信息，只有当前用户有权读取时才使用 `/sys/class/powercap` 的能量计数器。

## 命令行与源码

Debian 包已包含命令行工具。Windows 用户请[单独下载命令行版](#免安装版与校验值)，在解压目录打开 PowerShell，将下方的 `wattledger` 换成 `.\wattledger.exe`。

| 用途 | 命令 |
| --- | --- |
| 只读当前状态 | `wattledger status` |
| 查看今日账本 | `wattledger today` |
| 回顾最近一周 | `wattledger history --days 7` |
| 查看待机比较 | `wattledger standby --json` |
| 按类别汇总应用 | `wattledger apps-report --categories` |
| 导出报告 | `wattledger export --format md --output report.md` |

运行 `wattledger watch` 前请先退出正在写同一账本的桌面端。按 `Ctrl+C` 停止记录。

从源码运行需要 Git 和 .NET 10 SDK。先执行 `git clone https://github.com/Nara-F/WattLedger.git`，再执行 `cd WattLedger`。

- Windows　`dotnet run --project src/WattLedger.App`
- Linux　`dotnet run --project src/WattLedger.Linux`

## 项目许可

本项目沿用 MIT 许可证。分发副本或软件的重要部分时，请保留版权声明和许可声明。详见 [MIT 许可证英文原文](../LICENSE)。

[返回中文首页](../README.zh-CN.md)
