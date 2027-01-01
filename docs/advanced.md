# Command line and source builds

[Desktop guide](../README.md) · [简体中文](../README.zh-CN.md) · [Contributing](../CONTRIBUTING.md)

## Run the CLI without a development environment

The Ubuntu and Debian package includes the CLI. For Windows, extract the [Windows CLI ZIP](https://github.com/Nara-F/WattLedger/releases/latest/download/wattledger-cli-win-x64.zip) **into its own folder**. Windows treats the CLI and desktop executable names as identical. In PowerShell, replace `wattledger` in the examples below with `.\wattledger.exe` from the CLI folder.

| Task | Command |
| --- | --- |
| Check a battery reading without writing a sample | `wattledger status` |
| Read today's ledger | `wattledger today` |
| See seven days of records (1–366 supported) | `wattledger history --days 7` |
| Inspect the latest sleep comparison | `wattledger standby --json` |
| Group recorded apps | `wattledger apps-report --categories` |
| Export a report | `wattledger export --format md --output report.md` |
| Check sensor coverage | `wattledger diag` |

Only one recorder can write to a database. Quit the desktop before starting `wattledger watch`. Stop with Ctrl+C. Pass `--apps` to record application CPU usage as well. CLI energy estimates use Linux powercap. For confirmed sleep events or Windows per-app energy estimates, keep the desktop running instead. Review paths and serial numbers before sharing diagnostics.

## Desktop options

Press `Ctrl+,` to open Settings. Under **General**, choose **Hide to tray** to keep recording when the window closes or **Quit application** to stop. Launch again to bring the window forward. Linux needs a StatusNotifier or AppIndicator host. If the host disappears, the window comes back.

**Tray hover preview** shows battery level, power and estimated time. On GNOME 46–50, enabling it installs the bundled extension for your user account. Sign out and back in if prompted. Other Linux desktops control how they display tray titles.

Login startup is opt-in and per user. After moving the executable or switching databases, use the repair option in General. Windows uses the current user's Run key. Linux uses XDG autostart. Windows follows the system animation setting. Linux checks GNOME at launch and also accepts `WATTLEDGER_REDUCE_MOTION=1`.

## Build prerequisites

Install the .NET 10 SDK and Git. See [Linux display backends](linux-display-backends.md) for native dependencies. To wrap a published Windows desktop ZIP in the installer, see [Windows packaging](releasing.md#windows-installer-from-an-existing-zip).

## Run from source

On Windows, in PowerShell or a terminal:

```sh
git clone https://github.com/Nara-F/WattLedger.git
cd WattLedger

dotnet build WattLedger.slnx -c Release

# One-shot status
dotnet run --project src/WattLedger.Cli -- status

# Record continuously (Ctrl+C to stop)
dotnet run --project src/WattLedger.Cli -- watch

# Today's ledger
dotnet run --project src/WattLedger.Cli -- today

# JSON / Markdown / CSV export
dotnet run --project src/WattLedger.Cli -- export --format md --output report.md
dotnet run --project src/WattLedger.Cli -- export --format csv --output samples.csv

# Hardware / database diagnostics
dotnet run --project src/WattLedger.Cli -- diag

# Desktop app (tray + dashboard)
dotnet run --project src/WattLedger.App
```

On Linux, use the platform solution and desktop project:

```sh
dotnet build WattLedger.Linux.slnx -c Release
dotnet run --project src/WattLedger.Cli -- status
dotnet run --project src/WattLedger.Linux
```

The Linux desktop accepts `--db <path>`, `--tray` and `--backend auto|wayland|x11`. `WATTLEDGER_BACKEND` supplies a default when the command-line option is omitted. See [Linux display backends](linux-display-backends.md) for native-library requirements, fallback behavior and current limitations. Data defaults to `$XDG_DATA_HOME/wattledger` (or `~/.local/share/wattledger`).

`wattledger status` is a sensor-only read: it does not create the database, record a sample, or take the sampler's writer lease, and remains usable while the desktop or `watch` records. Desktop `--db` paths are made absolute at launch so enabling start-at-login keeps the same database. If another sampler owns the database, the Windows app reports the startup failure even in `--tray` mode and displays `NOT RECORDING`.

## Where your data lives

The Windows app and CLI share the same database:

```text
%LocalAppData%\WattLedger\wattledger.db
```

On Linux, the default database is `$XDG_DATA_HOME/wattledger/wattledger.db`, falling back to `~/.local/share/wattledger/wattledger.db`. Both platforms accept `--db` for an explicit location.

Quit the desktop and `watch` before copying or removing the database. Back up the data directory, including any `-wal` and `-shm` files, or use SQLite's backup API for a live backup. Delete the file to reset history; export first if you want to keep it.

## Demo data

The screenshot in this README is generated from synthetic data, not from a real user's history:

```sh
python tools/seed-demo.py --db demo.db
dotnet run --project src/WattLedger.App -- --db demo.db
```

The script refuses to touch a database named `wattledger.db` unless you pass `--force`.

## Self-contained builds

Linux x64:

```sh
dotnet publish src/WattLedger.Cli -c Release -r linux-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/cli-linux-x64
dotnet publish src/WattLedger.Linux -c Release -r linux-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/desktop-linux-x64
bash tools/package-linux.sh artifacts/cli-linux-x64 artifacts/desktop-linux-x64 artifacts/wattledger-linux-x64.deb
```

Windows x64, in PowerShell:

```powershell
dotnet publish src/WattLedger.Cli -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/cli-win-x64
dotnet publish src/WattLedger.App -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/desktop-win-x64
```

The Debian script needs `dpkg-deb` and Python 3 and produces an `amd64` package. Linux builds still need the native graphics, font and display libraries described in [Linux display backends](linux-display-backends.md).

## How it works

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

- **Battery:** SetupAPI enumeration plus `IOCTL_BATTERY_QUERY_STATUS` / `IOCTL_BATTERY_QUERY_INFORMATION` for mWh, mW, mV, design capacity, full-charge capacity and cycle count on Windows; sysfs on Linux.
- **System power:** the battery's discharge rate is the ground truth. On Intel/AMD machines, the Windows Energy Meter performance counter set exposes package, CPU, GPU and DRAM power without a driver.
- **Energy:** trapezoidal integration of net battery power over each sample interval, with a remaining-capacity fallback when firmware reports no rate.
- **Sleep and gaps** use paired suspend and resume events on both desktops. Intervals longer than 60 seconds without a pair and legacy `ModernStandby` rows are inferred. Missing capacity is unavailable. Check `HasEnergy` in JSON before using numeric fields.
- **Storage:** SQLite in WAL mode, one row per sample, one row per session, one health snapshot per day.

See [docs/METHODOLOGY.md](METHODOLOGY.md) for the formulas and edge cases.

## Linux battery values

Linux battery values are read from kernel sysfs and converted from its micro-units to WattLedger's internal mWh, mW and mV units. Missing sysfs values remain unavailable. A missing or zero `power_now` falls back to usable `current_now` and voltage. When a battery reports no usable rate, WattLedger estimates energy from capacity changes; quantization and firmware update cadence can make short intervals appear as zero.

Linux reads accessible powercap counters and logind sleep events. Brightness and foreground-process readings are unavailable.

Basic live readings and UI startup have been checked on Ubuntu 24.04.5 GNOME. Per-model sensor coverage and suspend behavior are tracked in [supported hardware](supported-hardware.md), and the backend design is documented in [Linux display backends](linux-display-backends.md).

## Project layout

```text
src/WattLedger.Core/      Native readers, energy engine, SQLite, reports
src/WattLedger.Desktop/   Shared UI-free chart math/state, dashboard loading, theme preferences
src/WattLedger.Cli/       Scriptable CLI (status / watch / today / history / apps / export / diag)
src/WattLedger.App/       WPF tray app and dashboard
src/WattLedger.Linux/     Avalonia desktop app for Linux
tests/                    Unit tests for integration and session state
docs/                     Methodology, privacy, hardware and platform notes
```

The core library has no UI dependency; the CLI and both desktop apps are thin clients over the same engine. Shared chart math and interaction state live in `WattLedger.Desktop`.
