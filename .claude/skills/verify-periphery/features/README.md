# Periphery verification map

This directory is the maintained source for verifying Periphery's user-facing behavior. Read
this index before driving the app, then use the matching feature file as the recipe.

## Baseline preconditions

- The commit under test is built in its own worktree and running through
  `session.ps1 launch`, and `session.ps1 doctor` prints `OK`.
- The test bench has an ATK A9 Air (wireless, 8k dongle), an EVision "RGB Keyboard"
  (FEKER IK75, wired) and an MCHOSE V9 PRO headset with MCHOSE HUB installed. The A9 Air's USB
  cable keeps it awake for mouse work. A feature whose
  device is absent reports BLOCKED, not PASS.
- A baseline Diag dump is saved as `artifacts/verification/<date>/baseline.txt`, and for mouse
  work `mouse-state save artifacts/verification/<date>/baseline-mouse.json`.
- ATK HUB and MCHOSE HUB UI windows are closed.

## Driving conventions

- `S=.claude/skills/verify-periphery/scripts`; `ui` below means
  `powershell -NoProfile -ExecutionPolicy Bypass -File $S/ui.ps1`, `diag` means
  `dotnet run --no-build --project src/Periphery.Diag`.
- Start every step with `ui show`: the flyout hides whenever another window takes focus, and
  UIA can't drive a hidden flyout. Then open the device (`ui tab "<name>"`, which opens its All
  settings panel); `ui dump` once per device before driving it.
- Find controls by their row label or button name, never by coordinates. Use dump indexes only
  for unlabelled controls (DPI stage boxes, EQ bands), looked up in the same command.
- Every device change is restored through the flyout before the feature is done.

## Proof and skip reporting

- A device write is proven by Diag showing the new value, then the restored value.
- Capture the action as a GIF and the end state as a screenshot plus the Diag text.
- Name artifacts `<sub-feature-id>-<what>.<ext>` in `artifacts/verification/<date>/`.
- Anything that needs hands (unplugging, looking at LEDs, listening) is BLOCKED — needs human,
  with what was attempted. Never report one entry point as verified through another.

## Feature entry contract

Each feature file starts with an H1 title and one paragraph describing the user-visible
behavior, then exactly four H2 sections: `Sub-features`, `How to get to it (user POV)`,
`Driving it with ui.ps1`, `Gotchas`. Keep implementation details out; name user paths,
stable handles, required state, commands and observable proof.

## Features

- [Tray icon and flyout](./tray-and-flyout.md): the desk's three device cards, opening, closing, single instance, tray menu, tooltip, rescan, background start and exit.
- [Mouse settings](./mouse-settings.md): polling rate, DPI stages, lift-off, debounce, sleep and sensor switches on ATK mice, plus the asleep card.
- [Keyboard lighting and keys](./keyboard.md): effect, brightness, speed, colour, Windows-key lock and WASD swap on EVision keyboards.
- [Headset audio](./headset.md): volume and mute, mic, equalizer presets and bands, and sound/mic effects on C-Media headsets.
- [Start with Windows](./start-with-windows.md): the per-user Run key toggle in the tray menu and the Settings popover.
- [Flyout preferences](./flyout-preferences.md): the gear's Settings popover: view, frame cap, device labels and reduced motion.
