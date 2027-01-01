# WattLedger

[English](README.md) · **简体中文** · v0.4.0 · [更新日志](CHANGELOG.md)

**合盖一晚掉了多少电？开视频会议时，电池能撑多久？** WattLedger 在 Windows 和 Linux 笔记本上记录用电情况。打开就开始记录，数据留在本机，无需注册。

**[下载 Windows 安装包（x64）](https://github.com/Nara-F/WattLedger/releases/download/v0.4.0/wattledger-setup-win-x64.exe)** · **[下载 Ubuntu / Debian 安装包（x64）](https://github.com/Nara-F/WattLedger/releases/download/v0.4.0/wattledger-linux-x64.deb)** · [所有下载和校验值](https://github.com/Nara-F/WattLedger/releases/latest)

## 安装和首次使用

**Windows 10 / 11**　双击 `wattledger-setup-win-x64.exe`，点一次 **安装**。安装完成后会自动打开，下次从开始菜单搜索 WattLedger 即可。仅为当前用户安装，无需管理员权限或额外安装 .NET。此安装包未做代码签名，Windows 可能提示发布者未知。

**Ubuntu 24.04 / Debian 12、13**　在下载目录打开终端，执行以下命令，然后从应用菜单打开 WattLedger。

```sh
sudo apt install ./wattledger-linux-x64.deb
```

想先试用？下载 [Windows 免安装 ZIP](https://github.com/Nara-F/WattLedger/releases/download/v0.4.0/wattledger-desktop-win-x64.zip)，完整解压后运行 `WattLedger.exe`。免安装版也会在本机保存记录。

### 打开后先看哪里？

1. 打开 **概览**。如果界面是英文，按 `Ctrl+,`，在 **Appearance → Language** 里选择 **简体中文**。
2. 拔掉电源，照常使用几分钟。绿色曲线显示功率，蓝色虚线显示剩余电量。**W** 表示此刻耗电有多快，**Wh** 表示一段时间里用了多少电。例如，平均功率为 10 W 时，半小时会用掉约 5 Wh。
3. 想看某场会议的耗电量？在图表下方展开 **选区分析**，输入今天的开始和结束时间，按回车。点 **跟随实时** 回到最新读数。

![Windows 概览示例，电池剩余 73%，实时功率 8.45 W，今日用电 16.80 Wh](docs/overview-windows.png)

*截图使用示例数据。* [应用用量](docs/applications.png) · [用电记录](docs/history.png) · [快速预览](docs/quick-preview.png)

## 昨晚的待机耗电正常吗？

睡前拔掉电源，保持 WattLedger 运行，可最小化或放入托盘。唤醒后打开 **用电记录**，查看睡眠时长、耗电量和平均功率。展开 **近 30 天历史** 可以按天对照。

如果暂时没有比较结果，先看最近一条记录。每次睡眠需要持续至少 1 小时，开始和结束时都用电池供电，有可用的电量读数，且应用观察到了睡眠和唤醒事件。近 30 天内有至少 3 次符合条件的历史记录后，才能判断本次耗电是否异常。仅推断出的采样间隔不参与比较。

想在唤醒后收到提醒，可开启 **设置 → 通知 → 待机耗电异常提醒**。唤醒线索能提示电脑为何醒来，无法说明哪个应用在睡眠期间耗电。[了解比较方法](docs/standby-analysis.md)

## 哪些应用用得最多？

在 **设置 → 隐私** 开启 **记录应用用量**，等待约一分钟，再打开 **应用用量**。可以按应用查看，也可以选择 **按类别汇总**。

条形图表示应用占已记录 CPU 时间的比例。耗电量是估算值，受硬件传感器支持情况影响。看到横线表示该项没有可用读数，仍可比较 CPU 时间。屏幕、显卡等部件的耗电难以分给具体应用。

## 常见问题

| 遇到的情况 | 可以这样做 |
| --- | --- |
| 想让它每天自动记录 | 开启 **设置 → 启动 → 登录时启动**。退出应用后，停止期间的数据无法补录。 |
| 曲线停在之前的时间 | 点 **跟随实时**。如果显示“未在记录”，先退出其他正在写入同一账本的程序，再打开 WattLedger。 |
| 功率为负数 | 表示电池正在充电。放电时为正数。 |
| Linux 上没有托盘图标 | 保持窗口打开或最小化。若窗口无法打开，可在终端试用 `wattledger-desktop --backend=x11`。[显示兼容性](docs/linux-display-backends.md) |
| 只想看电量和功率 | 点侧栏的 **快速预览**，按 Esc 关闭小窗。 |

## 导出、更新与卸载

- **导出今天的数据**　打开 **更多操作**，选择 CSV、JSON 或报告。备份完整历史时，先选 **打开数据目录**，退出应用和命令行记录程序，再复制整个数据目录。
- **更新 Windows 版**　从托盘选择 **退出**，运行新版安装包。旧版 `Install.cmd` 和新版安装包使用同一目录 `%LocalAppData%\Programs\WattLedger`。如果从免安装版切换过来，检查 **设置 → 启动** 里的登录启动项。
- **卸载**　退出后，在 Windows 的 **设置 → 应用** 中找到 WattLedger 并卸载。Linux 使用 `sudo apt remove wattledger`。卸载会保留历史和偏好设置。

应用不上传记录。应用用量统计默认关闭，Windows 的常规电池采样仍可能记录前台进程名。分享导出文件和诊断内容前，请检查应用名、设备序列号和本机路径。[数据位置与删除方法](docs/PRIVACY.md)

[反馈问题](https://github.com/Nara-F/WattLedger/issues/new/choose) · [图表操作](docs/chart-navigation.md) · [命令行与源码](docs/advanced.md) · [计算方法](docs/METHODOLOGY.md) · [支持的硬件](docs/supported-hardware.md)

由 Nara-F 独立维护，基于 [dazi9/WattLedger](https://github.com/dazi9/WattLedger)，沿用 [MIT 许可证](LICENSE)。
