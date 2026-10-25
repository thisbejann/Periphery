# Mouse settings

On an ATK/Compx mouse tab the user changes polling rate, DPI stages and the active stage,
lift-off distance, button debounce, sleep timeout and the sensor switches. Each change is
written to the mouse immediately. When the mouse is asleep the tab shows an asleep card with
`Retry` instead of settings.

## Sub-features

- `mouse-polling` the `Polling rate` combo changes the mouse's report rate.
- `mouse-dpi` typing a DPI into a stage box writes it, snapping to the sensor's step (e.g. 1625).
- `mouse-stage` choosing a stage as active (`Make this the active stage`) changes the active DPI stage.
- `mouse-liftoff` the `Lift-off distance` combo changes lift-off.
- `mouse-debounce` the `Button debounce` combo changes debounce.
- `mouse-sleep` the `Sleep after` combo changes the idle timeout.
- `mouse-switches` `Motion sync`, `Angle snapping`, `Ripple control`, `Long-distance mode` each flip on the device.
- `mouse-asleep` an asleep mouse shows "The mouse is asleep or out of range…" and `Retry` reloads once it's moved.

## How to get to it (user POV)

- Open the flyout and select the mouse tab (e.g. `ATK A9 Air`).

## Driving it with ui.ps1

Preconditions:

- The mouse tab exists and Diag shows `online=True` for it (ask the user to move the mouse).
- `baseline-mouse.json` was saved with `mouse-state save`.

Each step runs the change and its Diag read-back in one shell command, right after the user moved the mouse.

- **Polling.** `ui show; ui tab "A9 Air"; ui select "Polling rate" 1000; diag`. Diag's `polling=` reads `1000Hz`. Restore with the baseline value.
- **DPI value.** `ui dump` to find the stage boxes, then `ui typeat <index> 1625; diag`. Diag's `stages=[…]` holds the snapped value, and the box shows what the mouse has.
- **Active stage.** `ui press <index of a 'Make this the active stage' button>; diag`. Diag's `active=` changes.
- **Lift-off, debounce, sleep.** `ui select "Lift-off distance" "2 mm"`, `ui select "Button debounce" 4`, `ui select "Sleep after" "1 minute"`, each followed by `diag`. `liftOff=`, `debounce=`, `ledOff=` change.
- **Switches.** `ui toggle "Angle snapping"; diag`, likewise `Ripple control`, `Long-distance mode`, `Motion sync`. The matching Diag field flips.
- **Proof.** Record the whole sequence with `capture.py record mouse-writes.gif` and save each Diag output as `mouse-<id>-diag.txt`.
- **Restore.** Set every value back through the flyout, then start `dotnet run --project $S/mouse-state -- restore baseline-mouse.json` in the background as a safety net. Final Diag matches the baseline.

## Gotchas

- The mouse sleeps within seconds of not being moved, and synthetic cursor moves don't wake it. `online=False` means unverified, not failed.
- Stage boxes and active-stage buttons have no row label; their dump indexes shift when a status line appears.
- Lift-off shows `Level N` only for a value outside the sensor's list in ATK HUB; that's a U5 finding, not a crash.
- `mouse-asleep` needs the mouse to fall asleep with the flyout open; `Retry` needs the user to move it.
