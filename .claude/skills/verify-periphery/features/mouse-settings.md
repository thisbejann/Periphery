# Mouse settings

On an ATK/Compx mouse the user changes polling rate, DPI stages and the active stage,
lift-off distance, button debounce, sleep timeout and the sensor switches. Each change is
written to the mouse immediately. When the mouse is asleep its view shows an `Asleep` card with
`Retry` instead of settings.

## Sub-features

- `mouse-polling` the `Polling rate` combo (`125 Hz` … `8000 Hz`) changes the mouse's report rate.
- `mouse-dpi` typing a DPI into a stage box (`DPI for stage N`) writes it, snapping to the sensor's step (825 reads back 830 on the A9 Air).
- `mouse-stage` the `Make stage N active` radio changes the active DPI stage.
- `mouse-liftoff` the `Lift-off distance` combo changes lift-off; its items are the sensor's (`0.7 mm` … `1.7 mm` on the A9 Air).
- `mouse-debounce` the `Button debounce` combo (`0 ms` … `20 ms`) changes debounce.
- `mouse-sleep` the `Sleep after` combo (`10 seconds` … `20 minutes`) changes the idle timeout.
- `mouse-switches` `Motion sync`, `Angle snapping`, `Ripple control`, `Long-distance mode` each flip on the device.
- `mouse-asleep` an asleep mouse shows `Asleep`, "Move it, then retry" and a `Retry` button that reloads once it's moved.

## How to get to it (user POV)

- Open the flyout, click the `Mouse` card, then `All settings`.

## Driving it with ui.ps1

Preconditions:

- `ui tab "A9 Air"` prints `· All settings` and Diag shows `online=True` for it. Ask the user to plug the mouse in by cable, which keeps it awake; otherwise they have to keep moving it.
- `baseline-mouse.json` was saved with `mouse-state save`.

Each step runs the change and its Diag read-back in one shell command. Pick values that differ from the baseline.

- **Polling.** `ui show; ui tab "A9 Air"; ui select "Polling rate" 2000; diag`. Diag's `polling=` reads `2000Hz`. Restore with the baseline value.
- **DPI value.** `ui typeat <index of 'DPI for stage 2'> 825; diag`. Diag's `stages=[…]` holds the snapped value.
- **Active stage.** `ui press <index of 'Make stage 2 active'>; diag`. Diag's `active=` reads 2.
- **Lift-off, debounce, sleep.** `ui select "Lift-off distance" "1.2 mm"`, `ui select "Button debounce" 4`, `ui select "Sleep after" "2 minutes"`, each followed by `diag`. `liftOff=` (6), `debounce=4ms`, `ledOff=120s`.
- **Switches.** `ui toggle "Angle snapping"; diag`, likewise `Ripple control`, `Long-distance mode`, `Motion sync`. The matching Diag field flips (`angleSnap=`, `ripple=`, `longDistance=`, `motionSync=`).
- **Asleep.** With the mouse wireless and left alone, `ui tab "A9 Air"` prints `(no settings panel: asleep…)` and `ui dump` shows `Asleep`, `Retry` and `Move it, then retry`. `Retry` reloading it needs the user to move the mouse first: BLOCKED — needs human otherwise.
- **Proof.** Record the whole sequence with `capture.py record mouse-writes.gif` and save each Diag output as `mouse-<id>-diag.txt`.
- **Restore.** Set every value back through the flyout, then start `dotnet run --project $S/mouse-state -- restore baseline-mouse.json` in the background as a safety net. Final Diag matches the baseline.

## Gotchas

- The wireless mouse sleeps within seconds of not being moved, and synthetic cursor moves don't wake it. `online=False` means unverified, not failed.
- On its cable the mouse can't fall asleep, so `mouse-asleep` needs it wireless; and Diag's header reads `ATK A9 Air` instead of `Wireless mouse 8k dongle-L`, so diff the baseline with the same connection.
- Stage boxes and stage radios have no row label, and their dump indexes shift when the page redraws after a write: look the index up in the same command that uses it.
- Lift-off shows `Level N` only for a value outside the sensor's list in ATK HUB; that's a U5 finding, not a crash.
