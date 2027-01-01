# How WattLedger compares standby drain

## Which intervals count?

WattLedger looks at the **most recent complete gap** in the past 30 local calendar days. An overnight sleep stays together across midnight. If the latest gap is ineligible, WattLedger explains why and skips the comparison. This prevents an old warning from reappearing as the result of a new wake.

Keep the desktop app running before suspend through resume so it can observe Windows power events or Linux logind notifications. The CLI can report on the same database. A sampler without access to these notifications can record a timestamp gap but cannot verify a sleep.

The latest gap and each earlier comparison sample must meet all of these conditions.

- The sampler saw both a suspend and a resume event. A gap inferred from timestamps alone, including a legacy Windows `ModernStandby` record, cannot trigger an alert.
- Both battery readings indicate battery power. A charger connected and removed entirely during sleep can still escape detection.
- Remaining energy was available at both ends and the battery did not gain charge. A measured zero change is valid. Capacity counters may update in coarse steps.
- The gap lasted at least one hour. Shorter sleeps are still visible in history but capacity rounding makes their average watts less reliable.

The power estimate is the decrease in remaining battery energy in watt-hours divided by the actual elapsed hours. The sleep events establish a transition. They cannot establish continuous deep sleep, a particular sleep mode or the power of a specific component.

## When is a reading elevated?

The baseline is the median average power of the **last seven qualifying earlier sleeps** available in the history window. Overlapping and duplicate intervals count at most once. Each sleep contributes one reading. At least three earlier readings are required. For an even count the two middle readings are averaged.

An alert requires **both** a 50% increase and an increase of at least 0.30 W over that baseline. Comparing absolute watts as well as the ratio avoids excessive alerts near zero. These thresholds are heuristics for one machine. Use a separate ledger for each machine.

For example, previous averages of 0.30 W, 0.40 W and 0.50 W give a baseline of 0.40 W. The relative threshold is 0.60 W and the absolute threshold is 0.70 W, so an eight-hour sleep that used 6.4 Wh (0.80 W) would be flagged. This example uses synthetic readings.

## Where to find the comparison

Open **Sessions → 30 days** or run `wattledger standby` with optional `--json` for the latest interval, comparison status, count, median and wake hint. A high reading also links from Overview to Sessions.

System notifications are optional. Turn on **Settings → Recording and alerts → Standby drain alerts** to request a Windows tray balloon or a Linux desktop notification on a newly confirmed elevated sleep. Opening the app and reviewing history do not replay notifications. Linux requires `/usr/bin/notify-send` and a running desktop notification service. System settings may suppress notifications. The in-app comparison works independently.

## How to interpret a wake hint

A wake hint describes an event near the end of a confirmed sleep. A lid opening might explain the wake even if an unrelated device consumed most of the energy overnight.

- **Windows** queries the local System event log using [wevtutil](https://learn.microsoft.com/windows-server/administration/windows-commands/wevtutil). It accepts only Power-Troubleshooter event 1 when the recorded sleep and wake times each match the corresponding sampler boundary within 45 seconds. Device and timer details are reduced to broad categories.
- **Linux** uses the [system journal](https://man7.org/linux/man-pages/man1/journalctl.1.html) to look for a logind lid or power-button event, or a kernel wakeup IRQ, from 30 seconds before to 5 seconds after the resume sample. A numeric IRQ may be shared by multiple devices. Many systems log no such hint.

The lookup uses the current user's permissions, times out after three seconds and never requests elevation. Missing utilities, restricted or rotated logs, unsupported event formats and unmatched times leave the hint unavailable. They do not change the comparison. Only the resulting category or IRQ number is cached in memory. Raw events, task names, device identifiers and usernames are never written to the ledger by this lookup.

If a reading looks unusual, compare several similar unplugged sleeps. On supported Windows machines [SleepStudy](https://learn.microsoft.com/windows-hardware/design/device-experiences/modern-standby-sleepstudy) can help distinguish active components from the final wake event.
