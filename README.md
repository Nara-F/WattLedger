# WattLedger

**English** · [简体中文](README.zh-CN.md) · [What’s new in 0.6.0](CHANGELOG.md)

**See where your laptop’s battery goes.** Measure a video call, compare apps, or find out how much charge you lost overnight. WattLedger starts recording when you open it. Your history stays on your computer. No account required.

**[Download for Windows](https://github.com/Nara-F/WattLedger/releases/latest/download/wattledger-setup-win-x64.exe)** · **[Download for Ubuntu or Debian](https://github.com/Nara-F/WattLedger/releases/latest/download/wattledger-linux-x64.deb)** · [Portable builds and checksums](https://github.com/Nara-F/WattLedger/releases/latest)

![Overview with live power, remaining charge and today’s energy using sample data](docs/overview-en.png)

## Get started

**Windows 10 or 11 · x64** — Open the installer and choose **Install**. WattLedger opens automatically. Next time, find it in the Start menu. Installation is for your account and needs no administrator rights. The installer is unsigned, so Windows may show an unknown publisher warning. For a [portable copy](https://github.com/Nara-F/WattLedger/releases/latest/download/wattledger-desktop-win-x64.zip), extract the entire ZIP and run `WattLedger.exe`.

**Ubuntu 24.04 or Debian 12/13 · x64** — Run this command in your download folder, then open WattLedger from the applications menu.

```sh
sudo apt install ./wattledger-linux-x64.deb
```

**Upgrading from 0.5.0?** Quit the app from the tray and use the same installer or package type. Replace portable files in their existing folder. Keep the ledger and preferences in place. An installer does not remove separate portable copies.

Unplug your laptop and use it for a few minutes. In **Overview**, watts (W) tell you how fast the battery is draining. Watt-hours (Wh) tell you how much energy you used. Half an hour at 10 W uses 5 Wh.

## How much battery did that call use?

In **Overview**, choose **Select** and drag across the call. Energy use updates below the chart as you drag. Click the time range to enter precise start and end times. Choose **Resume live** to return to the latest readings. [See an example](docs/selection-analysis.png)

## Which apps use the most energy?

Turn on **Settings → Recording and alerts → Record app usage**. After about a minute, open **Applications** and hover over the ring to see each app’s energy and share. Click a tag under an app name or choose **Edit tags** to pick a category or type your own. Select **Group by category** to compare totals.

Estimates can include time on AC power. **Battery equiv.** expresses that energy as a percentage of a full charge. App estimates never add to your ledger total. [See Applications](docs/app-usage.png) · [How estimates work](docs/METHODOLOGY.md#8-application-usage-estimates)

## Was last night’s drain unusual?

Leave WattLedger running on battery before sleep. After wake, open **Sessions** to review the latest sleep. Once you have three qualifying earlier sleeps in the past 30 days, WattLedger can flag unusually high drain. [How sleep comparisons work](docs/standby-analysis.md)

In **30 days**, select a day to see its details. Orange marks incomplete totals. Blank dates have no records. Each session’s battery bar shows the charge left at the end. [Today’s ledger](docs/ledger-today.png) · [30 days](docs/records-month.png)

## Everyday use

- **Keep recording.** Press `Ctrl+,` and enable **General → Start in tray at login**. Hiding to the tray keeps recording. Quitting stops it. On Linux without a tray, minimize the window.
- **Check for updates.** At the bottom of [Settings](docs/settings-en.png), choose **Check for updates**, then **Download and install**. You can cancel during download. WattLedger checks the file size and SHA-256 before installing. Windows Setup reopens the app. Linux packages require system authorization. Choose **Restart now** when prompted. If you’re using 0.5.0, download the newer build from this page once to enable in-app updates.
- **Export or back up.** Export today’s data from **Actions**. For a full backup, open the data folder, quit all recorders, then copy the entire folder.
- **Uninstall.** Use **Settings → Apps** on Windows or run `sudo apt remove wattledger` on Linux. Your history stays on the computer.

Recording and reports work offline. Update checks and downloads contact GitHub. Startup checks are off by default and never start a download. Your ledger is never uploaded. App usage recording is off by default. Regular Windows samples can still include the foreground process name. Review exports before sharing. [Find or delete your data](docs/PRIVACY.md)

[Report a problem](https://github.com/Nara-F/WattLedger/issues/new/choose) · [Chart controls](docs/chart-navigation.md) · [Linux display help](docs/linux-display-backends.md) · [Hardware support](docs/supported-hardware.md) · [CLI and source builds](docs/advanced.md)

Nara-F maintains this independent edition of [dazi9/WattLedger](https://github.com/dazi9/WattLedger) under the original [MIT license](LICENSE).
