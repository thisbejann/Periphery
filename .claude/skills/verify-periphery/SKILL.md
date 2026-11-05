---
name: verify-periphery
description: Drive the real Periphery Windows tray app (flyout + tray icon) against the real mouse, keyboard and headset, read device state back with Periphery.Diag, and save screenshots/GIFs as proof. Use when asked to verify, QA, smoke-test or sign off a Periphery change or PR, or to produce visual evidence that a feature works.
---

# Verify Periphery

Periphery is a WPF tray app: a notification-area icon plus a flyout, a web page in WebView2
showing a 3D desk with one card per device kind (headset, keyboard, mouse). You drive the flyout through UI Automation, read the hardware back with `Periphery.Diag`,
and save screenshots/GIFs for every check. Everything you change on a device you put back.

The feature map in [`features/`](features/README.md) is the recipe for each user-facing feature;
read its README first. A full sign-off (security and UX audit, report) is in [`signoff.md`](signoff.md).

Run everything from the repo root with `S=.claude/skills/verify-periphery/scripts`.

## Launch

1. Build the commit under test in its own worktree, so another agent relaunching their build
   can't swap it out from under you:
   `git worktree add --detach ../Periphery-verify <sha>` then `dotnet build ../Periphery-verify`.
2. Close the ATK HUB / MCHOSE HUB **UI** windows if open. Their background services are fine;
   their UIs fight over the device.
3. `powershell -NoProfile -ExecutionPolicy Bypass -File $S/session.ps1 launch ../Periphery-verify/src/Periphery.App/bin/Debug/net9.0-windows/Periphery.exe`

