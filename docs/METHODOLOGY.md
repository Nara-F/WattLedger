# Methodology

WattLedger is an energy accountant, not a lab power analyzer. This document explains exactly what is measured, what is estimated, and where the error bars are.

## 1. What is measured

### Battery

WattLedger enumerates battery devices through SetupAPI (`GUID_DEVCLASS_BATTERY`) and opens each device with `CreateFile`. It then uses the standard Windows battery IOCTLs:

- `IOCTL_BATTERY_QUERY_TAG`
- `IOCTL_BATTERY_QUERY_INFORMATION` (`BatteryInformation`)
- `IOCTL_BATTERY_QUERY_STATUS`

The relevant fields are:

| Field | Unit | Meaning |
|---|---:|---|
| `Capacity` | mWh | remaining energy reported by the battery |
| `FullChargedCapacity` | mWh | current full-charge capacity |
| `DesignedCapacity` | mWh | design capacity |
| `Voltage` | mV | battery voltage |
| `Rate` | mW | charge/discharge rate (sign and availability vary by firmware) |
| `PowerState` | flags | online / charging / discharging |
| `CycleCount` | count | if the firmware exposes it |

`GetSystemPowerStatus` supplies the AC line state and a percentage fallback. Windows sums each capacity field only when every enumerated battery interface returned a reading for that field. A failed device query leaves aggregate capacity unavailable for that sample. A pack reporting zero remaining energy contributes a real zero.

On Linux, battery entries are read from `/sys/class/power_supply`. Linux sysfs exports `energy_now`, `energy_full`, and `energy_full_design` in µWh; WattLedger divides by 1,000 to store mWh. `power_now` (µW) and `voltage_now` (µV) are converted to mW and mV. If only `current_now` (µA) and voltage are available, their product is converted to mW. Values that are absent, unreadable, unsupported, or invalid remain unavailable; they are not replaced with invented measurements. Some devices expose charge in µAh rather than energy, so energy capacity can remain unavailable even when a percentage is available.

### System power and RAPL

The battery discharge rate is the ground truth for total system power. On machines that expose it, the Windows **Energy Meter** performance counter set provides CPU package energy counters (RAPL):

- `RAPL_Package0_PKG` — package power
- `RAPL_Package0_PP0` — CPU cores
- `RAPL_Package0_PP1` — integrated GPU
- `RAPL_Package0_DRAM` — DRAM

The counters report **milliwatts**; WattLedger converts them to watts. Uncore is derived as:

```
uncore = max(0, package - cpu - gpu - dram)
```

RAPL is a hardware energy counter, not a model. It still has limitations: it covers the CPU package, not the display, SSD, Wi-Fi, VRM losses, or the rest of the platform. That is why the battery discharge rate remains the primary total.

### Display brightness and foreground process

Brightness is read from `root\wmi` `WmiMonitorBrightness` at most once per minute. The foreground process is read from `GetForegroundWindow` / `GetWindowThreadProcessId`. Neither is used for energy accounting in v0.1; they are context for later per-app estimates.

## 2. Sampling

- **5 seconds** while on battery.
- **30 seconds** while on AC.
- A sample is written to SQLite immediately; sessions are upserted on every sample so a crash does not lose the whole session.
- The sampler is event-driven at transitions: AC plug/unplug changes the next interval, and the WPF app receives `PowerModeChanged` suspend/resume notifications.

## 3. Energy integration

For consecutive samples `i-1` and `i`:

```
P_i = net battery discharge power in watts
    = +discharge_watts, if discharging
    = -charge_watts,    if charging

E_interval = ((P_(i-1) + P_i) / 2) * Δt_hours
```

This is trapezoidal integration of the instantaneous rate. It is more responsive than using only the battery percentage, and it captures short load spikes that a 1% capacity step would miss.

### Calibration and fallback

Battery firmware is noisy. WattLedger keeps the coulomb counter as a cross-check:

```
E_capacity = (RemainingCapacity_(i-1) - RemainingCapacity_i) / 1000
```

- If the integrated power is non-zero, it is used for the session.
- If the firmware reports no rate (common on some laptops), the capacity delta is used.
- At the end of a session, the reported energy can be compared with the capacity delta; large disagreements usually mean the firmware’s rate is stale or scaled incorrectly.

The current release does not silently apply a fudge factor. The raw integrated value is stored; the methodology is visible and testable.

## 4. Session state machine

Each sample belongs to one of:

| Type | Meaning |
|---|---|
| `AC` | plugged in, not charging (battery full or charge paused) |
| `Charging` | plugged in and charging |
| `Battery` | on battery, actively sampling |
| `ModernStandby` | legacy Windows gap, always treated as inferred |
| `SleepGap` | Windows or Linux sampling interval with both power events, or an inferred gap longer than 60 seconds |

