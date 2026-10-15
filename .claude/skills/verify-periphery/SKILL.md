---
name: verify-periphery
description: End-to-end verification of the Periphery tray app on real hardware — functionality, security and UX — with screenshots and GIF recordings as proof. Use when asked to verify, QA, smoke-test or sign off a Periphery change or PR, or to produce visual evidence that the app works.
---

# Verify Periphery

Runs the real app against the real mouse, keyboard and headset, drives it through UI Automation,
reads device state back with `Periphery.Diag`, and saves screenshots/GIFs for every check.
Everything you change on a device you put back; the baseline dump proves it.

## Tools

All in `scripts/` (run from the repo root, `S=.claude/skills/verify-periphery/scripts`):

- `powershell -NoProfile -ExecutionPolicy Bypass -File $S/ui.ps1 <command>` — drives the flyout.
  Run it with no args to see the command list. Start every device section with `ui.ps1 dump`:
  controls are found by the row label that precedes them, and DPI boxes by dump index.
- `python $S/capture.py shot <png>` / `record <gif> --seconds N` — evidence. For a recording, run
  it in the background in the same shell command as the actions: `python $S/capture.py record x.gif --seconds 8 & ...actions...; wait`.
- `dotnet run --no-build --project src/Periphery.Diag` — the ground truth for device state.
  Diag and the app can hold the devices at the same time; no need to exit the app.
- `dotnet run --project $S/mouse-state -- save|restore <file>` — snapshot the mouse's settings
  and write them back later. Both wait until the mouse is awake (see below), so run `restore`
  in the background and let it finish whenever the mouse next moves.

Evidence goes in `artifacts/verification/<yyyy-mm-dd>/` (gitignored). Name files
`<check-id>-<what>.png|gif` so the report can link them.

## Ground rules

- **Read back, don't trust the UI.** A check passes only when Diag (or Windows, or the registry)
  shows the new value. A UI that changed without the device changing is a fail.
- **Restore every value you change**, then diff a final Diag dump against the baseline. A diff
  that isn't explained in the report is a fail.
- Keep the flyout visible while capturing: it hides on focus loss, so don't click other windows
  between an action and its screenshot. `ui.ps1` acts through UIA and doesn't steal focus.
- Things you physically can't do (unplug a dongle, look at the keyboard LEDs, put on the headset)
  are **BLOCKED — needs human**. Say so in the report; never mark them passed.
- Look at every screenshot you take. A screenshot you haven't looked at is not evidence.

## Gotchas (learned the hard way)

- **Verify the build you mean to verify.** Other agents may be editing the same checkout and
  relaunching *their* build; the app is single-instance, so whoever launched last wins. Build the
  commit under test in its own worktree (`git worktree add --detach ../Periphery-verify <sha>`),
  launch that exe, and check `(Get-Process Periphery).Path` before each section. If the log shows
  a "Periphery starting" you didn't cause, redo the affected checks.
- **The wireless mouse sleeps within seconds of not being moved** and only wakes when someone
  moves it; synthetic cursor moves don't count. Do each mouse change and its Diag read-back in
  the same shell command, right after the user has moved it. `online=False` in Diag means
  asleep. That's not a failure, but the change is unverified until a read-back succeeds.
- **Dump indexes shift.** A status/warning line appearing above the settings moves everything
  down. Look indexes up in the same command that uses them, and guard against an empty lookup:
  `press ""` presses element 0, which is the Close button.
- The tray menu only opens when the flyout is hidden (`key "{ESC}"` first). Esc sent after a
  combo has closed hides the flyout.
- New builds often land in the hidden-icons overflow; `ui.ps1 tray` handles both places.
- The flyout hides whenever it loses focus, and UIA can't see a hidden flyout ("null-valued expression"
  errors). Launching the exe a second time shows it again (single-instance signal) without stealing focus.

## 0. Setup

1. `taskkill /IM Periphery.exe /F` (an old build may be running), and note whether ATK HUB /
   MCHOSE HUB UI processes are running (`tasklist | grep -iE "atk|mchose"`). Their background
   services are fine; their UIs fight over the device.
