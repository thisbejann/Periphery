# Flyout preferences

The gear button in the flyout's header opens a `Settings` popover with how the desk looks:
the view (`3D`, `Isometric`, `Strip`), the frame cap (`60 fps cap`, `30 fps cap`, `On demand`),
`Device labels` (the status cards over the desk) and `Reduce motion`. Choices stick across
restarts. Its `Start with Windows` switch is covered in [Start with Windows](./start-with-windows.md).

## Sub-features

- `prefs-view` `3D Live desk`, `Isometric Diorama` and `Strip Desk as tabs` switch how the desk is drawn.
- `prefs-fps` `60 fps cap`, `30 fps cap` and `On demand` set how often the desk redraws; the note under them explains the choice.
- `prefs-labels` `Device labels` shows or hides the status cards over the desk.
- `prefs-motion` `Reduce motion` jumps the camera instead of flying it.
- `prefs-persist` every choice is saved to `%LOCALAPPDATA%\Periphery\settings.json` and read back on the next start.

## How to get to it (user POV)

- Open the flyout and click the gear (`Settings`) next to the ✕. Esc or the gear again closes it.

## Driving it with ui.ps1

Preconditions:

- `session.ps1 doctor` prints `OK`. Save `settings.json` as `settings-baseline.json` first: it's the user's real file.

- **Open.** `ui show; ui invoke Settings; ui dump`. The dump lists the three view buttons, the three frame-cap buttons with `toggle=On` on the current one, and the `Device labels`, `Reduce motion` and `Start with Windows` switches.
- **View.** `ui invoke "Isometric Diorama"`, then read `settings.json`: `"viewMode":"iso"`. Screenshot it, then `ui invoke "3D Live desk"`.
- **Frame cap.** `ui invoke "30 fps cap"`: `"fps":"30"`. Back with `ui invoke "60 fps cap"`.
- **Labels and motion.** `ui toggle "Reduce motion" on`: `"reduceMotion":true`; `ui toggle "Device labels" off`: `"labels":false`. Put both back at once.
- **Proof.** Save `settings.json` after each step as `prefs-<id>.txt`; the final file matches `settings-baseline.json`.

## Gotchas

- With `Device labels` off the home cards are gone, and `ui tab` and `session.ps1 doctor` find devices by those cards. Turn it back on before driving anything else.
- How the desk looks in each view, and whether the frame cap holds, needs eyes on a screenshot or the DevTools protocol (see SKILL.md); `settings.json` only proves the choice was saved.
