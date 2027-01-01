# WattLedger

[English](README.md) · **简体中文** · [0.6.0 更新内容](docs/guide.zh-CN.md#新版变化)

**看看笔记本的电都用在了哪里。** 一场会议用了多少电，昨晚合盖后掉了多少，打开 WattLedger 就能开始记录。支持 Windows 和 Linux，无需注册，账本留在本机。

**[下载 Windows 版](https://github.com/Nara-F/WattLedger/releases/latest/download/wattledger-setup-win-x64.exe)**　·　**[下载 Ubuntu / Debian 版](https://github.com/Nara-F/WattLedger/releases/latest/download/wattledger-linux-x64.deb)**　·　[免安装版与校验值](docs/guide.zh-CN.md#免安装版与校验值)

![概览中的实时功率、电池电量和今日用电，使用示例数据](docs/desktop-overview.png)

## 开始记录

**从 0.5.0 升级** 请先从托盘退出旧版，使用相同类型的安装包覆盖升级。免安装版请替换原目录中的文件，保留账本与设置。安装程序不会清理单独解压的其他副本。[升级说明](docs/guide.zh-CN.md#在应用内更新)

**Windows 10 / 11 · x64**　打开安装包，点击「安装」。安装完成后会自动打开，下次从开始菜单启动。仅为当前用户安装，无需管理员权限。安装包尚未签名，Windows 可能提示发布者未知。也可以[下载免安装版](https://github.com/Nara-F/WattLedger/releases/latest/download/wattledger-desktop-win-x64.zip)，完整解压后运行 `WattLedger.exe`。

**Ubuntu 24.04 / Debian 12、13 · x64**　在下载目录运行以下命令，然后从应用菜单打开 WattLedger。

```sh
sudo apt install ./wattledger-linux-x64.deb
```

拔掉电源，照常使用几分钟。**概览**中的 W 表示此刻耗电有多快，Wh 表示一段时间用了多少电。比如平均功率为 10 W，半小时就会用掉 5 Wh。

## 一场会议用了多少电？

在**概览**选「取点」，沿曲线拖过会议时段，图表下方的用电数据会随选区更新。点击时间范围可输入精确的起止时间。点「恢复实时」回到最新读数。[查看选区示例](docs/selection-analysis.png)

## 哪些应用最耗电？

在**设置 → 记录与提醒**开启「记录应用用量」。约一分钟后打开**应用用量**，将鼠标移到圆环上查看各应用的耗电和占比。点击应用名下的标签，或点「编辑标签」，即可选择已有分类或输入自定义标签。勾选「按类别汇总」查看各类应用的合计。

应用耗电是估算值，可能包含接电期间的用量。「折合电量」表示这部分能量占满充容量的比例。估算值不会重复计入账本。[查看应用用量](docs/app-usage.png) · [了解估算方法](docs/guide.zh-CN.md#应用耗电怎么算)

## 昨晚待机掉电正常吗？

睡前拔掉电源，保持 WattLedger 运行。唤醒后打开**用电记录**，查看最近一次睡眠。近 30 天内有至少 3 次符合条件的历史睡眠后，就能对比这次耗电是否偏高。[了解待机比较](docs/guide.zh-CN.md#待机耗电怎么比较)

在「近 30 天」点选一天查看详情。橙色表示记录不完整，空白表示没有记录。每段记录的电量条显示结束时的剩余电量。[今日账本](docs/ledger-today.png) · [近 30 天](docs/records-month.png)

## 日常使用

- **持续记录**　按 `Ctrl+,` 打开设置，在「通用」开启「登录时在托盘启动」。隐藏到托盘后会继续记录，退出应用后停止。Linux 没有托盘时，请最小化窗口。
- **检查更新**　在[设置底部](docs/settings-linux.png)点击「检查更新」。发现新版后，选择「下载并安装」。下载时可以取消，校验通过后才会安装。Windows 安装版会退出并重新打开，Linux 系统包会请求系统授权。其他版本按提示重启应用。使用 0.5.0 的用户请先从本页顶部下载一次新版。
- **导出与备份**　在「更多操作」导出今天的数据。要备份完整历史，先打开数据目录，退出所有记录程序，再复制整个目录。
- **卸载**　在 Windows「设置 → 应用」卸载，或在 Linux 运行 `sudo apt remove wattledger`。卸载会保留你的账本。

记录和分析可离线使用。检查和下载更新会联系 GitHub，不会上传账本。「启动时自动检查更新」默认关闭，开启后也需手动确认下载。应用用量记录默认关闭，Windows 常规采样仍可能记录前台进程名。分享导出文件前请检查内容。[数据位置与删除方法](docs/guide.zh-CN.md#数据位置与删除方法)

[反馈问题](https://github.com/Nara-F/WattLedger/issues/new?template=bug_report_zh.md) · [图表操作](docs/guide.zh-CN.md#图表操作) · [Linux 显示兼容性](docs/guide.zh-CN.md#显示与托盘) · [支持的硬件](docs/guide.zh-CN.md#支持的硬件) · [命令行与源码](docs/guide.zh-CN.md#命令行与源码)

由 Nara-F 独立维护，基于 [dazi9/WattLedger](https://github.com/dazi9/WattLedger)，沿用 [MIT 许可证](docs/guide.zh-CN.md#项目许可)。