2. `dotnet build` and `dotnet test` — record the counts.
3. Baseline: Diag output → `baseline.txt`, and `mouse-state save baseline-mouse.json` (ask the
   user to move the mouse if it's asleep).
4. Start the app from the build under test (see Gotchas) and confirm its path.

## 1. Functionality

| ID | Check | Pass when | Evidence |
|---|---|---|---|
| F1 | Launch | Flyout opens bottom-right above the taskbar; one tab per detected device, battery/volume badges shown | shot |
| F2 | Single instance | Second launch exits; one `Periphery.exe` remains; flyout reopens | process list + shot |
| F3 | Tray left click | Click toggles the flyout open/closed; clicking the icon while open closes it and does **not** reopen it | GIF |
| F4 | Tray menu | Right click shows Open / Rescan / Start with Windows / Exit | shot (`--region tray`) |
| F5 | Tray tooltip | Lists devices with battery/volume | `ui.ps1 tooltip` output |
| F6 | Mouse writes | Polling rate, active DPI stage, a DPI value (try one that must snap, e.g. 1625), one switch, lift-off, sleep — each changes in Diag, then restored | GIF + Diag before/after |
| F7 | Keyboard writes | Effect, brightness, colour (swatch and hex), Win-lock — each changes in Diag, then restored. Then `slidetoggle Brightness "Lock Windows key" <v>`: every write sends the whole config block, so a debounced brightness write must not undo the Win-lock change made inside its delay — Diag shows **both** new values | GIF + Diag; LEDs = needs human |
| F8 | Headset writes | Volume, mic volume, mute (Windows shows it too), EQ preset, one effect switch — each changes in Diag, then restored | GIF + Diag |
| F9 | Rescan | Refresh button and tray "Rescan" keep the same tabs, no duplicates, values reload | shot |
| F10 | Start with Windows | Toggling writes / removes `HKCU\...\Run\Periphery` = `"<exe>" --background` | `reg query` output |
| F11 | `--background` | Launch with the flag: tray icon appears, flyout stays hidden | shot |
| F12 | Write round-trip | `Periphery.Diag --rewrite` prints OK for every device | output |
| F13 | Hot-plug, sleep | Unplug/replug a dongle: tab disappears/returns within ~2 s. Mouse asleep: tab shows the "asleep" card and Retry works | needs human (GIF if they do it) |
| F14 | Exit | Tray → Exit: process gone, icon gone (the flyout's hide-on-close must not block shutdown) | process list + shot |

## 2. Security

| ID | Check | How | Pass when |
|---|---|---|---|
| S1 | Native DLL search order | `ConfLib.FindDll` tries the exe's folder first. Copy the genuine `osConfLib.dll` next to the exe, rescan, read the log's "Loaded C-Media ConfLib from" line, then **delete the copy**. Also `Get-AuthenticodeSignature` on the MCHOSE DLL | Report what loads from where. Loading an unsigned DLL from the exe's folder ahead of the install is a finding (DLL planting), at least whenever the exe lives in a user-writable folder |
| S2 | Privilege | `app.manifest` has no `requireAdministrator`; the running process isn't elevated (`whoami /groups` from the same user, or the process token) | Runs as the standard user |
| S3 | No network | `Get-NetTCPConnection` / `Get-NetUDPEndpoint -OwningProcess <pid>` | Empty |
| S4 | Run key | From F10: the path is quoted and the value is under HKCU only | Quoted, per-user |
| S5 | Log hygiene | Read `%LOCALAPPDATA%\Periphery\periphery.log` | No secrets/tokens; only device names and errors; the size cap exists |
| S6 | Input validation | DPI box: `abc`, `-5`, `0`, `999999`, `1e9`. Hex box: `zzz`, `#12`, `#GGGGGG`, a 5 000-character string | No crash, no write of an out-of-range value (Diag), and the box shows what the device actually has |
| S7 | IPC surface | Named mutex `Periphery.SingleInstance` and event `Periphery.ShowFlyout` are reachable by any process in the session | Note it; the only effect should be showing the flyout |
| S8 | Dependencies | `dotnet list package --vulnerable --include-transitive` | No known vulnerabilities |
| S9 | Native interop review | Read `ConfLib.cs` / `HidChannel.cs`: buffer sizes, lengths returned by the driver, disposal | Note any unchecked lengths |

## 3. UX

| ID | Check | Pass when |
|---|---|---|
| U1 | Placement and size | Flyout sits inside the work area at the tray corner; nothing clipped; content scrolls |
| U2 | Dismissal | Esc, the ✕ button, clicking elsewhere and `ui.ps1 altf4` all hide it (GIF); after Alt+F4 the window still exists and the tray reopens it. Never test Alt+F4 with `key "%{F4}"`: if the flyout lost focus it closes another window |
| U3 | Keyboard only | Tab reaches every control in a sensible order with a visible focus ring; arrows change combos/sliders (shots) |
| U4 | Screen reader names | In `ui.ps1 dump`, tabs, icon buttons and every control have a meaningful name (not a type name, not `?`, not empty) |
| U5 | Labels speak human | No raw values shown where users expect units (e.g. "Level 4", "Effect 21", "RGB Keyboard" for a known model) |
| U6 | Feedback | Writing gives visible feedback; failures show a status line (check one by entering an invalid value or while the mouse is asleep) |
| U7 | Visual consistency | Controls match the dark theme; nothing illegible; text not truncated (look at every tab's shot) |
| U8 | Scale and theme | Repeat F1 at 150% scaling and with high-contrast on | needs human if you can't change display settings |

## 4. Wrap up

1. Restore anything still changed (mouse: `mouse-state restore baseline-mouse.json` in the
   background); take the final Diag dump → `final.txt`; `diff baseline.txt final.txt`.
2. Leave the app running the way you found it (or exited if it wasn't running).
3. Write `REPORT.md` in the evidence folder: one row per check ID with PASS / FAIL / BLOCKED,
   a one-line reason, and the evidence file(s). Put findings (FAIL items and notable risks) at
   the top, ranked by severity, each with the file:line to fix.
4. Show the user the evidence: embed the key screenshots and GIFs in the reply (or an
   `html_render` gallery), not just paths.
