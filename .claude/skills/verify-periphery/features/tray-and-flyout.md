# Tray icon and flyout

Periphery lives in the notification area. Left-clicking the icon toggles a flyout above the
taskbar: a 3D desk with one card per detected device; right-clicking opens a menu to open the flyout, rescan,
toggle start-up and exit. Starting it a second time only reopens the flyout.

## Sub-features

- `tray-open` the flyout opens at the bottom-right above the taskbar, one card per device, with battery/volume status.
- `tray-toggle` left click toggles the flyout; clicking the icon while open closes it and does not reopen it.
- `tray-dismiss` Esc, the `Close` button, clicking elsewhere and Alt+F4 hide the flyout; the tray reopens it.
- `tray-single` launching the exe again exits the new copy and shows the existing flyout.
- `tray-menu` right click shows `Open Periphery`, `Rescan devices`, `Start with Windows`, `Exit`.
- `tray-tooltip` the icon's tooltip lists devices with battery/volume.
- `tray-rescan` the flyout's refresh button and the menu's `Rescan devices` keep the same tabs, no duplicates.
- `tray-background` `--background` starts with the icon only and the flyout hidden.
- `tray-exit` `Exit` ends the process and removes the icon.

## How to get to it (user POV)

- Launch `Periphery.exe` (Start menu, Explorer, or start-up with `--background`).
- Left or right click the Periphery icon in the notification area (often in the hidden-icons overflow).
- Press Esc, Alt+F4, the ✕ button or click outside the flyout to dismiss it.

## Driving it with ui.ps1

Preconditions:

- `session.ps1 doctor` prints `OK`; the flyout is visible.

- **Open.** Run `python $S/capture.py shot tray-open.png`. The flyout sits inside the work area at the tray corner and shows one tab per `tab:` line launch printed.
- **Toggle.** Record while clicking: `python $S/capture.py record tray-toggle.gif --seconds 8 & ui tray left; sleep 2; ui tray left; sleep 2; ui visible; wait`. The GIF shows close then reopen; while open, a click on the icon closes it and it stays closed.
- **Dismiss.** For each of `ui key "{ESC}"`, `ui invoke Close` and `ui altf4`, follow with `ui visible`. Each prints `hidden`; `altf4` also prints `window still exists: True`. `ui tray left` brings it back.
- **Single instance.** Run the same exe again, then `Get-Process Periphery`. One process remains, its PID is the session's, and `ui visible` prints `visible`.
- **Menu.** `ui key "{ESC}"; ui tray right; python $S/capture.py shot tray-menu.png --region tray`. The shot shows the four items.
- **Tooltip.** `ui tooltip`. It prints `Periphery` then one line per device with battery or volume.
- **Rescan.** `ui invoke "Rescan devices and reload"`, then `session.ps1 doctor`. The tab list is the same with no duplicates. Repeat through `ui tray right; ui menu "Rescan devices"`.
- **Background.** `session.ps1 cleanup`, then `session.ps1 launch <exe> -Background`. It prints `ready: … (flyout hidden)`; `ui visible` prints `hidden`, `ui tooltip` lists the devices, and `ui tray left` opens the flyout.
- **Exit.** `ui key "{ESC}"; ui tray right; ui menu Exit`, then `Get-Process Periphery`. No process remains; `python $S/capture.py shot tray-exit.png --region tray` shows no icon.

## Gotchas

- The tray menu only opens when the flyout is hidden; send `ui key "{ESC}"` first.
- `Background` relaunches and `Exit` ends the session's PID, so run them last; `session.ps1 cleanup` copes with an already-exited PID.
- Never test Alt+F4 with `ui key "%{F4}"`; use `ui altf4`.
- Hot-plug (dongle out, tab gone within ~2 s, back on replug) needs hands: BLOCKED — needs human unless the user does it while you record.