A session closes when the type changes or when the sampler detects a gap. The interval at a transition is assigned to the previous state, which is conservative for AC/battery switches.

On Linux, `status=Charging` is evidence of external power and takes precedence over an AC/USB supply reporting `online=0` or no readable `online` value. Both the device online flag and aggregate AC state reflect this, so charging samples form `Charging` sessions and count toward AC time.

Linux session tracking deliberately requires a present system battery and evidence of charging, discharging, or external power. If firmware reports `Full`, `Not charging`, or `Unknown` without a readable online supply indicating external power, the power source is ambiguous. WattLedger stores an `Unknown` sample, closes the current session at the last known sample, and clears session continuity. When the state becomes known again, a new session starts; no active, AC, or sleep energy is inferred across the unknown interval. The raw battery percentage and available capacities are still recorded. `Full` or `Unknown` with `online=1` continues an `AC` session. This conservative policy can leave gaps in session history on firmware that omits both power-source signals.

### Standby accounting

See [standby analysis](standby-analysis.md) for the 30-day comparison, alert thresholds, exclusions and limits of local wake hints.

Windows and Linux use the same evidence rules. The Windows desktop observes `PowerModeChanged` and the Linux desktop observes logind. A suspend followed by a confirmed resume separates the samples on either side, even when they are at most 60 seconds apart. A timestamp gap longer than 60 seconds without the event pair is **inferred**. A stalled process can produce exactly that pattern. A sampler without power notifications, such as the CLI, can only infer gaps from timestamps.

The evidence describes a transition. It cannot distinguish S0, S3 or hibernation, or tell how much of the interval the machine spent asleep. Existing Windows `ModernStandby` rows retain their original type in SQLite and are read as inferred. A new gap resets the running power estimate so that pre-suspend samples do not affect the remaining time after resume.

```
E_gap (Wh) = (capacity_before_mWh - capacity_after_mWh) / 1000
```

Both endpoints must have a capacity reading. When either is missing, the historical numeric column still contains zero for compatibility, `HasEnergy` is false and the summary marks the total partial. A measured zero change has both endpoints and `HasEnergy` is true. Battery capacity can be quantized, so a zero delta does not establish zero physical consumption.

The session note stores event evidence, power source and energy availability. Repeated resume notifications preserve the observed suspend/resume pair until the next sample. A new `battery at both endpoints` marker requires both samples to indicate battery operation. Either AC or charging indicates external power. Different endpoint states mark a power source change. Older `Battery` and `battery state` notes describe only the wake sample, so their net energy still counts toward daily totals but their gaps are ineligible for battery-only averages and comparisons. Even equal endpoints cannot rule out a temporary charger connection during a gap.

## 5. Reports

- **Active Wh** — positive energy from `Battery` sessions.
- **Standby Wh** — positive net capacity changes from sleep and inferred gaps, including legacy Windows rows. `InferredSeconds` is the unconfirmed portion of `StandbySeconds`.
- **Charged Wh** — the magnitude of negative net energy, including gains during a gap.
- **Average active watts** — active Wh divided by active hours.
- **Average gap watts on battery** — nonnegative net drain divided by the matching hours on battery. AC, mixed-source, unknown-source and net-gain intervals are excluded from both numerator and denominator. If there is no eligible time or a gap has missing capacity, `HasStandbyAverage` is false. Ignore the numeric placeholder in that case.
- **Battery health** — `FullChargedCapacity / DesignedCapacity`, if both are known.

Daily reports use the local calendar day as a half-open interval `[local midnight, next local midnight)`. Sessions that cross midnight are clipped to each day and their duration, energy and capacity values are prorated; a session is never counted in full on two days. The next midnight is resolved independently from the current one so daylight-saving days are 23 or 25 hours long. The session ledger still stores each underlying sample/session once; only the day view is split.

The history query reads session rows for 1–366 local days, including the requested day through the given time. Daily totals use the same clipping and arithmetic as the day report. The separate sleep list keeps each gap in full when its resume time falls in the window, ordered by most recent resume. A gap from 23:00 to 07:00 is shown as one eight-hour interval on a normal night, even when the daily buckets show one and seven hours. Resuming at midnight assigns the full gap to the new day’s sleep list. The sleep list does not add energy to the daily buckets.

Timestamps are stored as UTC milliseconds. The UI and Markdown report convert to local time; CSV exports both `timestamp_local` and `timestamp_utc`.

### Interactive chart range estimates

The Linux chart supports dragging between recorded points or entering two local times to select a range. Calculations use the original timestamped power readings, independent of the reduced points drawn at the current zoom level. Readings with duplicate timestamps use the last value while preserving any sleep-gap boundary.

