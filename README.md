# Periphery

A Windows tray app that replaces ATK HUB, MCHOSE HUB and friends with one flyout for your mouse,
keyboard and headset. It detects devices automatically (including hot-plug) and writes changes to
the hardware as you make them.

| Device | What you can change |
|---|---|
| ATK / Compx mice (103 models, e.g. A9 Air) | polling rate, DPI stages + active stage, lift-off, debounce, motion sync, angle snapping, ripple control, long-distance mode, sleep; battery shown in tray |
| EVision keyboards (e.g. FEKER IK75) | effect, brightness, speed, colour / rainbow, direction, polling rate, Win-key lock, WASD swap |
| Akko 5075 V5 HE TMR (Rongyuan ry5088, 2.4G dongle) | effect, brightness, speed, colour / rainbow, polling rate, sleep; battery shown in tray |
| C-Media headsets (e.g. MCHOSE V9 PRO) | volume + mute, mic volume + mute, 10-band EQ with presets, surround, virtual bass, voice clarity, brilliance, adaptive volume, AI / mic noise reduction |
| Any other headset | volume + mute for headphones and mic |

Other mice and keyboards are listed as detected but have no settings.

## Run

```
dotnet build
src\Periphery.App\bin\Debug\net9.0-windows\Periphery.exe
```

Left-click the tray icon to open the flyout, right-click for *Start with Windows*, *Rescan* and
*Exit*. Close the vendor apps first so they don't fight over the device.

The flyout is a live 3D desk: hover a device to highlight it, click it for its settings, and use
*All settings* for the rest. The gear switches between 3D, Isometric and Strip views and sets the
frame cap. It runs in the Microsoft Edge WebView2 Runtime, which ships with Windows 11.

Headset DSP features load C-Media's `osConfLib.dll` from the MCHOSE HUB install (it isn't
redistributed here). Without MCHOSE HUB the headset still gets Windows volume controls.

## Checks

Warnings fail the build. `Directory.Build.props` turns on nullable analysis, the
`latest-recommended` .NET analyzers and the code-style rules in `.editorconfig`, so
`dotnet build` and `dotnet test` run every check CI runs. `global.json` pins the SDK so the
analyzer set matches CI.

## Layout

- `src/Periphery.Core` — protocols (`Mouse/`, `Keyboard/`, `Headset/`) and `DeviceManager`
- `src/Periphery.App` — WPF tray app; the flyout page is `Web/` (three.js r169, vendored)
- `src/Periphery.Diag` — prints every device's current state; `--rewrite` writes current values
  back unchanged to check write paths
- `tests/Periphery.Core.Tests` — packet and DPI encoding tests
- `docs/protocols.md` — what was reverse engineered and how

Logs: `%LOCALAPPDATA%\Periphery\periphery.log`. Flyout preferences: `settings.json` in the same folder.
