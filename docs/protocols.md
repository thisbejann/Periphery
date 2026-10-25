# Vendor protocols

How the three vendor apps on this machine talk to their devices, and what Periphery reimplements.
Recovered from shipped artifacts with REA plus targeted reads of the bundled JavaScript; every
write path was then checked against the real hardware by writing current values back and re-reading
(`Periphery.Diag --rewrite`).

| Device | USB ID | Vendor app | Transport |
|---|---|---|---|
| ATK A9 Air (via "Wireless mouse 8k dongle-L") | 373B:11D9 | ATK HUB 3.1.4 (Electron) | WebHID, report 8 |
| FEKER IK75 ("RGB Keyboard", EVision controller) | 320F:5055 | none installed that supports it; ATK HUB knows the controller | WebHID, report 4 |
| MCHOSE V9 PRO (C-Media) | 291D:385D | MCHOSE HUB (Electron, bytecode-compiled main) | `osConfLib.dll` → C-Media driver |

FEKER Driver 1.0.0 (Rongyuan, `iot_driver.exe` over gRPC) is installed but only lists Rongyuan
VIDs (0x0461/0x05AC/0x0C45/0x3151) with 65-byte feature reports; it does not drive this keyboard.

## Mouse — Compx protocol (ATK HUB controller `fft`)

The renderer bundle `resources/main/app.asar → static/index-*.js` selects controller `fft` for
`vendorId 14139, productId 4569, usagePage 0xFF04` ("Wireless mouse 8k dongle-L").

Report id 8, 16-byte payload on the 0xFF02 collection:

```
[0] cmd  [1] status  [2..3] EEPROM address (BE)  [4] len  [5..14] data  [15] 0x55 - (8 + Σ[0..14])
```

Commands: 1 identify (dongle answers `cid, mid` of the paired mouse; A9 Air = 1,21), 3 online,
4 battery (`level, charging, mV BE`), 7/8 set/get EEPROM, 18 mouse firmware, 22/23 long-distance.
EEPROM values are stored as `(value, 0x55 - value)` pairs:

| Addr | Contents |
|---|---|
| 0 | report rate code (1=1k, 2=500, 4=250, 8=125, 16=2k, 32=4k, 64=8k), stage count, active stage |
| 10 | lift-off: PAW3950 Ultra 1–11 = 0.7–1.7 mm in 0.1 mm steps; other sensors 1 = 1 mm, 2 = 2 mm, 3 = 0.7 mm (PAW3950 only) |
| 12/20/28/36 | DPI stages, two per block as `x, y, ex, 0x55-(x+y+ex)` |
| 169 | debounce ms, motion sync, LED-off ÷10 s, angle snapping, ripple control |
| 181 | sensor sleep enabled, sensor sleep ÷10 s, sensor mode |

DPI packing depends on the sensor (ATK `Rmn`/`Umn`). PAW3950 Ultra: ≤10 000 in 10-DPI steps
(`v/10-1`), ≤30 000 as `(v-10050)/50` with flag 0x02, above that halved with flag 0x01; bits 8–9
of the step count live in `ex` bits 2–3 (x) / 6–7 (y). Commands that reach the mouse time out
while it sleeps; only dongle-local commands (1, 3, 29) answer then.

**Colourway (skin).** Not stored on the mouse. ATK HUB keeps the colourway picked on its device page
in its renderer's `localStorage` (`%APPDATA%\ATK-HUB\Local Storage\leveldb`), keyed by model name:
`"ATK A9 Air" → "Phantom Orange"`. With no saved value it shows the first skin in the model's list.
The lists live in the device definitions in `main/app.asar` (`custom.skin`: label, value, swatch
`icon`, image). For the A9 Air (VID 14139, PID 4618, cid/mid 1,21) they are Black `#000000`, White
`#ffffff`, Night White and Phantom Orange `#f68641`. The images load from
`https://cdn.atk.pro/device/ossAssets/a9/<name>.webp`. Periphery reads the value with
`ChromiumLocalStorage` (LevelDB tables + log, Snappy) and ships PNGs of the two shots ATK HUB had
cached: `a9/black`, `a9/phantom-orange`. Other skins fall back to the generic tile.

## Keyboard — EVision protocol (ATK HUB controller `_it`)

