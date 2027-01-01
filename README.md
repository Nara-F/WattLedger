# WattLedger

**English** · [简体中文](README.zh-CN.md) · v0.4.0 · [What's new](CHANGELOG.md)

**How much battery did your laptop lose overnight? How much did that video call use?** WattLedger tracks battery use on Windows and Linux laptops from the moment you open it. Your history stays on your computer. No account required.

**[Download for Windows x64](https://github.com/Nara-F/WattLedger/releases/download/v0.4.0/wattledger-setup-win-x64.exe)** · **[Download for Ubuntu or Debian x64](https://github.com/Nara-F/WattLedger/releases/download/v0.4.0/wattledger-linux-x64.deb)** · [All downloads and checksums](https://github.com/Nara-F/WattLedger/releases/latest)

## Get started

**Windows 10 or 11** — Open `wattledger-setup-win-x64.exe` and select **Install**. WattLedger opens automatically. Next time, search for it in the Start menu. The installer works for your account without administrator rights and includes the .NET runtime. It is unsigned, so Windows may show an unknown publisher warning.

**Ubuntu 24.04 or Debian 12/13** — Open a terminal in your download folder, run the command below, then launch WattLedger from the applications menu.

```sh
sudo apt install ./wattledger-linux-x64.deb
```

Prefer to try it first? Extract the entire [Windows portable ZIP](https://github.com/Nara-F/WattLedger/releases/download/v0.4.0/wattledger-desktop-win-x64.zip) and run `WattLedger.exe`. The portable app also saves your history locally.

### Your first few minutes

1. Open **Overview**. To switch languages, press `Ctrl+,` and choose **Appearance → Language**.
2. Unplug your laptop and use it for a few minutes. The green line shows power in **watts (W)**. The dashed blue line shows battery percentage. **Watt-hours (Wh)** tell you how much energy you used. Drawing 10 W for half an hour uses 5 Wh.
3. To check a meeting, expand **Selection analysis** below the chart. Enter today's start and end times and press Enter. Choose **Follow live** to return to the latest readings.

![Overview on Windows showing 73% remaining, 8.45 W of live power and 16.80 Wh used today](docs/overview-windows.png)

*Sample data shown in Simplified Chinese. The app also supports English.* [Applications](docs/applications.png) · [Sessions](docs/history.png) · [Quick preview](docs/quick-preview.png)

## Did my laptop lose more power than usual overnight?

Unplug it and keep WattLedger running through sleep. You can minimize it or leave it in the tray. After waking, open **Sessions** to see the duration, energy used and average power. Expand **30-day history** to compare days.

If you don't see a comparison yet, check the latest interval. Each sleep needs to last at least one hour, with battery power and reliable readings at both ends. WattLedger must observe the sleep and wake events. It needs at least three earlier qualifying sleeps within 30 days to establish what's typical. Inferred gaps don't count.

For optional notifications, turn on **Settings → Notifications → Standby drain alerts**. A wake hint may explain why the laptop woke up. It cannot identify what consumed the energy. [How the comparison works](docs/standby-analysis.md)

## Which apps used the most CPU time?

Enable **Settings → Privacy → Record app usage**. Wait a full minute, then open **Applications**. Compare individual apps or select **Group by category**.

Bars show each app's share of recorded CPU time. Energy estimates depend on hardware counters. A dash means the estimate is unavailable. You can still compare CPU time. Screen and GPU energy are difficult to assign to specific apps.

## Common questions

| What happened? | What to do |
| --- | --- |
| I forget to open WattLedger. | Enable **Settings → Startup → Start at login**. The app can't recover readings from before it started. |
| The graph stopped moving. | Choose **Follow live**. If you see **NOT RECORDING**, quit any other recorder using the same database and reopen WattLedger. |
| Power is negative. | Your battery is charging. Positive readings mean it's discharging. |
| I can't find the Linux tray icon. | Leave the window open or minimized. If the window won't open, try `wattledger-desktop --backend=x11`. [Linux display help](docs/linux-display-backends.md) |
| I only need a small battery display. | Choose **Quick preview** in the sidebar. Press Esc to dismiss it. |

## Export, update or uninstall

- **Export today's readings** from **Actions** as CSV, JSON or a report. For a full backup, choose **Open data folder**, quit the app and any command-line recorder, then copy the entire folder.
- **Update on Windows** by choosing **Quit** in the tray and running the new installer. It uses the same `%LocalAppData%\Programs\WattLedger` folder as the earlier `Install.cmd`. If you switched from a portable copy, check **Settings → Startup** for a login shortcut that needs repair.
- **Uninstall** after quitting the app. Find WattLedger under **Settings → Apps** on Windows, or run `sudo apt remove wattledger` on Linux. Your history and preferences stay on the computer.

WattLedger doesn't upload your records. App usage recording is off by default. On Windows, regular battery samples can still include the foreground process name. Review app names, device serial numbers and local paths before sharing exports or diagnostics. [Find or delete your data](docs/PRIVACY.md)

[Report a problem](https://github.com/Nara-F/WattLedger/issues/new/choose) · [Chart controls](docs/chart-navigation.md) · [CLI and source builds](docs/advanced.md) · [Calculations](docs/METHODOLOGY.md) · [Supported hardware](docs/supported-hardware.md)

Nara-F maintains this independent edition of [dazi9/WattLedger](https://github.com/dazi9/WattLedger) under the original [MIT license](LICENSE).
