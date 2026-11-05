# Tray icon and flyout

Periphery lives in the notification area. Left-clicking the icon toggles a flyout above the
taskbar: a 3D desk with three cards, `Headset`, `Keyboard` and `Mouse`, each showing the connected
device's battery or `Not connected`. A card opens that device's cards on the desk, and its
`All settings` card lists every setting. Right-clicking the icon opens a menu to open the flyout,
rescan, toggle start-up and exit. Starting it a second time only reopens the flyout.

## Sub-features

- `tray-open` the flyout opens at the bottom-right above the taskbar with the three cards; a kind with nothing plugged in is greyed out and reads `Not connected`.
- `tray-toggle` left click toggles the flyout; clicking the icon while open closes it and does not reopen it.
- `tray-dismiss` Esc, the `Close` button, clicking elsewhere and Alt+F4 hide the flyout; the tray reopens it. Esc steps back first: All settings → device → home, then hides.
- `tray-single` launching the exe again exits the new copy and shows the existing flyout.
- `tray-menu` right click shows `Open Periphery`, `Rescan devices`, `Start with Windows`, `Exit`.
- `tray-tooltip` the icon's tooltip is `Periphery` then one `<device>: <battery>%` line per device.
- `tray-rescan` the flyout's refresh button and the menu's `Rescan devices` keep the same cards, no duplicates.
- `tray-background` `--background` starts with the icon only and the flyout hidden.
- `tray-exit` `Exit` ends the process and removes the icon.

## How to get to it (user POV)

- Launch `Periphery.exe` (Start menu, Explorer, or start-up with `--background`).
- Left or right click the Periphery icon in the notification area (often in the hidden-icons overflow).
- Press Esc, Alt+F4, the ✕ button or click outside the flyout to dismiss it.

## Driving it with ui.ps1

Preconditions:

- `session.ps1 doctor` prints `OK`; the flyout is visible on its home view.

- **Open.** `ui dump; python $S/capture.py shot tray-open.png`. The flyout sits inside the work area at the tray corner; the dump has `Headset: …`, `Keyboard: …` and `Mouse: …` buttons, enabled for each `tab:` line launch printed.
- **Toggle.** Record while clicking: `python $S/capture.py record tray-toggle.gif --seconds 8 & ui tray left; sleep 2; ui tray left; sleep 2; ui visible; wait`. The GIF shows close then reopen; while open, a click on the icon closes it and it stays closed.
- **Dismiss.** For each of `ui key "{ESC}"`, `ui invoke Close` and `ui altf4`, start from `ui show` on the home view and follow with `ui visible`. Each prints `hidden`; `altf4` also prints `window still exists: True`. `ui tray left` brings it back.
- **Single instance.** Hide the flyout, run the same exe again, then `Get-Process Periphery`. One process remains, its PID is the session's, and `ui visible` prints `visible`.
- **Menu.** `ui key "{ESC}"; ui tray right; python $S/capture.py shot tray-menu.png --region tray`. The shot shows the four items.
- **Tooltip.** `ui tooltip`. It prints `Periphery Periphery` (the shell adds the app's name), then `ATK A9 Air: 40%`-style lines.
- **Rescan.** `ui invoke "Rescan devices and reload"; ui dump`. The same three cards, no duplicates. Repeat with `ui key "{ESC}"; ui tray right; ui menu "Rescan devices"; ui show; ui dump`: the menu item doesn't open the flyout.
- **Background.** `session.ps1 cleanup`, then `session.ps1 launch <exe> -Background`. It prints `ready: … (flyout hidden)`; `ui visible` prints `hidden`, `ui tooltip` lists the devices, and `ui tray left` opens the flyout.
- **Exit.** `ui key "{ESC}"; ui tray right; ui menu Exit`, then `Get-Process Periphery`. No process remains; `ui tooltip` can't find the icon and `python $S/capture.py shot tray-exit.png --region tray` shows none.

## Gotchas

- The tray menu only opens when the flyout is hidden; send `ui key "{ESC}"` first, once per level if a device or panel is open.
- With the icon in the hidden-icons overflow, the toggle's close half can't be shown: opening the overflow hides the flyout, so the icon click reopens it. It needs the icon pinned to the taskbar, a Windows setting to ask the user about.
- `Background` relaunches and `Exit` ends the session's PID, so run them last; `session.ps1 cleanup` copes with an already-exited PID.
- Never test Alt+F4 with `ui key "%{F4}"`; use `ui altf4`.
- Hot-plug (dongle out, its card changes within ~2 s, back on replug) needs hands: BLOCKED — needs human unless the user does it while you record.
