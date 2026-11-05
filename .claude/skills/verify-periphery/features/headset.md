# Headset audio

On a headset tab the user changes headphone volume and mute, microphone volume and mute, and on
C-Media headsets (MCHOSE V9 PRO with MCHOSE HUB installed) the 10-band equalizer with presets
and the sound and microphone effects. Volume and mute are the Windows endpoint's, so Windows
shows the same change.

## Sub-features

- `hs-volume` the `Volume` slider and `Mute headphones` change the headphone endpoint.
- `hs-mic` the `Mic level` slider and `Mute microphone` change the mic endpoint.
- `hs-eq-preset` the `Equalizer preset` combo (`Flat`, `Bass boost`, `Footsteps (FPS)`, `Voice`, `Treble boost`, `Music (V-shape)`) sets all ten bands and turns the Equalizer on. After a band is dragged the preset shows `—`.
- `hs-eq-band` dragging one slider in `Bands` (`31 band` … `16k band`) changes that band (±12 dB).
- `hs-eq-toggle` the `Equalizer` switch enables/disables the EQ.
- `hs-effects` switches under `Effects` (`Virtual 7.1 surround`, `Virtual bass`, `Voice clarity`, `Audio brilliance`, `Adaptive volume`) and `Microphone effects` (`AI noise reduction`, `Mic noise reduction`).

## How to get to it (user POV)

- Open the flyout and select the headset tab (`MCHOSE V9 PRO`).
- Volume and mute are also visible in Windows' volume flyout and Sound settings.

## Driving it with ui.ps1

Preconditions:

- The headset tab exists; Diag prints `speaker '…'` and, for C-Media, `eq=[…]`.
- The log has `Loaded C-Media ConfLib from` for EQ and effects; without it those sections are absent.

- **Volume.** `ui show; ui tab "V9 PRO"; ui slide Volume 40; diag`. The `speaker` line shows 40%. Restore.
- **Mute.** `ui invoke "Mute headphones"; diag`, then again to unmute. The `speaker` line shows muted, then not.
- **Mic.** `ui slide "Mic level" 60; diag` and `ui invoke "Mute microphone"; diag`. The `mic` line changes.
- **EQ switch.** `ui toggle Equalizer on; diag`. `eqEnabled=True`.
- **Preset.** `ui select Preset "Bass boost"; diag`. `eq=[6, 5, 4, 2, 0, …]`. Restore with `ui select Preset Flat`, then the baseline `Equalizer` state.
- **Band.** `ui slideat <index of '500 band'> 3; diag`, the index looked up in the same command. The fifth value in `eq=[…]` is 3.
- **Effects.** `ui toggle "Virtual bass"; diag`. The `Virtual bass:` line flips. Toggle back.
- **Proof.** Record with `capture.py record hs-writes.gif`, save Diag outputs as `hs-<id>-diag.txt`. Final Diag matches the baseline.

## Gotchas

- The EQ preset combo's row label is `Preset`, not `Equalizer preset` (that's its accessible name).
- Hearing the effect needs the headset on: BLOCKED — needs human for audible checks.
- The band sliders are disabled while the Equalizer is off; switch it on first.
- A non-C-Media headset only gets volume and mute; EQ and effects missing there is correct.
