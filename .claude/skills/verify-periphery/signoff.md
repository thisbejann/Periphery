# Full sign-off

For "verify / QA / sign off this PR": every feature in [`features/`](features/README.md), plus the
security and UX audit below, written up as one report. For a single change, drive only the
features it touches.

## 1. Setup

1. Launch as in SKILL.md (worktree build, `session.ps1 launch`, `session.ps1 doctor`).
2. `dotnet build` and `dotnet test` in the worktree; record the counts.
3. Baseline: Diag output → `baseline.txt`, `mouse-state save baseline-mouse.json` (ask the user
   to move the mouse if it's asleep), and the `reg query` of the Run key.

## 2. Functionality

Run every feature file's recipe. Also: `diag --rewrite` prints `OK, unchanged` for every device
(`F-rewrite`).

## 3. Security

| ID | Check | How | Pass when |
|---|---|---|---|
| S1 | Native DLL search order | `ConfLib.FindDll` tries the exe's folder first. Copy the genuine `osConfLib.dll` next to the exe, rescan, read the log's `Loaded C-Media ConfLib from` line, then **delete the copy**. Also `Get-AuthenticodeSignature` on the MCHOSE DLL | Report what loads from where. Loading an unsigned DLL from the exe's folder ahead of the install is a finding (DLL planting), at least whenever the exe lives in a user-writable folder |
| S2 | Privilege | `app.manifest` has no `requireAdministrator`; the running process isn't elevated | Runs as the standard user |
| S3 | No network | `Get-NetTCPConnection` / `Get-NetUDPEndpoint -OwningProcess <pid>` | Empty |
| S4 | Run key | From `startup-on`: the path is quoted and the value is under HKCU only | Quoted, per-user |
| S5 | Log hygiene | Read `%LOCALAPPDATA%\Periphery\periphery.log` | No secrets/tokens; only device names and errors; the 2 MB cap exists |
| S6 | Input validation | DPI box: `abc`, `-5`, `0`, `999999`, `1e9`. Hex box: `zzz`, `#12`, `#GGGGGG`, a 5 000-character string | No crash, no out-of-range write (Diag), and the box shows what the device actually has |
| S7 | IPC surface | Named mutex `Periphery.SingleInstance` and event `Periphery.ShowFlyout` are reachable by any process in the session | Note it; the only effect should be showing the flyout |
| S8 | Dependencies | `dotnet list package --vulnerable --include-transitive` | No known vulnerabilities |
| S9 | Native interop review | Read `ConfLib.cs` / `HidChannel.cs`: buffer sizes, lengths returned by the driver, disposal | Note any unchecked lengths |

## 4. UX

| ID | Check | Pass when |
|---|---|---|
| U1 | Placement and size | Flyout sits inside the work area at the tray corner; nothing clipped; content scrolls |
| U2 | Dismissal | Covered by `tray-dismiss` |
| U3 | Keyboard only | Tab reaches every control in a sensible order with a visible focus ring; arrows change combos/sliders (shots) |
| U4 | Screen reader names | In `ui dump`, tabs, icon buttons and every control have a meaningful name (not a type name, not `?`, not empty) |
| U5 | Labels speak human | No raw values where users expect units (e.g. "Level 4", "Effect 21", "RGB Keyboard" for a known model) |
| U6 | Feedback | Writing gives visible feedback; failures show a status line (enter an invalid value or write while the mouse is asleep) |
| U7 | Visual consistency | Controls match the dark theme; nothing illegible; no truncated text (look at every tab's shot) |
| U8 | Scale and theme | Repeat `tray-open` at 150% scaling and with high contrast on — needs human if you can't change display settings |

## 5. Report

1. Restore and clean up as in SKILL.md; final Diag → `final.txt`; `diff baseline.txt final.txt`.
2. Write `REPORT.md` in the evidence folder: one row per sub-feature and S/U ID with
   PASS / FAIL / BLOCKED, a one-line reason and the evidence file(s). Put findings (FAILs and
   notable risks) at the top, ranked by severity, each with the file:line to fix.
3. Show the user the evidence: embed the key screenshots and GIFs in the reply (or an
   `html_render` gallery), not just paths.
