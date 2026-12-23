# Vendor protocols

How the vendor apps on this machine talk to their devices, and what Periphery reimplements.
Recovered from shipped artifacts with REA plus targeted reads of the bundled JavaScript; every
write path was then checked against the real hardware by writing current values back and re-reading
(`Periphery.Diag --rewrite`).

| Device | USB ID | Vendor app | Transport |
|---|---|---|---|
| ATK A9 Air (via "Wireless mouse 8k dongle-L") | 373B:11D9 | ATK HUB 3.1.4 (Electron) | WebHID, report 8 |
| FEKER IK75 ("RGB Keyboard", EVision controller) | 320F:5055 | none installed that supports it; ATK HUB knows the controller | WebHID, report 4 |
| MCHOSE V9 PRO (C-Media) | 291D:385D | MCHOSE HUB (Electron, bytecode-compiled main) | `osConfLib.dll` → C-Media driver |
| Akko 5075 V5 HE TMR (Rongyuan ry5088, via its 8K **Dongle**) | 38EE:0000 | Akko Cloud Driver v4 372.2.35 (Electron) | WebHID or `iot_manager`, feature report 0 |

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

## Keyboard — Rongyuan ry5088 protocol (Akko Cloud Driver v4)

Akko Cloud's renderer (`resources/app/dist/js`) holds the whole protocol. REA parsed all 752 bundles
(`analyze_javascript_application`, no parse failures). The command layouts below come from targeted
reads of three of them: `index.291e3a00.js` (device table, HID filters, the base classes `Jx` for a
device and `Q7` for a **Dongle**), `295b1b1f.js` (the ry5088 keyboard class with every
`FEA_CMD_*` id) and `ca6eb213.js` (the per-model subclasses). Static analysis covered everything
release 1 needs, so no USB capture was taken. REA did not go into the Rust `iot_manager` binaries.
The renderer uses them only as a gRPC pipe (`sendFeatureReport`/`getFeatureReport` on a device path)
whenever it doesn't use WebHID directly.

**Transport.** Vendor interface 2, usage page 0xFFFF, usage 2 (`MI_02`). It has one feature report,
id 0, with 64 data bytes (65 with the id byte). There are no input reports. Every exchange is a
`SetFeature` followed by a `GetFeature` 10 ms later. HID filters: **Dongle** 38EE:0000 (also 0002,
0004), wired keyboards 38EE:0001/0003/0005/0009/000A/0016/0040/0045.

**Frame.** A request is at least 9 bytes, zero-padded to 64:

```
[0] cmd  [1..6] args  [7] 0xFF - (Σ[0..6] & 0xFF)          "Bit7" checksum, used by every read
[0] cmd  [1..7] args  [8] 0xFF - (Σ[0..7] & 0xFF)          "Bit8", used by the lighting writes (0x07, 0x08)
```

A reply echoes `cmd` in byte 0. Akko Cloud doesn't match replies to requests. It serializes its
own exchanges in-process (`isUsing`) and only retries when nothing comes back; it checks the echo
only for the 0x8F id. Nothing coordinates two programs on the same **Dongle**, so Periphery adds its
own rule: a relayed reply counts only if byte 0 echoes the command, and the whole handshake is redone
otherwise (3 tries). `F7` has no echo, so its reply is accepted only when its flag bytes are 0/1 and
byte 6 is 0–3. A relayed reply read in its place fails that check.

**Through the Dongle.** The **Dongle** answers a few commands itself and relays the rest to the
paired keyboard (or mouse). Reaching the keyboard takes a handshake (`Q7.sendMsg`/`readMsg`):

1. Poll `F7` until the status says *can send* (up to 5 tries, 100 ms apart).
2. Send `F6 0A` to address the keyboard (`05` = mouse, `0D` = other).
3. Send the framed command.
4. Poll `F7` until it says *can read*, then send `FC` and read the feature report. That is the reply.

`F7` is dongle-local, and its reply has no echo:

