# Privacy

WattLedger is designed to work entirely on your machine.

## What it stores

- Battery samples: timestamp, percentage, remaining/full/design capacity, voltage, charge/discharge rate, AC state, optional RAPL power values, brightness, foreground process name, and battery device name. Values unavailable from the platform or hardware remain unavailable rather than fabricated.
- Session summaries: AC/charging/battery/standby segments, duration, energy, average/peak watts.
- Battery-health snapshots: design capacity, full-charge capacity, cycle count, health percentage.
- User interface preferences (`preferences.json`): saved theme (`System` / `Light` / `Dark`), app recording and standby notification preferences, and display language (`System` / `English` / `SimplifiedChinese`).

On Windows, data and preferences are stored in:

```
%LocalAppData%\WattLedger\wattledger.db
%LocalAppData%\WattLedger\preferences.json
```

On Linux, the default database is `$XDG_DATA_HOME/wattledger/wattledger.db` (falling back to `~/.local/share/wattledger/wattledger.db`), and preferences are stored at `$XDG_CONFIG_HOME/wattledger/preferences.json` (falling back to `~/.config/wattledger/preferences.json`). The desktop app and CLI share that platform's database. An explicit `--db` path overrides the default. Unsupported Linux fields such as brightness and foreground process remain unavailable; Linux powercap energy domains (`/sys/class/powercap`) are read only when exposed and readable by the current user without elevated privileges.

## Standby diagnostics

The dashboard and `wattledger standby` may read a narrow time window of the local Windows System log or Linux system journal around a confirmed resume. The [wake hint](standby-analysis.md) is reduced to a category or IRQ and cached in memory. Raw log entries are never saved to the ledger. The comparison always uses local session records.

System notifications are off by default. Enabling them shares the last average wattage, earlier median and sample count with the local notification service. These values may be visible on the lock screen or in notification history.

## Application recording

**Settings → Recording and alerts → Record app usage** is off by default. Enabling it stores per-minute aggregates in the selected local database, including executable names, CPU seconds, process counts, coverage and available energy estimates with their source. Raw process snapshots, command lines and window titles are not stored by this recorder. The preference applies to the desktop for this user, including later launches with a different database. Turning it off flushes the current minute and stops future collection. It does not erase existing rows or change separate foreground-process readings.

The desktop stores manually assigned tags and their executable names in the local preferences file. Each tag replaces the automatic category for that name in the desktop view. **Reset to automatic** removes the saved assignment. The ledger and command-line reports are unchanged.

## Checking for updates

Recording and reports work offline. Choosing **Settings → Check for updates** sends an HTTPS request to `api.github.com/repos/Nara-F/WattLedger/releases/latest`. GitHub receives your IP address and the WattLedger version in the request header. The request contains no ledger entries, device identifiers or app names from your records. Packaged builds can also make this same request once at launch, including a tray launch, if you enable **Check for updates at startup**. This option defaults to off, including for existing installations. A startup check never downloads or installs an update.

If a newer stable version is available, **Download and install** requests the matching installer or portable archive from GitHub and its release asset servers. The file name identifies your operating system and packaging format. Downloads include the current version in the user agent and no ledger data. You can cancel during download.

WattLedger verifies the file size and SHA-256 against GitHub release metadata before installation. The per-user Windows installer handles relaunch. On Debian and Ubuntu, PolicyKit handles authorization and APT may contact configured repositories to resolve dependencies. WattLedger never receives your password. Portable updates replace the executable in its existing directory. Windows keeps the previous portable executable as a backup.

## What it does not do

- No accounts, cloud sync, telemetry, analytics, or crash reporting.
- No kernel driver.
- No reading of documents, browsing history, or personal files.
- No uploading of battery readings, application records, settings or diagnostics.

On Windows, the optional process context is the **foreground process name** (for example, `msedge`) at each sample. It is stored locally and is not tied to window titles, URLs, or document names. The Linux port does not collect foreground-process information.

## Deleting your data

Close WattLedger, then delete:

```
%LocalAppData%\WattLedger\
```

That removes the database, WAL files, and local logs. Exported CSV/JSON/Markdown files are separate and must be deleted by you.

On Linux, remove `$XDG_DATA_HOME/wattledger/` (or `~/.local/share/wattledger/`) and `$XDG_CONFIG_HOME/wattledger/` (or `~/.config/wattledger/`) after closing WattLedger. An explicitly selected `--db` path must be removed separately.

## Diagnostics

`wattledger diag` prints hardware and database information to the terminal. It can include:

- laptop battery device name and manufacturer; Windows diagnostics may also include a serial number if exposed by firmware;
- RAPL counter values;
- database path and row counts.

Review the output before pasting it into a public issue. You can redact serial numbers and device paths.

## Third-party components

- `Microsoft.Data.Sqlite` — MIT
- `SQLitePCLRaw` — Apache-2.0
- `Hardcodet.NotifyIcon.Wpf` — MIT
- `Spectre.Console` — MIT
- `System.Management` — MIT
- `Avalonia` / `Avalonia.Wayland` (pinned patched backend) — MIT
- `NWayland` — MIT
- `Tmds.DBus.Protocol` — MIT

WattLedger does not bundle HWiNFO, MSI Afterburner, or any proprietary sensor SDK.
