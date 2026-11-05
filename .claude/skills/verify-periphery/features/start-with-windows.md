# Start with Windows

The tray menu's `Start with Windows` item is a checkbox, and the gear Settings popover has the same switch. Checking it registers Periphery to start
at sign-in, hidden in the tray; unchecking it removes the registration. It's per-user.

## Sub-features

- `startup-on` checking writes `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\Periphery` = `"<exe>" --background`.
- `startup-off` unchecking removes that value.
- `startup-state` the item's check mark reflects the registry on next open.

## How to get to it (user POV)

- Right-click the Periphery tray icon and choose `Start with Windows`.
- Or open the flyout's gear (`Settings`) and flip `Start with Windows`.

## Driving it with ui.ps1

Preconditions:

- `session.ps1 doctor` prints `OK`.
- Record the current state first: `reg query HKCU\Software\Microsoft\Windows\CurrentVersion\Run /v Periphery` (exit 1 means not registered).

- **Toggle.** `ui key "{ESC}"; ui tray right; ui menu "Start with Windows"`, then the `reg query` above. The value appears (or disappears), the path is quoted, it ends in `--background`, and it points at the session's exe.
- **Popover.** `ui show; ui invoke Settings; ui toggle "Start with Windows" on`, then `reg query`; `off` removes it again.
- **State.** `ui tray right; python $S/capture.py shot startup-state.png --region tray`. The check mark matches the registry.
- **Restore.** Toggle again until `reg query` matches the recorded state; save both outputs as `startup-reg.txt`.

## Gotchas

- Checking it during verification points the Run key at the worktree exe; restore the original state or the user's PC will start the test build.
- The value lives under HKCU only; an HKLM entry would be a finding.
- The check mark is on only when the value points at the running exe, so a user's own install shows unchecked in the test build, and checking it there overwrites their entry. Record it first and put it back.