| Byte | Meaning |
|---|---|
| 0 | 1 = a relayed reply is ready to read |
| 1 | keyboard battery % |
| 2 | mouse battery % |
| 3 | 0 = keyboard online (anything else: asleep, off or out of range) |
| 4 | 0 = mouse online |
| 5 | 1 = ready to relay a command |
| 6 | paired devices: 1 keyboard, 2 mouse, 3 both |
| 8 | 1 = the paired device is in RF bootloader |

Akko Cloud reads the keyboard bytes (1, 3) only when byte 6 is 1 or 3, and the mouse bytes (2, 4)
only when it is 2 or 3.

Akko Cloud polls `F7` every 2 s, and that is its only source for battery and online state. On a
direct (wired) connection the handshake is skipped and the framed command goes straight to the
keyboard (`Jx.sendMsg`). Battery is then reported as 100 %.

**Commands (reads).** Offsets are into the reply.

| Cmd | Name in Akko Cloud | Reply |
|---|---|---|
| 0x8F | `FEA_CMD_GET_USB_VERSION` | `[1..4]` device id (u32 LE, `FFFFFFFF` = none); `[7..8]` firmware (u16 LE); `[9]` 1 = in bootloader; `[11]` 1 = light sync supported (wired only) |
| 0x80 | `GET_RF_VERSION` | `[1..2]` RF firmware (u16 LE); 0 means none |
| 0x87 | `GET_LEDPARAM` | `[1]` effect, `[2]` 4 − speed, `[3]` brightness 0–4, `[4]` option << 4 \| colour mode, `[5..7]` RGB |
| 0x83 | `GET_REPORT` | `[2]` polling code: 0 = 8000, 1 = 4000, 2 = 2000, 3 = 1000, 4 = 500, 5 = 250, 6 = 125 Hz |
| 0x91 | `GET_SLEEPTIME` | u16 LE seconds: `[8]` Bluetooth sleep, `[10]` 2.4G sleep, `[12]` Bluetooth deep sleep, `[14]` 2.4G deep sleep |
| 0x84 | `GET_PROFILE` | `[1]` active profile |
| 0x89 | `GET_KBOPTION` | `[1]` OS mode (0 Win, 1 Mac, 2 iOS, 3 Android), `[2]` Fn layer, `[3]` anti-mistouch, `[4]` RT stabilisation ÷ 25, `[5]` WASD swap |
| 0xF1 | (dongle id) | `[1..2]` dongle id (u16 LE). Akko Cloud asks only the boot dongles 3151:5016/501A. This **Dongle** doesn't answer it. |

The matching writes are `cmd & 0x7F` with the same layout: 0x03 polling (code in `[2]`), 0x07
lighting, 0x11 sleep, 0x04 profile, 0x09 options. Periphery sends 0x03, 0x07 and
0x11, all with the layout of their read. 0x11 sends all four times.

**Writes.** A write goes through the same handshake as a read, up to step 3; the keyboard doesn't confirm
it. Akko Cloud assumes it landed. Periphery reads the block back and reports the write as failed when it
differs. Writes are guaranteed only with Akko Cloud closed: it polls the same **Dongle**, and a write it
interrupts is lost without a trace. `Periphery.Diag --rewrite keyboard` writes the current values back.

**Identification.** The keyboard's 0x8F device id (not the USB PID) is the key into Akko Cloud's
model table, the `Ct` array in `index.*.js`: `{id, vid, pid, name, displayName, lightLayout, other}`.
`tools/harvest-akko-models.mjs` extracts its 504 ry5088 entries into
`src/Periphery.Core/akko_models.json`. Rerun it after an Akko Cloud update and don't edit the JSON by
hand. This keyboard answers id 3800, `ry5088_akko_5075_us_tmr_3m_8k_8k_ry1049es`, "5075 V5 HE TMR".
Its table entry gives vid/pid 3151:5030, not 38EE:0001, which suggests the cable enumerates under
Rongyuan's own VID (not checked).

