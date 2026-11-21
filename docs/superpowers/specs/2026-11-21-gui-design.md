# FullLock window (GUI) — design

## Intent
FullLock's PC side is a console app with two Start-menu entries (Phone, DS4 pad) and box-drawn dashboards full of diagnostics and key hints. Strangers install it now (public repo, v1.1.0). Replace the console with one small native window that feels as finished as Linear or Apple Notes: one purpose, one layout, no taglines, helper text or secondary labels. If a state needs explaining, the layout is wrong. Every decision must improve the user's, the developer's and an agent's experience together, and nothing that works today may break.

## Goals
- One app, one shortcut. The mode is detected: a DualShock 4 is plugged in → pad mode; otherwise phone mode.
- One window in the "List" layout: quiet rows, name left, value or thin bar right.
- Remove every console-only crutch: "P = show code", "Enlarge this window", "See note below", "Press Ctrl+C", box drawing.
- Telemetry, engineer and PB recording also run when driving with the DS4 (today pad mode has none).
- Agents can still check the app without screenshots: with stdout redirected, the exe prints one status line per second and shows no window.

## Non-goals
- A settings screen. The phone holds the real settings; on the PC only the DS4 tuning rows are editable.
- Getting a new pair code from the window. It stays `--new-code` (a running session keeps its key; a live swap or self-restart isn't worth it for a rare action).
- Ping on the PC. Only the phone measures RTT; showing it needs a protocol change.
- Engineer text and the PB table on the PC (the phone shows both).
- Tray icon, start with Windows, light theme, resizing, localisation.
- Phone app changes. The wire protocol is unchanged.

## Anti-goals (a failure even if it works)
- Any line of explanatory text in the window.
- Rows that move or appear between states (only values, colour and dimming change).
- Input latency or a busier CPU while racing because of the UI.
- The real DS4 left hidden by HidHide after FullLock exits.
- Agents needing screenshots to know what state the app is in.

## Constraints
- .NET 8, Windows 10/11 x64, self-contained single-file exe as today (`installer/build.ps1`, Release workflow).
- Must keep: ViGEm virtual Xbox 360 pad, pairing/auth, discovery beacon, failsafe neutral within 100 ms (pad) / on link loss (phone), HidHide guard semantics (hide only while running, undo exactly what we changed, restore after a crash), rumble passthrough, process priority High, firewall rule (tied to exe path, unchanged), all CLI flags.
- No new NuGet packages. QRCoder already ships `PngByteQRCode` (no System.Drawing).

## Approaches
1. **WPF in the existing project (chosen).** `net8.0-windows` + `UseWPF`, still one exe. Same language, same project, same tests.
2. Avalonia: same result with a large dependency and a bigger exe for cross-platform reach nobody needs. Rejected.
3. HTML in WebView2: Playwright-testable, but a browser runtime and a JS layer between the engine and one small window. Rejected.

Mode: **one app that detects the mode** (chosen) over keeping two shortcuts with two windows (user must know which to open).
Layout: **List** (chosen) over "Instrument" (big steering arc, pedals at the edges).

## Design

### Architecture
```
Program.Main ── flags ──► one-shot commands (--new-code, --hidhide-cleanup, --help) → exit
            └─► Engine (owns everything Program.cs + PadMode.cs wire today)
                  ├─ UdpReceiver + Session + DiscoveryBeacon   (phone)
                  ├─ Ds4Reader + PadSteering + HidHideGuard     (pad, always polling)
                  ├─ TelemetryReceiver + EngineerService + PbStore + RadioSender
                  ├─ XInputController (single owner of the virtual pad)
                  └─ Snapshot  ◄── read at ~30 Hz by ──► Window      (stdout not redirected)
                                                     └─► status line (stdout redirected, 1 Hz)
```
- `Engine` is a plain class with `StartAsync(ct)`, `Snapshot Snapshot { get; }`, `PadSettings` mutators (`NudgeLock/Deadzone/Curve`, saving like today), and `Dispose` (neutral, HidHide restore, ViGEm disconnect).
- `Snapshot` is an immutable record: `Status` (enum: `DriverMissing`, `Calibrating`, `Pad`, `Phone`, `SignalLost`, `Pairing`, `Waiting` — this order is the precedence, highest first), `Warning` (null or 2–3 words, e.g. "Close DS4Windows"; an overlay, not a status), `Steer/Throttle/Brake` (−1..1 / 0..1), `PadBattery`, `PadSettings` values, `PairCode`, `ShowQr`, plus diagnostics for the status line only (pps, loss, jitter, submit µs, rejected packets).
- The status derivation is a pure function `Snapshot.From(inputs…)` so it's unit-tested without hardware or WPF.
- The window is view-only: it binds to the snapshot on a `DispatcherTimer` (~30 Hz) and calls Engine methods for tuning. No logic in code-behind beyond that.

### Source arbitration (one virtual pad, two inputs)
- **A connected DS4 drives; otherwise the phone drives.** "Connected" = `Ds4Reader.IsConnected` (the HID stream is open), not "reporting". A connected DS4 reports continuously even when idle, so "most recent input" would always pick it anyway; this states it plainly. Phone packets while a DS4 is connected are received (session, pings, telemetry to the phone all keep working) but not submitted.
- **Safety: a stale pad never hands control to the phone.** Pad connected but stale (BT hiccup, out of range) → neutral once, status `SignalLost`, pad rows (incl. tuning) stay. The phone may drive only after `IsConnected` goes false (read error / unplug, ~1 s later), and only from its next packet. A phone resting in a mount therefore can't steer the car in the middle of a pad dropout. *(Builder-check answer; my call.)*
- One failsafe timer (20 ms) replaces the two today: if the source currently driving goes stale (pad: no report for 60 ms; phone: `!IsReceiving`), submit neutral once.
- `SignalLost` shows the rows of the source that dropped: pad rows after a pad drop, phone rows after a phone drop. It lasts until that source resumes or (phone) the link is forgotten, or (pad) the pad disconnects; then the normal precedence applies.
- Calibration: the 1 s bias window runs on every new DS4 connection (today: first connection only, because the process was pad-only; with auto-detect the pad may arrive any time).

### HidHide
- The guard is created at start (if HidHide is installed); `RestorePending()` runs at start as today; `EnsureHidden` on each DS4 `OnConnected`; `Restore()` on exit.
- Exit paths that must restore: window close, Ctrl+C / pipe close in headless mode, Windows logoff/shutdown (`Application.SessionEnding`), unhandled exception (`AppDomain.UnhandledException` + `DispatcherUnhandledException`). A hard kill still leaves the restore file, which the next start undoes (unchanged).
- HidHide not installed: no row, no nag. `WarningText` "Install HidHide" only while a DS4 is connected (that's the only time it matters).

### Window
- Fixed size about 300×400 DIP, not resizable, dark title bar (DWM immersive dark mode attribute), title "FullLock", app icon. Colours from the phone theme: background `#0E0E10`, text `#E8E8E8`, secondary `#9E9E9E`, dim `#5A5A60`, green `#00D95F`, red `#E10600`, yellow `#FFD700`. Font Segoe UI Variable, tabular numbers.
- States (mockups: `.superpowers/brainstorm/*/content/list-states.html`):
  1. **Never paired, nothing driving:** only the QR (a connected DS4 skips this screen: pairing is a phone thing, pad-only users never see it) (from `PngByteQRCode`) and the code in monospace, centred.
  2. **Waiting:** grey dot + "Waiting"; Steering/Throttle/Brake rows dimmed; bottom row "Pair code" + code.
  3. **Phone:** green dot + "Phone"; live bars (steering centred, throttle green, brake red); pair code row.
  4. **DualShock 4:** green dot + "DualShock 4", battery % right; live bars; rows Lock (°), Deadzone (°), Curve (0.00–1.00) replace the pair code row.
  5. **Calibrating:** yellow dot + "Hold still" for the 1 s bias window.
  6. **Signal lost:** red dot + "Signal lost"; rows dimmed (inputs released).
  7. **Driver missing (ViGEmBus):** one sentence "ViGEmBus isn't installed" + **Install** button (opens `Drivers.ViGEmBusUrl`). Nothing else runs.
  - **Warnings** (DS4Windows/JoyShockMapper running, HidHide missing while a DS4 is connected, settings save failed, pair code was reset): the top row keeps its state word on the left; the dot turns yellow and the warning text takes the right-hand value slot (where the battery % sits). States that need action now win over warnings: `Calibrating` ("Hold still") and `SignalLost` keep their own dot/text and the warning waits. Lasting conditions (DS4Windows running, HidHide missing) stay while true; one-off events (save failed, pair code reset) clear after 10 s. *(Builder-check answer; my call.)*
- Clicking the pair code row shows the large QR in place of the rows; click again or Esc returns. This replaces the P key.
- Tuning: rows are focusable (Tab / click); ← → or mouse wheel nudge; the old `[ ] - = , .` keys keep working anywhere in the window. Values save on change (as today).
- Accessibility: every row has an `AutomationProperties.Name` ("Steering", "Lock 35 degrees"…); keyboard reaches every control; focus is visible.

### Console / agent path
- Output type becomes `WinExe` (no console flashes up on double-click). Startup decides the mode from the real stdout handle, not `Console.IsOutputRedirected` (that reports true when a GUI process has no handle at all, i.e. on double-click):
  - **stdout is a pipe or file** (`GetFileType(GetStdHandle(STD_OUTPUT_HANDLE))` is `FILE_TYPE_PIPE` or `FILE_TYPE_DISK`) → **headless agent mode**: Engine with no window, one line per second with the current `WriteStatusLine` fields plus `status=` and `mode=`. Ctrl+C / the pipe closing stops it and restores HidHide.
  - **otherwise** → `AttachConsole(ATTACH_PARENT_PROCESS)` (succeeds only when started from a terminal), then:
    - one-shot commands (`--help`, `--new-code`, `--hidhide-cleanup`) print to that terminal, so the README's `FullLock.exe --new-code` still shows the code. (Known quirk: the prompt may return before the output appears; acceptable for one-shot commands.)
    - a normal start opens the window. The window owns the lifetime; the terminal's Ctrl+C isn't wired up, because closing the window is the exit and HidHide restore hangs off it.
  - Double-click with a one-shot flag has nowhere to print and just exits (the uninstaller's `--hidhide-cleanup` today).
- `--ds4` is accepted and ignored (old shortcuts and scripts keep working). `--port`, `--no-vigem`, `--no-telemetry`, `--validate`, `--log-transport`, `--radio-demo` unchanged. Validation's final R² summary goes to the status-line output only.

### Installer
- One Start-menu entry and optional desktop shortcut "FullLock". `[InstallDelete]` removes the old "FullLock (Phone)" / "FullLock (DS4 pad)" shortcuts on upgrade. Uninstall steps unchanged.
- README: Quick start becomes "Open FullLock", then phone or DS4 steps; the DS4 key table becomes "Lock, Deadzone and Curve rows: click, then ← →" (old keys still listed). Screenshot of the window.

### Removed code
`UI/ConsoleDashboard.cs`, `UI/QrPanel.cs`, `Pad/PadDashboard.cs`, the dashboard loop in `Program.cs`, the run loop in `PadMode.cs` (its helpers `IsStale`, `StickAxis`, `CreateHidHideGuard` move to the Engine or stay as static helpers), and their tests (`ConsoleDashboardTests`, `QrPanelTests`). Their behaviour moves into `Snapshot` tests.

## Verified with a throwaway WPF exe (2026-11-21, .NET SDK 8.0.426)
- Startup mode pick: pipe → `GetFileType` 3, file → 1, double-click (explorer) → 0, start from cmd → 0 and `AttachConsole(ATTACH_PARENT_PROCESS)` succeeds; writing to `CONOUT$` after attaching works (the std handles stay the GUI defaults, so open `CONOUT$` directly). Double-click reports `Console.IsOutputRedirected == true`, so that check would be wrong, as the reviewer said.
- Size, self-contained single file: today's console exe 65 MB → WPF 154 MB plain, 68 MB with `EnableCompressionInSingleFile`. Warm start to a shown window: 0.7 s plain, 1.1 s compressed. The installer (Inno, LZMA) and the portable zip compress either way, so download size barely changes. **Call: no compression**; faster start every launch beats ~90 MB of disk once.
- `UseWPF` drops `System.IO` from the implicit usings (it clashes with `System.Windows.Shapes.Path`). Existing code relies on it: add `<Using Include="System.IO" />` to the csproj so nothing else changes.

## Tests
- `Snapshot.From`: every state above from its inputs, including precedence (DriverMissing > Calibrating > Pad > Phone > SignalLost > Pairing (never paired, nothing driving) > Waiting), a connected DS4 skipping the first-run QR, warnings in the right-hand slot, Calibrating/SignalLost holding a warning back, one-off warnings clearing after 10 s.
- Arbitration: DS4 connected → phone packets not submitted; DS4 stale but connected → neutral once and the phone still can't drive; DS4 disconnected → the phone's next packet drives; phone `IsReceiving` false → neutral once.
- Startup mode pick: pipe/file → headless; no handle → window (a small seam over the Win32 calls so this is unit-tested).
- Calibration restarts on reconnect.
- Status-line format (agents parse it): stable `key=value` fields.
- Existing tests for PadMode helpers, HidHide guard, settings, pairing, transport keep passing.
- Manual on hardware (user): phone drive, DS4 drive (USB and BT), DS4 plug/unplug mid-session, close window → DS4 visible again, first-run pairing, missing ViGEm (rename service key on a VM or `--no-vigem` path), installer upgrade from v1.1.0 removes old shortcuts.

## Left to the builder
Exact spacing/typography in XAML, the app icon, file layout under `UI/`, how `Engine` splits into files, DispatcherTimer rate (30 Hz is a ceiling; lower if CPU shows up), the precise warning words, the status-line field order (nothing parses it today), single-instance handling (a second launch should focus the first window, not fight over the port and the pad).

Note: the mockups show Curve as 1.20; the real range is 0.00–1.00 in 0.05 steps (`PadSettings`).
