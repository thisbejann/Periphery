# Keyboard lighting and keys

On an EVision keyboard tab the user changes the lighting effect, brightness, speed, direction,
colour (swatch, hex or rainbow), polling rate, the Windows-key lock and the WASD/arrow swap.
Every write sends the keyboard's whole config block.

## Sub-features

- `kb-effect` the `Effect` combo lists ATK HUB's effects by number and name (`5 · Breathing`, `6 · Static`) and switches the effect.
- `kb-brightness` the `Brightness` slider and its `Brightness down`/`Brightness up` buttons change brightness (0–4).
- `kb-lighting` `Speed`, `Reverse direction` and `Rainbow colors` change the effect's parameters.
- `kb-color` a swatch in `Colour` (named `Colour #RRGGBB`) or a value in the `Hex` box sets the colour.
- `kb-polling` the keyboard's `Polling rate` combo changes its report rate.
- `kb-winlock` `Lock Windows key` toggles the lock.
- `kb-wasd` `Swap WASD and arrows` toggles the swap.
- `kb-debounce-race` a brightness change followed at once by a Win-lock change keeps both.

## How to get to it (user POV)

- Open the flyout and select the keyboard tab (`FEKER IK75`).

## Driving it with ui.ps1

Preconditions:

- The keyboard tab exists and Diag prints an `effect=` line for it.

- **Effect.** `ui show; ui tab "FEKER IK75"; ui select Effect Breathing; diag`. Diag's `effect=` changes to Breathing's number (5).
- **Brightness.** `ui show; ui tab "FEKER IK75"; ui slide Brightness 2; diag`, then `ui show; ui invoke Back; ui invoke "Brightness up"; diag` (the card on the desk). `brightness=` reads 2 then 3. Restore with `ui show; ui slide Brightness <baseline>`.
- **Colour.** `ui type "Hex" "#FF8800"; diag`. `color=#FF8800`. Then pick a swatch with `ui dump` / `ui press <index>` and read back again.
- **Win-lock and WASD.** `ui toggle "Lock Windows key"; diag` and `ui toggle "Swap WASD and arrows"; diag`. `winLock=` and `wasdSwap=` flip.
- **Debounce race.** `ui slidetoggle Brightness "Lock Windows key" 1; diag`. Diag shows **both** the new brightness and the flipped `winLock=`.
- **Proof.** Record with `capture.py record kb-writes.gif`, save Diag outputs as `kb-<id>-diag.txt`, and restore every value through the flyout. Final Diag matches the baseline.

## Gotchas

- Whether the LEDs actually change needs eyes on the keyboard: BLOCKED — needs human unless the user confirms.
- The row label for the hex box is `Hex`; `ui type` matches the label before it.
- Effect numbers are firmware specific; compare against the baseline dump, not a fixed table.
