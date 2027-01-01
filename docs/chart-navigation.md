# Chart navigation

The toolbar contains Pan/Select, the live control and More (…). More includes Zoom in/out, Earlier/Later, Fit today, Fit selection and Clear selection. Click the time range below the chart to edit the start and end times.

The Linux chart opens in **Pan** mode, following the latest 30 minutes of today's recorded data. A shorter recording uses its available extent, with a minimum 60-second display span. With more than 30 minutes recorded, ordinary dragging can reveal earlier samples immediately.

| Action | Result |
|---|---|
| Left-button drag in **Pan** mode | Move through the recorded time range. Drag right to reveal earlier data. |
| **Earlier** / **Later**, or Left / Right keys | Move by 20% of the visible chart width. Buttons disable at the corresponding boundary. |
| Horizontal touchpad scroll | Pan in either mode; the dominant scroll axis wins to avoid accidental zoom from small diagonal motion. |
| Vertical wheel; Ctrl+scroll on either axis | Zoom around the pointer, preserving fractional deltas. Zoom menu commands and + / − keys zoom around the center. |
| Native touchpad pinch | Anchored zoom when delivered by the platform backend; see [Linux support](touchpad-input.md) and [Windows support](windows-touchpad.md). |
| **Select**, then left-button drag | A click shows power and battery at one sample. Drag to see time, energy, average power, coverage and extrema update below the chart. Use **Fit selection** beside the range to inspect a short interval. |
| Shift + left-button drag, or middle-button drag | Pan temporarily, including in Select mode. |
| **Fit today**, double-click, or Home | Fit all currently loaded data and pause live following. |
| **Resume live**, or End | Resume following the newest sample. Keep the current visible duration; when the whole extent is visible, use the latest 30 minutes instead. |
| **Fit selection** / **Clear selection**, or Escape to clear | Fit the selected interval or remove the selection without changing recorded data. |

Panning, zooming, or actual drag movement pauses live following; a plain click keeps following. New samples continue to be recorded and loaded while the view stays in place. The live control shows **Live ✓** or **Resume live**. Hover for the sample count and navigation limits. The footer shows the selected interval, or the visible time range when there is no selection. Battery percentages appear when both endpoints have recorded levels. Changing days resets the view to follow the new day's latest data.

Navigation is limited to the **currently loaded local calendar day**, from its first to last recorded sample (plus display padding for recordings shorter than one minute). No previous-day or multi-day database browser is added here. Empty intervals inside that range can be navigated, but do not fabricate readings or selectable points.

When neither power nor battery has a reading for at least five minutes between recordings, the chart compresses the gap to give the recorded portions more room. The gap label shows elapsed time. Hover over a gap to see its exact endpoints, including when labels would collide. An isolated pair of samples with no meaningful recorded interval keeps the linear scale. Selection duration and coverage use wall time, and totals exclude the missing interval.

[When multiple samples share a pixel](dense-selection.png), a solid trace shows the local mean and a lighter trace preserves the peaks and troughs. Each trace stops at gaps. The selection uses the original readings even when the two edges are close enough to share a single marker.

## Shared implementation and validation

`src/WattLedger.Desktop` contains the framework-independent sample model, selection integration, layout, incremental dashboard loading, report-refresh gate and the chart interaction state machine. Both platforms compile-link these sources. Windows and Linux now compose `ChartInteractionState` for follow-live, pan, zoom and selection transitions; their `PowerChart` controls only translate platform events into state calls and render the resulting layout. Integration formulas and gap handling are unchanged: selection estimates use original samples, and missing rates and confirmed or timestamp-detected sleep gaps remain excluded.

Focused headless tests exercise ordinary left dragging without a preceding zoom, horizontal scrolling, mode switching, bounds, and follow/pause behavior, alongside the existing interval-math and shared-loader checks. Physical two-finger pinch was confirmed on the local Ubuntu 24.04 GNOME Wayland session (see [Linux touchpad input](touchpad-input.md)), while other hardware, compositor, cross-distribution, and physical Windows touch/touchpad combinations remain unverified; headless pointer tests do not establish broader platform compatibility.