**Lighting.** `[1]` indexes Akko Cloud's `LightList`: 0 Off, 1 Always on, 2 Breath, 3 Neon, 4 Wave,
5 Ripple, 6 Raindrop, 7 Snake, 8 Press action, 9 Converge, 10 Sine wave, 11 Kaleidoscope,
12 Line wave, 13 User picture, 14 Laser, 15 Circle wave, 16 Dazzling, 17 Rain down, 18 Meteor,
19 Press action off, 20 Music 3, 21 Screen colour, 22 Music 2, 23 Train, 24 Fireworks,
25 User colour. The model's `lightLayout` (`ge` for this one) lists which of them it offers.
Brightness and speed run 0–4. In `[4]`, the low nibble is the colour mode and the high nibble the
effect's option (direction or pattern). The mode values depend on the model class: for this one
(`J8` → `i`) 8 is a fixed colour from `[5..7]`, 7 is "dazzle" (rainbow), and 0–6 pick a preset
colour (red, green, blue, orange `FF5500`, purple `7700FF`, yellow, white). Akko Cloud writes white as
`FAFFFA` and reads `FAFFFA` back as white.

Akko Cloud's `setLightSetting` sends 0x07 as `[1]` effect, `[2]` 4 − speed, `[3]` brightness,
`[4]` option << 4 | colour mode, `[5..7]` RGB and the "Bit8" checksum in `[8]`. The options per effect in
`ge` are: Snake 0–1 (zigzag, spiral), Wave 2–3 (down, up), Kaleidoscope 0–1 (outward, inward), Circle wave
0–1 (counter-clockwise, clockwise), Fireworks 0–1 (right, left); every other effect sends 0. Always on
has no speed, and Neon has neither colour nor rainbow. Periphery doesn't offer User picture, Music 2 and
Screen colour, which need Akko Cloud to draw or stream them.

**Sleep times.** Akko Cloud calls the first 2.4G time the "close backlight" time and offers 1–60 minutes.
For this model it offers a deep-sleep time over Bluetooth only (10–60 minutes), so Periphery changes just the
2.4G sleep time and sends the other three back as read.

**Wired USB (#68).** The command set and frame are the same (`Jx` sends the framed command as a
feature report). Only the dongle handshake drops out.

**On the real keyboard (Akko Cloud closed).** `F7` → `00 28 00 00 01 01 01`: 40 %, keyboard online,
mouse slot offline, ready to relay, keyboard paired. `8F` → id `00000ED8` (3800), firmware `0x0511`.
`87` → `01 04 00 08 FF 59 00`: Always on, speed 0, brightness 0, fixed colour `FF5900`. `83` → 8000 Hz.
`91` → sleep 120 s and deep sleep 780 s on both links. `80` → 0 (no RF version).

**With Akko Cloud running.** The probe opens the **Dongle** beside it; `lockDevice` doesn't keep it
out. Back-to-back runs with Akko Cloud closed and then open gave the same model, firmware, lighting
(brightness 4, `FFD4CC` after a lighting change between sessions), polling and sleep values. One run
in three timed out on `91` (no reply that echoed it) and printed no value rather than a wrong one; a
retry read it. A driver should expect the odd timeout while Akko Cloud polls and retry.

## Not verified

- EQ gain units and band centre frequencies (labels assume the usual C-Media 31 Hz–16 kHz set).
- Keyboard effect numbering: names come from ATK's list for EVision boards (1–20 and 29 in ATK HUB's
  `main/app.asar`). This keyboard reports effect 21, which ATK never offers and names nowhere, so it is
  shown as "Unlisted" and only kept in the list while it's the current effect.
- Akko: that brightness 0 is the dimmest lit level and not off. The keyboard reports 0 with
  "Always on", and Akko Cloud offers 0–4.
- Akko: the firmware display form. Akko Cloud compares `0x0511` as the hex digits "511".
- Akko: that the wired path answers the same frames (#68). On the cable this keyboard enumerates as
  `38EE:0001` with a vendor `MI_02` like the dongle's, not the table's 3151:5030; nothing was sent to it.
- Akko: the Bluetooth path (`55`-prefixed output reports, battery in input report `77`). It is out of
  scope and was only read.
- Akko: the writes 0x04 and 0x09. They come from the code only, and Periphery doesn't send them.
- Akko: that 0x03, 0x07 and 0x11 change a value. They were sent to the real keyboard with its current
  values, which read back unchanged; that alone can't tell a landed write from an ignored one.
