# Changelog

All notable changes to WattLedger are documented here. The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and the project follows [Semantic Versioning](https://semver.org/).

## [Unreleased]

## [0.6.0] - 2027-01-01

**Windows x64** · [Installer](https://github.com/Nara-F/WattLedger/releases/download/v0.6.0/wattledger-setup-win-x64.exe) · [Portable ZIP](https://github.com/Nara-F/WattLedger/releases/download/v0.6.0/wattledger-desktop-win-x64.zip)

**Linux x64** · [Ubuntu / Debian package](https://github.com/Nara-F/WattLedger/releases/download/v0.6.0/wattledger-linux-x64.deb) · [Portable ZIP](https://github.com/Nara-F/WattLedger/releases/download/v0.6.0/wattledger-desktop-linux-x64.zip)

### What’s new

- Drag across the power chart for live selection statistics. Long gaps fold into labeled breaks without changing elapsed time or inventing samples.
- Expand a category to see its apps. Search, select matching apps and assign a tag in one operation. Tags stay in local preferences.
- Read net energy without the scrollbar covering the last digit. Sleep details and menus use consistent spacing and selection feedback.
- Check for a stable release at startup if you opt in. Downloads require confirmation. The updater checks the package size and SHA-256 before installation and stops if it detects a changed installation.

**Upgrading from 0.5.0** — Quit the old desktop, including the tray icon. Install the same package type over your current installation. For portable builds, replace the files in the existing folder. Keep your data directory. The Windows installer is unsigned. Starting with 0.6.0, you can download and install future versions from Settings.

### 中文说明

- 拖动选区实时查看统计，长时间无数据的区间会折叠并标出时长。
- 按类别展开应用，搜索后可多选并批量修改标签。标签保存在本机。
- 修复滚动条遮挡净用电数值的问题，统一睡眠详情和菜单样式。
- 新增启动时检查更新，默认关闭，下载前仍需确认。安装前会核验大小和 SHA-256，检测到安装文件变更时会停止更新。

**从 0.5.0 升级** 请先从托盘退出旧版，使用相同类型的安装包覆盖升级。免安装版请替换原目录中的文件，保留数据目录。从 0.6.0 起，可在设置中下载安装后续版本。[中文升级指南](https://github.com/Nara-F/WattLedger/blob/v0.6.0/docs/guide.zh-CN.md#在应用内更新)

## [0.5.0] - 2027-01-01

**Windows x64** · [Install WattLedger](https://github.com/Nara-F/WattLedger/releases/download/v0.5.0/wattledger-setup-win-x64.exe) · [Portable ZIP](https://github.com/Nara-F/WattLedger/releases/download/v0.5.0/wattledger-desktop-win-x64.zip)

**Ubuntu / Debian x64** · [Download the Debian package](https://github.com/Nara-F/WattLedger/releases/download/v0.5.0/wattledger-linux-x64.deb) · [Installation guide](https://github.com/Nara-F/WattLedger/blob/v0.5.0/README.md)

### What’s new

- Check for stable updates at the bottom of Settings. Only a manual check contacts GitHub. You decide when to download and install.
- See remaining charge, live power and today’s energy together. Select a time range to measure a meeting or a work session.
- Hover over the Applications ring to compare energy estimates. The color-coded list doubles as the legend. When counters are unavailable, Device share can estimate usage from concurrent discharge.
- Review daily totals across 30 days. Battery bars now show the charge left at the end of each session.
- Choose whether closing the window hides it in the tray or quits. Enable tray previews in General. Aniterial icons respond to the pointer and respect reduced motion.

Quit WattLedger before installing. Your history and preferences stay in place. Windows may show an unknown publisher warning because the installer is unsigned.

### 中文说明

在设置底部手动检查更新。新版概览集中显示剩余电量、实时功率和今日用电。拖选时段即可查看耗电，悬停圆环可以比较应用用量。近 30 天支持按日查看，每段记录的电量条显示结束时的剩余电量。还可以在设置中选择关闭窗口时隐藏到托盘或退出。

更新前请先退出 WattLedger。安装会保留账本和偏好设置。Windows 安装包尚未签名，系统可能提示发布者未知。[中文安装说明](https://github.com/Nara-F/WattLedger/blob/v0.5.0/README.zh-CN.md)

## [0.4.0] - 2027-01-01

This is the first independent release from [Nara-F/WattLedger](https://github.com/Nara-F/WattLedger), based on [dazi9/WattLedger](https://github.com/dazi9/WattLedger) under the MIT license. It includes the 0.3 history view, application categories, tray preview and packaging fixes.

For Windows x64, extract `wattledger-desktop-win-x64.zip` and run `WattLedger.exe`. For Ubuntu or Debian x64, download `wattledger-linux-x64.deb` and run `sudo apt install ./wattledger-linux-x64.deb`. [中文安装说明](https://github.com/Nara-F/WattLedger/blob/v0.4.0/README.zh-CN.md)

### Changed

- Both desktops use matching time fields, keyboard focus cues, dropdowns, settings controls, tables and preview typography. Enter a time range and press Enter to calculate. Invalid ranges show a nearby explanation.
- Embedded Inter and Noto Sans SC subsets keep dashboard numbers aligned and Chinese labels readable offline. Page and disclosure transitions are brief and leave live readings stable.
- New stable version tags matching the project version publish the tested Windows and Linux downloads automatically with release notes and SHA-256 checksums.

### Added

- Compare the most recent confirmed battery sleep with the median of three to seven earlier sleeps from the last 30 days. See the comparison on the Sessions page or run `wattledger standby --json`.
- Open an elevated reading from Overview and optionally request a desktop notification on resume. Inferred gaps, short sleeps and unreliable energy readings cannot trigger an alert.
- Show a best-effort wake hint from local Windows or Linux system events when available. Raw events are never stored in the ledger.

## [0.3.0]

### Added

- Review the most recent complete sleep interval across midnight and 30 days of daily totals on the Sessions page. Query up to 366 days with `wattledger history --days 90 --json`.
- Navigate between Overview, Applications and Sessions. Use Quick preview, repair stale login settings and opt into application recording in Settings. The Windows desktop can use Energy Meter CPU readings for app estimates.
- Install the Windows desktop from the self-contained ZIP with the optional per-user Start menu installer.

### Fixed

- Distinguish observed suspend/resume pairs from timestamp gaps on both platforms. Mark missing capacity as unavailable, exclude mixed power sources from standby means and clear stale power estimates after gaps.
- Correct the powercap package fallback, make concurrent local deployments exclusive and check versioned Linux packages and offline Wayland sources.

## [0.2.1] - source changes since 0.2.0

### Added

- English / Simplified Chinese desktop language selection with a saved System mode and live chart, ledger, tray and error-context updates.
- Native Wayland pointer-gestures pinch support through a pinned source-built Avalonia backend; fractional wheel and Windows native zoom translation share bounded scaling.
- Per-application CPU usage tracking with PID-reuse protection, minute aggregates stored via additive versioned migrations, and a default 90-day retention policy (`wattledger apps`, `apps-report`, `watch --apps`).
- `app-cpu-share-v1` energy attribution from Linux powercap domains, labelled as an estimate with its model version and energy source in the CLI and both desktop panels; Windows stays resource-usage-only until a matching power source is wired.
- "Apps today" panels on the Windows and Linux dashboards showing recorded CPU time and attributed energy per application.
- A rolling `nightly` prerelease built on every merge to main (checksums included), and a scheduled local auto-deploy that rebuilds and restarts the tray app when main advances.

- Chart boundary status on Windows matching Linux ("At the earliest recorded data", "At the latest recorded data", "All today's data fits; zoom in to pan", "Earlier and later data available").
- Headless chart test covering the new click/drag follow-live rule; state-machine test documenting that drag-origin panning keeps follow-live until the control stops it.

### Changed

- Compact desktop controls: Pan/Select selector, zoom, follow-live and More menu; collapsible manual selection and one Application menu for less frequent actions.
- CSV export neutralizes spreadsheet formula prefixes in text columns and quotes carriage returns.
- Local deploys retry `git fetch` with the proxy bypassed when a configured local proxy is down; nightly prerelease titles include the short commit sha.

- A plain click in pan mode no longer pauses follow-live on either desktop; the first actual drag movement pauses it, and the Windows and Linux charts share this rule.
- Manually entered selection ranges crossing midnight are rejected with an explicit same-day explanation on both desktops (previously Linux rejected them with a generic message and the limitation was undocumented).
- The Linux chart now delegates its viewport, follow-live and selection transitions to the shared `ChartInteractionState`; the platform control only translates pointer/keyboard events and renders the result.
- Daily report boundaries use timezone-aware local midnights, so daylight-saving days are 23 or 25 hours long instead of always 24.

### Fixed

- The theme and language selectors showed the raw record type name instead of their labels.
- Linux test suite fixtures are portable across host platforms (pooled SQLite connections, POSIX-path assumptions, and UI-culture-dependent assertions).
- Windows: the chart no longer rebuilds pens and looks up theme resources on every rendered frame (render assets are cached per layout and frozen); system-preference changes unrelated to appearance no longer re-apply the theme; post-await startup logic stays inside the guarded startup path; logoff/shutdown run the same stop path as an explicit exit; waiting for report/export work on exit is bounded to 5 seconds; `ExitApplication` can no longer skip `Shutdown` when cleanup throws.
- Linux: hover movement only repaints when the hovered sample changes; horizontal wheel panning clamps large deltas the same way zooming does.
- Theme preference saving tolerates unreadable settings files on all platforms and documents the non-atomic overwrite boundary on Unix.
- Daily reports and daily summaries clip sessions at local midnight and prorate duration, energy and capacity values, so a session crossing midnight is no longer counted in full on both days or attributed entirely to its start date.
- `GetSamples(..., maxPoints)` now returns at most the requested number of samples and keeps the first and last points.

## [0.2.0] - 2026-10-24

### Added

- Initial Linux CLI and GNOME desktop packaging, build, and migration documentation.
- Linux battery readings from sysfs with unit conversion and `SleepGap` compatibility; session notes distinguish observed logind suspend/resume pairs from timestamp-inferred gaps, and reports flag unavailable standby energy. See the Linux port plan for scope and validation status.
- Interactive power chart analysis on Linux and Windows: pan, zoom, hover inspection, click/drag selection with statistics, follow-live viewport, keyboard navigation and horizontal-wheel panning; chart math and the interaction state machine are shared in `WattLedger.Desktop` as UI-free code with platform-independent unit tests.
- Shared light, dark and system-following themes across the Linux and Windows desktops.
- Windows sampler startup tests, including tray lease conflict scenarios.
- CI/CD: required `dotnet format` lint gate on `main`, test-only CI jobs per platform, a tag-triggered package workflow (win-x64 CLI/desktop, linux-x64 CLI/desktop, Debian package, SHA-256 checksums) and draft releases with manual publishing.

### Changed

- Repository normalized to `.editorconfig` formatting (LF line endings, no BOM) and pinned with `.gitattributes`.
- CI no longer publishes artifacts on every push; publishing moved to the package workflow (tags or manual dispatch).

### Fixed

- Sampler state and tray startup failures on Windows; Linux chart analysis corrections.
- Report refresh and CSV export are guarded against running during window shutdown.

## [0.1.0] - 2026-10-20

### Added

- Native Windows battery reader via SetupAPI and battery IOCTLs:
  - remaining/full/design capacity in mWh;
  - charge/discharge rate in mW;
  - voltage, power state, and cycle count when exposed.
- Windows `Energy Meter` / RAPL reader for package, CPU, GPU, and DRAM power.
- Energy accounting engine:
  - trapezoidal integration of net battery power;
  - coulomb-counter fallback;
  - AC / charging / battery / Modern Standby session state machine;
  - standby energy from capacity delta across sleep gaps.
- SQLite storage in WAL mode with sample, session, and battery-health tables.
- CLI:
  - `status`, `watch`, `today`, `report`, `export` (CSV/JSON/Markdown), `diag`, `init`;
  - `--db` to use an alternate database.
- WPF tray application:
  - live power, battery, time-left and today cards;
  - daily power/battery chart;
  - session ledger;
  - CSV and Markdown export;
  - open data folder;
  - optional start with Windows;
  - dark title bar and tray icon.
- Documentation:
  - methodology and error sources;
  - privacy statement;
  - supported hardware list;
  - contributing guide, code of conduct, security policy;
  - synthetic demo-data generator (`tools/seed-demo.py`).
- Unit tests for energy integration and session transitions.
- GitHub Actions build/test workflow.

### Known limitations

- System-level accounting only; per-app attribution is planned for v0.2.
- Standby sessions are only reconstructed if WattLedger was running before and after the sleep.
- Some laptop firmware exposes no battery rate or cycle count.
- RAPL / `Energy Meter` availability varies by CPU and firmware.
- Windows x64 only in v0.1.