`launch` stops any Periphery already running (the app is single-instance, so two can't coexist),
remembers its path for cleanup, starts yours, and returns only once the flyout is up and has
finished its first scan. It prints `ready: pid=…` and one `tab:` line per device it can open. No devices
needs no setup: the app has no data dir; devices are whatever is plugged in.

## Doctor

`powershell -NoProfile -ExecutionPolicy Bypass -File $S/session.ps1 doctor` — read-only. Prints
`OK …` or one `FAIL …` per problem and exits 1. It checks that the running process is the PID
and exe this run launched, that no other Periphery is running, that nobody relaunched since
(a second `Periphery starting` in the log), and that no vendor UI is open. Run it before each
feature and whenever anything looks off. A failure after a relaunch means redo the checks since.

## Drive

`powershell -NoProfile -ExecutionPolicy Bypass -File $S/ui.ps1 <command>` — run with no args for
the full list. Controls are found by the exact row label before them (`Polling rate`,
`Lock Windows key`, `Effect`), buttons by tooltip/name (`Close`, `Mute microphone`,
`Rescan devices and reload`). Common moves:

- `ui.ps1 show` bring the flyout back (it hides on focus loss); run it before each step.
- `ui.ps1 tab "A9 Air"` open a device and its All settings panel, where every setting is a labelled row;
  `ui.ps1 dump` list every element with its index and state. `ui.ps1 invoke Back` closes the panel and
  shows the device's cards on the desk (e.g. `Brightness up`).
- `ui.ps1 select "Polling rate" 2000`, `ui.ps1 toggle "Lock Windows key" on`, `ui.ps1 slide Brightness 2`.
  `select` takes the item's text, its first word (`2000` for `2000 Hz`) or its name after the number
  (`Breathing` for `5 · Breathing`), and refuses one that matches no item or several.
- `ui.ps1 typeat <index> 1625` for unlabelled boxes (DPI stages); look the index up in a `dump` in the same command.
- `ui.ps1 tray left|right`, `ui.ps1 menu "Rescan devices"`, `ui.ps1 tooltip` for the tray icon.
- `ui.ps1 altf4` for Alt+F4 (never `key "%{F4}"`: if the flyout lost focus it closes another window).

Ground truth is `dotnet run --no-build --project src/Periphery.Diag`. It prints every device's
state and can run while the app holds the devices. `--rewrite` writes every value back unchanged.

## Evidence

Evidence goes in `artifacts/verification/<yyyy-mm-dd>/` (gitignored), named
`<feature-id>-<what>.png|gif|txt` so the report can link it.

- `python $S/capture.py shot <png> [--region flyout|tray|screen]` — screenshot.
- `python $S/capture.py record <gif> --seconds N` — recording. Start it in the same shell command
  as the actions: `python $S/capture.py record x.gif --seconds 8 & ...actions...; wait`.
- Diag output before and after a change, saved as `.txt`.

Proof standards:

- **Read back, don't trust the UI.** A change passes only when Diag (or Windows, or the registry)
  shows the new value. A UI that changed without the device changing is a fail.
- Drive the user path: the flyout and tray icon. Diag and `mouse-state` are observers and
  restorers, never the way a feature is exercised.
- Capture the action (GIF) and the resulting state (Diag), not only the final screen.
- Look at every screenshot you take. A screenshot you haven't looked at is not evidence.
- Things you physically can't do (unplug a dongle, look at the keyboard LEDs, wear the headset)
  are **BLOCKED — needs human**. Never mark them passed.

## Cleanup

1. Restore every value you changed through the flyout, then diff a final Diag dump against the
   baseline you took before changing anything. An unexplained diff is a fail.
   For the mouse, run `mouse-state restore` in the background (see Helpers).
2. `powershell -NoProfile -ExecutionPolicy Bypass -File $S/session.ps1 cleanup` — stops only the
   PID launch started, restarts the instance launch replaced (with `--background`), and deletes
   the session state. It never touches `artifacts/`.
3. `git worktree remove ../Periphery-verify`.
4. Check the evidence folder still holds every file the report links.

## Helpers

All in `scripts/`:

- `session.ps1 launch|doctor|cleanup` — above.
- `ui.ps1` — flyout and tray driver: finds controls through UI Automation, presses buttons with real
  clicks, and sets sliders and text through UIA.
- `capture.py shot|record` — needs Python with Pillow.
- `mouse-state` (C# project): `dotnet run --project $S/mouse-state -- save <json>` /
  `-- restore <json>` snapshot the mouse's settings and write them back. Both wait until the
  mouse is awake, so run `restore` in the background and let it finish whenever the mouse moves.

## Gotchas

- **The wireless mouse sleeps within seconds of not being moved** and only wakes when someone
  moves it; synthetic cursor moves don't count. Do each mouse change and its Diag read-back in
  the same shell command, right after the user moved it. `online=False` in Diag means asleep:
  not a failure, but the change is unverified until a read-back succeeds. **On its cable it stays
  awake** (Diag reads `online=True` untouched), so for mouse work ask the user to plug it in.
  If they move it instead, that's fine: `ui.ps1` clicks land where it aims even while the mouse moves.
- **Dump indexes shift.** A status/warning line above the settings moves everything down. Look
  indexes up in the same command that uses them, and guard against an empty lookup:
  `press ""` presses element 0, the flyout's root pane, so it clicks the middle of the flyout.
- The flyout hides whenever it loses focus, and UIA can't see a hidden flyout ("null-valued
  expression" errors). `ui.ps1 show` brings it back without stealing focus; don't click other
  windows between an action and its screenshot.
- **A UIA Invoke or Toggle on the page hides the flyout:** focus leaves it. `ui.ps1` clicks buttons
  for real and re-shows the flyout after setting a slider, list or text box, so its commands chain.
  Other UIA clients (your own scripts) need the same care.
- **The page redraws a control when the app echoes a change**, so `ui.ps1` may print `(redrawn…)`
  instead of the new state. Diag is the proof anyway.
- **Rendering and page state** (frame rate, `visibilityState`, a screenshot of the canvas alone) are
  easiest over the DevTools protocol: set `WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=--remote-debugging-port=9229`
  in the shell that runs `session.ps1 launch`. A connected DevTools client keeps WebView2 from
  suspending, so disconnect before measuring memory while hidden.
- The tray menu only opens when the flyout is hidden (`key "{ESC}"` first). Esc steps back one
  level (All settings → device → home) and hides the flyout only from home, and the page keeps its
  view while hidden, so from a panel it takes three.
- New builds often land in the hidden-icons overflow; `ui.ps1 tray` handles both places.
- Diag and `mouse-state` log to the same `%LOCALAPPDATA%\Periphery\periphery.log` as the app;
  only `Periphery starting` lines are the app's own.