For each continuous pair of readings, power at the selected boundaries is linearly interpolated and energy is integrated by the trapezoidal rule. Positive power contributes to discharged Wh; negative power contributes to charged Wh. A segment that crosses zero is split at that crossing so charging and discharging are calculated separately. Net Wh is discharged Wh minus charged Wh.

Intervals with missing or non-finite power at either endpoint, gaps longer than 60 seconds, and recorded sleep-gap boundaries (including event-confirmed gaps of 60 seconds or less) are excluded. The chart does not extrapolate outside recorded data. **Coverage** is the included duration divided by the selected duration; **average watts** is net Wh divided by the included hours. With no included interval, average watts is unavailable; zero accumulated Wh does not establish that no energy was used.

These are power-rate estimates. They do not apply the ledger's capacity-delta fallback or standby accounting, so selected-range energy can differ from ledger totals for the same times.

## 6. Known error sources

1. **Firmware rate is not a lab shunt.** Some laptops report rate in coarse steps, some report zero while charging, and some use a sign convention that differs from the Windows documentation. WattLedger uses the power-state flags and falls back to capacity deltas.
2. **Capacity is quantized.** Many batteries update `RemainingCapacity` in 1% steps. Over a 5-second interval this can look like zero change; over minutes it is useful for calibration.
3. **RAPL is package-only.** It does not include the display, storage, network, or VRM losses. Use it for breakdown and trends, not as the total.
4. **Sampling gaps can be ambiguous.** An inferred interval can include active use. A confirmed transition can still have missing capacity or a changed power source.
5. **Per-app attribution is approximate.** Hardware energy domains cover only part of the system. The process estimates are separate from battery discharge.

## 7. Validation

The project's test suite covers:

- trapezoidal integration, including one-sided samples and charging;
- capacity-delta fallback;
- session transitions between AC, charging, battery, and standby;
- close/flush behavior.

For hardware validation, compare a controlled run against:

- `powercfg /batteryreport` capacity change over the same interval;
- a USB-C power meter on the charger input (for charging power);
- a fixed workload (video loop, fixed brightness) over 30–60 minutes.

If your laptop reports strange numbers, run:

```powershell
dotnet run --project src/WattLedger.Cli -- diag
```

and open an issue with the output (review it for personal data first).

## 8. Application usage estimates

Desktop application recording is opt-in. The recorder tracks CPU time deltas by PID and start identity and groups instances by case-insensitive executable name. The first sample establishes a baseline. New instances, inaccessible processes and terminated instances can make coverage incomplete. Raw process snapshots stay in memory.

On Windows, the desktop reuses CPU-domain readings from the existing Energy Meter sampling loop. A pair of positive, finite readings contributes their mean in watts multiplied by monotonic elapsed hours. Package power never substitutes for a missing CPU reading. A missed sample, clock jump, stale reading or suspend/resume breaks continuity. The separate CLI recorder on Windows only records CPU time.

On Linux, the desktop samples at ten-second intervals. Readable cumulative powercap counters provide energy deltas. The core domain takes priority. The package fallback includes some non-CPU activity and is labelled by source. No permission escalation is requested.

For each usable interval, the `app-cpu-share-v1` estimate equals the selected energy pool multiplied by the application's CPU seconds divided by the sum of **all observed** CPU seconds. If no CPU activity or usable energy is observed, the interval receives no estimate. These estimates do not reconcile to whole-battery discharge and never modify the measured ledger. CPU time is not a measure of GPU, screen or peripheral use.

Per-minute aggregates retain the source and number of contributing windows. Reports group executable aliases into categories before any display limit. A category can contain both attributed and CPU-only activity. Partial marks missing coverage, and a dash means no estimate. The local reporting day excludes the following midnight.

### Desktop battery equivalent and energy shares

The desktop uses the latest positive full charge capacity in today's samples, converted from mWh to Wh. Dividing an estimate by that capacity gives its full-charge equivalent. Hardware counters may include time on AC, and daily equivalents can exceed 100% across charge cycles. The percentage shown when hovering a ring segment uses the sum of positive estimates as its denominator. Grouping and the combined slice for smaller entries preserve that sum.

If today's recorder has no energy estimates, the desktop can show a separate **Device share** approximation. For each minute containing CPU activity, it integrates discharge over continuous sample pairs on battery using the chart's gap and sleep rules. It divides that energy by the minute's recorded CPU seconds and multiplies by each application's CPU seconds. Missing minutes receive no estimate. Incomplete coverage is marked partial. The method cannot resolve activity within a minute and assigns display, idle and other loads in proportion to CPU time. It is computed for display only and never mixed with counter estimates or persisted in the ledger.
