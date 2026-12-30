# Desktop design review

WattLedger runs on Windows with WPF and Linux with Avalonia. This review applies the [Apple Human Interface Guidelines](https://developer.apple.com/design/human-interface-guidelines/) to those two desktop targets. It does not imply a macOS build. The screenshots below use synthetic readings rendered by the actual controls, with Windows in light mode and Linux in dark mode.

## Review by task

| HIG topic | Design decision | How to check |
| --- | --- | --- |
| [Sidebars](https://developer.apple.com/design/human-interface-guidelines/sidebars) | Put Overview, Applications and Sessions first. Separate navigation from preview, export and settings. Use one level of labels, one accent and a highlighted selection. | Resize below 940 logical pixels. The 192-wide sidebar becomes 68 wide with named controls and tooltips. Restore the width to see the labels again. [Compact view](compact.png) |
| [Settings](https://developer.apple.com/design/human-interface-guidelines/settings) | Keep appearance, start at login and application recording in one page. Keep grouping and chart interaction in the views they affect. Default to system appearance and language. Recording app usage and starting at login require opt-in. | Open Settings from the tray, sidebar, actions menu or Ctrl+comma. Press Escape or Done. The previous page, category selection and chart viewport survive. [WPF](settings-windows.png) · [Avalonia](settings-linux.png) |
| [Toolbars](https://developer.apple.com/design/human-interface-guidelines/toolbars) | Chart controls stay next to the chart. Put less frequent range commands under the ellipsis and manual entry inside a disclosure. | Pan and zoom, select a range, fit the selection, then follow live. Check the visible range after new samples arrive. |
| [Charts](https://developer.apple.com/design/human-interface-guidelines/charts) | Draw power in W with a solid line and battery in percent with a dashed line. Add matching legend marks and show the time range. Preserve sleep gaps. | Compare [Windows](overview-windows.png) and [Linux](desktop-overview.png). The area follows real readings. Positive power is discharge. Missing measurements stay missing. |
| [Charting data](https://developer.apple.com/design/human-interface-guidelines/charting-data) | An application bar and numeric label show its fraction of all recorded CPU time for today. Keep Wh in a separate column. No top-eight cutoff in either view. | Compare row totals before and after grouping. Inspect category members and check an app without a readable energy counter. [Category view](applications.png) |
| [Menu bar](https://developer.apple.com/design/human-interface-guidelines/the-menu-bar) | Use the same bolt mark, status text and command order. Expose preview, open, hide, settings, data folder and quit. Disable Hide when unavailable. | In Windows, click once for preview and twice for the main window. On Linux, verify the host menu even if the desktop reserves primary click. [Windows menu](tray-windows.png) |
| [Popovers](https://developer.apple.com/design/human-interface-guidelines/popovers) | A tray preview is transient and read-only. Reuse one window, dismiss it on focus loss or Escape, and close it when restoring the main window. | Open preview twice. Check the percent, time estimate, signed rate, latest sample, and fallback states. [Windows](preview-windows.png) · [Linux](quick-preview.png) |
| [Panels](https://developer.apple.com/design/human-interface-guidelines/panels) | The sidebar opens the same view as a movable reference panel that stays open on focus loss. No extra sampler or report load. | Drag the header. Return to the main window with the primary action. Check that its previous page remains selected. |
| [Typography](https://developer.apple.com/design/human-interface-guidelines/typography) | Use platform fonts, a large percentage, smaller power and daily values and subdued detail text. Avoid icon fonts for navigation. | Toggle English and Simplified Chinese. Check narrow layouts, text truncation and long application names. |
| [Color](https://developer.apple.com/design/human-interface-guidelines/color) and [accessibility](https://developer.apple.com/design/human-interface-guidelines/accessibility) | Share theme roles across windows. Labels, units, line styles and signed values carry meaning independently of color. Provide names for icon controls. | Theme tests check at least 4.5 to 1 contrast for primary and secondary text on main surfaces and white on the primary action. Check system scaling, keyboard focus and screen readers on the target desktop. |

## Issues found in the previous layout

Review method adapted from [design-anti-slop](https://github.com/prathameshagrawal/design-anti-slop). Interaction and visual references included [UI UX Pro Max](https://github.com/nextlevelbuilder/ui-ux-pro-max-skill) and [frontend-design](https://github.com/anthropics/skills/tree/main/skills/frontend-design).

1. **Missing states (C7).** App recording off, waiting for samples and unsupported energy counters need different responses. The empty view can open settings. Missing estimates show a dash. Interrupted previews clear stale readings.
2. **Navigation and metrics (S7, S8).** The old long dashboard mixed settings and tables with live readings. The first view now prioritizes battery level, remaining time and power. App use and sessions have separate destinations.
3. **Chart interpretation (S9).** A visible legend and numeric values explain both axes. CPU share bars have an explicit denominator. Session energy and per-app estimates stay separate.
4. **Visual hierarchy (V2, V4).** One battery symbol, shared vectors, related readings on one surface and quieter secondary text replace competing controls. Reserve accent fills for selection and the main preview action.

## Validation boundaries

The automated suite covers preference persistence, chart selection, responsive navigation, tray fallback, duplicate background launches, preview reuse and work-area placement. WPF controls were also rendered offscreen using a local fixture. The settings illustration on Linux shows opt-in enabled for demonstration.

Windows Explorer owns its notification area. StatusNotifier hosts draw their own menus, and Wayland compositors can choose window placement. Verify actual shell activation, mixed-DPI positioning, desktop login and physical energy counters on target hardware. Use the host's native keyboard shortcuts, fonts and window controls.