Report id 4, 63-byte payload on the 0xFF1C/0x92 collection:

```
[0..1] request code (LE, echoed)  [2] cmd  [3] len  [4..5] offset (LE)  [6] 0  [7..62] data
```

Command 5 reads and 6 writes the 56-byte function block: 1 effect, 2 brightness 0–4,
3 speed 0–4 (inverted), 4 direction, 5 rainbow, 6–8 RGB, 19 WASD swap, 21 Win lock,
22 polling (0=1000 … 3=125 Hz). ATK clears byte 44 before writing; Periphery does the same and
otherwise writes back unknown bytes unchanged. A reply with cmd 0xFF is an error.

## Headset — C-Media osConfLib (MCHOSE HUB)

MCHOSE HUB's main process is V8 bytecode, but its koffi prototypes survive as strings:

```
int ConfLibInitWithGUID(GUID driverInterfaceGUID)
int CreateDeviceList()
int GetDeviceCount(int, uint*)             // 0 = render, 1 = capture
int GetDeviceById(int, int, DEVICEINFO*)   // DEVICEINFO is 16 bytes
int PropertyControl(DEVICEINFO, wchar_t*, void**, void**, unsigned char)
```

The interface GUID is the private one registered by the BLK2025GHS driver on the audio function:
`{19a9eee1-2ae3-44c2-98a1-019324bc0608}`. `PropertyControl` takes pointers to *slots* holding
buffer pointers. Op 0 reads a wide string; op 1 writes a raw int32 (a wide string there is read as
its first code unit, e.g. "0" → 48). Property names: `Enable_EQ_GFX`, `EQ_Slider1..10`,
`Enable_CONLAB_HPSPK_LFX` (surround), `Enable_VIRTUALBASS_LFX`, `Enable_VOICECLARITY_LFX`,
`Enable_AUDIOBRILLIANT_LFX`, `Enable_ADAPTIVEVOLUME_GFX`, and on the mic `AI_NR_Enable`, `NR_Enable`.
The driver does not clamp values, so Periphery limits EQ gains to ±12.

**Battery and power.** These come from the dongle's HID side, not osConfLib. MCHOSE HUB's web UI
(`www.mchose.com.cn/assets/purify.es-*.js`, functions `q7t`/`$7t`) sends output report 0x55
`[0x65, 1, 0…]` (63-byte payload) on collection 5 (`MI_00&COL05`). The dongle answers with input report
0x55 `[0x65, level %, state]`: state 2 is on battery, 3 charging, 4 fully charged, 26 asleep. No answer
within the timeout means the headset is off or out of range. The dongle can also send that report
unprompted when the state changes; Periphery polls instead. HUB only asks when the model's dongle
firmware is at least the version in its `getP8VersionConfig` table; the V9 PRO answers. On the real
headset: `55-65-5A-02` → 90 %, on battery.

There is no power-off command. MCHOSE HUB's web UI, its main process and the C-Media driver have
nothing for it, and the newer headset protocol (report 0xAA, used by the V9 PRO 2 and R9) covers
EQ, lighting, screen and battery only. A headset that is off also has its radio off, so the dongle
couldn't turn it back on anyway.

**Colourway.** Not stored on the headset either. MCHOSE HUB saves its device list in
`%APPDATA%\MCHOSEHUB\files\config\mc_main_store_key.json` (plain JSON): each `webIndexList` entry
has `productName` (`"MCHOSE V9 PRO"`), a `colorList` of `{color, pic}` (colour id + CDN image under
`cdn.mchose.com.cn/configCenter/assets/img/headset/`) and `checkIndex`, the entry it shows.
`McHoseHeadsetSkins` maps the colour ids to cropped copies of the six V9 shots taken from MCHOSE
HUB's HTTP cache. That `checkIndex` is the picked colour is inferred from the store layout (the
renderer is remote); not yet confirmed by changing the colour in MCHOSE HUB.

## Not verified

- EQ gain units and band centre frequencies (labels assume the usual C-Media 31 Hz–16 kHz set).
- Keyboard effect numbering: names come from ATK's list for EVision boards (1–20 and 29 in ATK HUB's
  `main/app.asar`). This keyboard reports effect 21, which ATK never offers and names nowhere, so it is
  shown as "Unlisted" and only kept in the list while it's the current effect.
