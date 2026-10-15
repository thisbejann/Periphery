# Avalonia prototype: findings

`src/Periphery.Avalonia` is a throwaway port of the flyout and tray icon to Avalonia 12.1.4. It exists to answer one question: is a full port from WPF worth it? It is not in `Periphery.sln`. Build it with `dotnet build src/Periphery.Avalonia`. It runs beside the WPF app with its own window title (`Periphery Avalonia`) and no single-instance mutex.

Measured on 2026-10-16 on the dev machine (Windows 11, one 2560x1440 display at 100% scaling) against the real ATK A9 Air, RGB keyboard and MCHOSE V9 PRO.

## What ported cleanly

- **Periphery.Core.** It runs unchanged. The prototype reads and writes all three devices.
- **View models.** `MouseViewModel` and `HeadsetViewModel` compile into the prototype unchanged as linked files. `DeviceViewModel`, `KeyboardViewModel` and `MainViewModel` needed 37 changed lines between them. Each change swaps a WPF type for its Avalonia twin: `Color`, `Brush`, `ImageSource` to `Bitmap`, `DispatcherTimer`, and `Dispatcher` to `Dispatcher.UIThread`. Moving those types out of the view models would let both UIs share all five files.
- **Markup.** `FlyoutWindow.xaml` (717 lines) became 577 lines of AXAML with the same layout and bindings. Styles went from 1344 lines to 491, mostly because Avalonia transitions replace WPF's storyboard pairs. The port is mechanical. `Visibility` and its converters become `IsVisible` with `!` or the built-in `ObjectConverters`. Named styles become style classes.
- **Compiled bindings.** A wrong property name fails the build, not the run. WPF finds these only at runtime.
- **Device writes.** Toggling "Lock Windows key", "Equalizer" and "Mute microphone" in the Avalonia flyout changed `winLock`, `eqEnabled` and the mic mute in `Periphery.Diag`. Toggling them back restored a Diag dump identical to the baseline.
- **Tray icon.** Avalonia's `TrayIcon` replaces the WinForms `NotifyIcon`, so the app drops WinForms. Left click opens the flyout. Right click shows a native menu. The tooltip shows the multi-line device summary. The flyout hides when it loses focus.
- **Flyout position.** `Screens.Primary.WorkingArea` plus `Position` puts the window in the same pixels as WPF's `SystemParameters.WorkArea`. The screenshots overlap exactly.

## What did not port cleanly

- **Animations.** Avalonia has CSS-style cubic-bezier easing built in (`SplineEasing`), so `CubicBezierEase` goes away. The flyout rise, the card stagger and the switch knob are ported. The gliding tab indicator, press-to-scale on buttons and the spinning orbit on the empty state are not. Each needs code-behind similar in size to `Motion.cs`.
- **Fluent theme fights.** Stock controls (combo boxes, the speed slider, the EQ sliders, text boxes) come from Avalonia's Fluent theme, not from Periphery's templates. The combo chevrons and slider knobs look different. Overriding a Fluent resource with the wrong type fails at runtime. One `SolidColorBrush` set for the `SystemAccentColor` key, which Fluent expects to be a `Color`, emptied every device card with only a trace-log warning. Matching WPF exactly would mean restyling about six more controls.
- **Radial opacity masks.** The colour glow behind the product shot rendered as nothing with WPF's `OpacityMask` approach. A radial gradient brush built from the tint works and looks the same.
- **Mica and acrylic.** Avalonia exposes them through one property, `TransparencyLevelHint`, which WPF does not have. Run with `--acrylic` to try it. The blur fills the whole window rectangle, including the 12 px shadow margin outside the rounded panel. The panel would need to drop its custom shadow and use the system rounded corners for acrylic to look right. The WPF app does not use a backdrop today, so this is a possible gain, not a gap.
- **DPI.** Not measured. The display runs at 100% scaling. The positioning code converts physical pixels with `Screen.Scaling`, but nobody has tested it above 100%.
- **Verification tooling.** `verify-periphery` finds the app by the process name `Periphery` and the window title `Periphery`. `ui.ps1 key` and the `session.ps1` checks cannot see the prototype. UI Automation works, though. Tabs expose `SelectionItem` and switches expose `Toggle`, so the skill would need only a name change after a real port.
- **Trimming.** A trimmed self-contained build starts and finds the keyboard and headset. It loses the mouse, because `AtkMouseCatalog` reads its JSON with reflection, which trimming disables. A source-generated `JsonSerializerContext` in Core would fix it. The same fix is the first step towards Native AOT.

## Numbers

Release builds. Each run starts the process, times it until the flyout window is visible, waits 10 s for the device scan, then reads memory. Medians of 5 runs. The first Avalonia run after a build took 2.5 s (cold disk cache) and is excluded.

| Build | Window visible | Working set | Private bytes | Size on disk (no `.pdb`) |
| --- | --- | --- | --- | --- |
| WPF, framework-dependent | 550 ms | 155 MB | 111 MB | 2.6 MB |
| Avalonia, framework-dependent | 906 ms | 149 MB | 136 MB | 29 MB |
| Avalonia, framework-dependent, ReadyToRun | 490 ms | 152 MB | 144 MB | 46 MB |
| WPF, self-contained | not measured | | | 171 MB |
| Avalonia, self-contained | not measured | | | 104 MB |
| Avalonia, self-contained, trimmed, ReadyToRun (mouse broken) | 494 ms | 134 MB | 136 MB | 59 MB |

What limits each number:

- **Startup.** The gap is JIT time. The shared WPF framework ships precompiled, and the Avalonia NuGet assemblies do not. ReadyToRun on the Avalonia build removes the gap.
- **Size.** The framework-dependent WPF app is small because WPF ships with the Windows Desktop runtime the user installs. Avalonia carries its own renderer, Skia (11 MB) plus HarfBuzz and ANGLE. Self-contained, Avalonia is the smaller of the two.
- **Memory.** Working set is within 6 MB of WPF. Private bytes run 25 to 33 MB higher, which fits Skia's own caches. Some runs landed 20 MB higher than the median on both apps, which looks like GC timing.

## Recommendation

Don't do a full port now. Do the cheap preparation that keeps the option open.

The port is feasible and mostly mechanical. A prototype built in one session reached close visual parity, real device control and a working tray icon. It does not buy anything the users of a Windows-only tray app would notice. Startup only matches WPF with ReadyToRun. Memory is about the same. The download grows by 27 to 44 MB unless the app ships self-contained. The real gains are for maintainers. They are compiled bindings, terser styles, dropping WinForms, an acrylic or Mica option, and a path to self-contained, trimmed or AOT builds that WPF can never take. Those matter if Periphery should run on another OS or ship without a runtime installer. Neither is a goal today.

Worth doing regardless:

1. Move WPF types (`Color`, `ImageSource`, `DispatcherTimer`, `Dispatcher`) out of the view models behind small interfaces. Then the view models are UI-neutral, and a later port only rewrites views.
2. Make `AtkMouseCatalog` use a source-generated `JsonSerializerContext`, so Core survives trimming.

Revisit the port if cross-platform support or a self-contained download becomes a goal.
