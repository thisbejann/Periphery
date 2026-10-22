// The 3D desk: one three.js scene with procedural models of the mouse, keyboard, headset, monitor and PC.
// It knows nothing about the app; flyout.js feeds it device state through setScene() and listens to picks.
import * as THREE from './vendor/three/three.module.min.js';
import { RoundedBoxGeometry } from './vendor/three/addons/RoundedBoxGeometry.js';
import { RoomEnvironment } from './vendor/three/addons/RoomEnvironment.js';
import { mergeGeometries } from './vendor/three/addons/BufferGeometryUtils.js';

export const DEVICES = ['headset', 'keyboard', 'mouse'];

// EVision effect ids (EvisionKeyboard.KnownEffects) → the look the 3D keys simulate. The keyboard reports
// only effect, colour, brightness, speed and direction, never per-key colours, so these approximate the
// firmware's patterns. Ids not listed here (Custom, unlisted modes) show the colour steadily.
const FX = {
  1: 'wave', 2: 'clouds', 3: 'bars', 4: 'snow', 5: 'breathe', 6: 'static', 7: 'snow', 8: 'ripple', 9: 'scan', 10: 'ripple',
  11: 'ripple', 12: 'breathe', 13: 'scan', 14: 'wave', 15: 'rain', 16: 'ripple', 18: 'wave', 20: 'off', 29: 'bars',
};

const clamp = (v, a, b) => Math.max(a, Math.min(b, v));

export function createEngine() {
  const V3 = THREE.Vector3, PI = Math.PI;
  // What the scene shows. A null device isn't connected: its model dims.
  //   keyboard { effect, brightness 0–4, speed 0–4, rainbow, reverse, color }, mouse { hex }, headset { hex, micMuted, volume }
  let sc = { fps: '60', reduceMotion: false, keyboard: null, mouse: null, headset: null };

  const canvas = document.createElement('canvas');
  const renderer = new THREE.WebGLRenderer({ canvas, antialias: true, alpha: true, powerPreference: 'low-power' });
  renderer.setPixelRatio(Math.min(2, devicePixelRatio));
  renderer.toneMapping = THREE.ACESFilmicToneMapping; renderer.toneMappingExposure = 1.05;
  renderer.outputColorSpace = THREE.SRGBColorSpace;
  const scene = new THREE.Scene();
  const pmrem = new THREE.PMREMGenerator(renderer);
  scene.environment = pmrem.fromScene(new RoomEnvironment(), 0.04).texture;
  scene.environmentIntensity = 0.5;
  const persp = new THREE.PerspectiveCamera(30, 1, 0.1, 500), ortho = new THREE.OrthographicCamera(-1, 1, 1, -1, 0.1, 400);

  // ── helpers ──
  let seed = 11; const rnd = () => { seed = seed + 0x6D2B79F5 | 0; let t = Math.imul(seed ^ seed >>> 15, 1 | seed); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0) / 4294967296; };
  const std = (color, o = {}) => new THREE.MeshStandardMaterial({ color, roughness: 0.55, metalness: 0.05, ...o });
  const phys = (color, o = {}) => new THREE.MeshPhysicalMaterial({ color, roughness: 0.4, ...o });
  const basic = (color, o = {}) => new THREE.MeshBasicMaterial({ color, toneMapped: false, ...o });
  const additive = (map, color = 0xffffff, o = {}) => basic(color, { map, transparent: true, blending: THREE.AdditiveBlending, depthWrite: false, ...o });
  const add = (parent, geo, mat, p = [0, 0, 0], r = [0, 0, 0], s = null) => { const m = new THREE.Mesh(geo, mat); m.position.set(...p); m.rotation.set(...r); if (s) m.scale.set(...s); parent.add(m); return m; };
  const rbox = (w, h, d, r = 0.06, seg = 3) => new RoundedBoxGeometry(w, h, d, seg, Math.min(r, w / 2 - 1e-3, h / 2 - 1e-3, d / 2 - 1e-3));
  const v3 = p => p.isVector3 ? p : new V3(...p);
  const curve = pts => new THREE.CatmullRomCurve3(pts.map(v3));
  const tube = (pts, r, seg = 48, rs = 8) => new THREE.TubeGeometry(curve(pts), seg, r, rs);
  const lathe = (pts, seg = 48) => new THREE.LatheGeometry(pts.map(([x, y]) => new THREE.Vector2(x, y)), seg);
  const flat = (w, d) => new THREE.PlaneGeometry(w, d).rotateX(-PI / 2);
  const rrShape = (w, h, r) => { const s = new THREE.Shape(), x = -w / 2, y = -h / 2; s.moveTo(x + r, y); s.lineTo(x + w - r, y); s.quadraticCurveTo(x + w, y, x + w, y + r);
    s.lineTo(x + w, y + h - r); s.quadraticCurveTo(x + w, y + h, x + w - r, y + h); s.lineTo(x + r, y + h); s.quadraticCurveTo(x, y + h, x, y + h - r); s.lineTo(x, y + r); s.quadraticCurveTo(x, y, x + r, y); return s; };
  const ctex = (w, h, draw, srgb = true) => { const c = document.createElement('canvas'); c.width = w; c.height = h; draw(c.getContext('2d'), w, h);
    const t = new THREE.CanvasTexture(c); if (srgb) t.colorSpace = THREE.SRGBColorSpace; t.anisotropy = 8; return t; };
  const radial = stops => ctex(128, 128, g => { const gr = g.createRadialGradient(64, 64, 0, 64, 64, 64); stops.forEach(([o, c]) => gr.addColorStop(o, c)); g.fillStyle = gr; g.fillRect(0, 0, 128, 128); });

  // ── textures (all procedural, nothing to ship) ──
  const T = {
    blob: radial([[0, 'rgba(0,0,0,.78)'], [.45, 'rgba(0,0,0,.4)'], [1, 'rgba(0,0,0,0)']]),
    glow: radial([[0, 'rgba(255,255,255,1)'], [.3, 'rgba(255,255,255,.42)'], [1, 'rgba(255,255,255,0)']]),
    floor: radial([[0, 'rgba(59,130,246,.22)'], [.5, 'rgba(40,70,140,.08)'], [1, 'rgba(0,0,0,0)']]),
    rectShadow: ctex(256, 128, g => { g.filter = 'blur(11px)'; g.fillStyle = 'rgba(0,0,0,.85)'; g.beginPath(); g.roundRect(30, 30, 196, 68, 12); g.fill(); }),
    keyGlow: ctex(64, 64, g => { g.filter = 'blur(4px)'; g.fillStyle = '#fff'; g.beginPath(); g.roundRect(11, 11, 42, 42, 8); g.fill(); }),
  };
  T.wood = ctex(1024, 512, (g, w, h) => {
    const bg = g.createLinearGradient(0, 0, 0, h); bg.addColorStop(0, '#30241b'); bg.addColorStop(1, '#251b15'); g.fillStyle = bg; g.fillRect(0, 0, w, h);
    for (let i = 0; i < 240; i++) { const y = rnd() * h, a = 0.05 + rnd() * 0.2, ph = rnd() * 10, amp = 2 + rnd() * 7;
      g.strokeStyle = rnd() < 0.5 ? `rgba(130,92,62,${a})` : `rgba(8,5,3,${a})`; g.lineWidth = 0.6 + rnd() * 2.6; g.beginPath();
      for (let x = 0; x <= w; x += 16) { const yy = y + Math.sin(x * 0.006 + ph) * amp + Math.sin(x * 0.021 + ph * 2) * 1.3; x ? g.lineTo(x, yy) : g.moveTo(x, yy); } g.stroke(); }
  });
  T.mat = ctex(1024, 352, (g, w, h) => {
    g.fillStyle = '#0d1528'; g.fillRect(0, 0, w, h);
    const gr = g.createRadialGradient(w * .72, h * .5, 10, w * .72, h * .5, w * .6); gr.addColorStop(0, 'rgba(59,130,246,.12)'); gr.addColorStop(1, 'rgba(59,130,246,0)'); g.fillStyle = gr; g.fillRect(0, 0, w, h);
    g.strokeStyle = 'rgba(125,178,255,.55)'; g.lineWidth = 3; g.setLineDash([10, 7]); g.beginPath(); g.roundRect(14, 14, w - 28, h - 28, 24); g.stroke(); g.setLineDash([]);
    g.fillStyle = 'rgba(125,178,255,.2)'; g.font = '600 26px Segoe UI'; g.textAlign = 'right'; g.fillText('P E R I P H E R Y', w - 48, h - 40);
  });
  T.screen = ctex(1024, 576, (g, w, h) => {
    const hz = h * .6, sky = g.createLinearGradient(0, 0, 0, hz); sky.addColorStop(0, '#0d0930'); sky.addColorStop(.55, '#55207a'); sky.addColorStop(1, '#ff6a7a');
    g.fillStyle = sky; g.fillRect(0, 0, w, hz);
    for (let i = 0; i < 110; i++) { g.fillStyle = `rgba(255,255,255,${.25 + rnd() * .6})`; g.fillRect(rnd() * w, rnd() * hz * .7, 1.8, 1.8); }
    const cx = w * .5, cy = hz - 40, R = 130, sg = g.createLinearGradient(0, cy - R, 0, cy + R); sg.addColorStop(0, '#ffe46b'); sg.addColorStop(.7, '#ff4f8b');
    g.save(); g.beginPath(); g.arc(cx, cy, R, 0, PI * 2); g.clip(); g.fillStyle = sg; g.fillRect(cx - R, cy - R, R * 2, R * 2);
    g.fillStyle = sky; for (let i = 0; i < 7; i++) g.fillRect(cx - R, cy + 8 + i * 15, R * 2, 3 + i * 1.3); g.restore();
    const hills = (col, base, amp, f) => { g.fillStyle = col; g.beginPath(); g.moveTo(0, hz); for (let x = 0; x <= w; x += 8) g.lineTo(x, base - Math.abs(Math.sin(x * f) * amp) - Math.abs(Math.sin(x * f * 2.7 + 1)) * amp * .4); g.lineTo(w, hz); g.fill(); };
    hills('#2a0f4a', hz, 70, 0.006); hills('#170830', hz, 34, 0.013);
    g.fillStyle = '#0a0520'; g.fillRect(0, hz, w, h - hz);
    g.strokeStyle = 'rgba(255,79,180,.8)'; g.lineWidth = 2;
    for (let i = 1; i < 14; i++) { const y = hz + Math.pow(i / 13, 2.1) * (h - hz); g.beginPath(); g.moveTo(0, y); g.lineTo(w, y); g.stroke(); }
    for (let i = -16; i <= 16; i++) { g.beginPath(); g.moveTo(cx + i * 6, hz); g.lineTo(cx + i * 120, h); g.stroke(); }
    g.fillStyle = 'rgba(12,16,28,.85)'; g.fillRect(0, h - 30, w, 30);
    for (let i = 0; i < 6; i++) { g.fillStyle = i === 2 ? '#3B82F6' : 'rgba(255,255,255,.35)'; g.beginPath(); g.roundRect(w / 2 - 75 + i * 26, h - 22, 16, 14, 3); g.fill(); }
    g.fillStyle = 'rgba(255,255,255,.75)'; g.font = '600 18px Segoe UI'; g.fillText('NEON DRIFT', 28, 40); g.font = '14px Segoe UI'; g.fillStyle = 'rgba(255,255,255,.5)'; g.fillText('lap 3 / 5   ·   144 fps', 28, 62);
  });
  T.pcb = ctex(256, 512, (g, w, h) => {
    g.fillStyle = '#0d1114'; g.fillRect(0, 0, w, h); g.strokeStyle = 'rgba(80,110,140,.25)'; g.lineWidth = 1;
    for (let i = 0; i < 70; i++) { let x = rnd() * w, y = rnd() * h; g.beginPath(); g.moveTo(x, y); for (let k = 0; k < 4; k++) { rnd() < .5 ? x += (rnd() - .5) * 80 : y += (rnd() - .5) * 80; g.lineTo(x, y); } g.stroke(); }
    g.fillStyle = '#20262d'; [[60, 120, 90, 90], [30, 300, 190, 26], [30, 360, 190, 26], [170, 40, 50, 60]].forEach(r => g.fillRect(...r));
    g.fillStyle = '#9aa3ad'; g.fillRect(84, 144, 42, 42);
  });

  // ── lights ──
  scene.add(new THREE.HemisphereLight(0xb4c8ff, 0x141822, 0.8));
  const key = new THREE.DirectionalLight(0xfff2e6, 2.0); key.position.set(6, 14, 9); scene.add(key);
  const rim = new THREE.DirectionalLight(0x7aa2ff, 1.8); rim.position.set(-10, 7, -9); scene.add(rim);
  const kbLight = new THREE.PointLight(0x3b82f6, 6, 7, 2); kbLight.position.set(-1, 0.9, 2.0); scene.add(kbLight);
  const screenLight = new THREE.PointLight(0xc060ff, 9, 11, 2); screenLight.position.set(0.2, 3.6, -1.2); scene.add(screenLight);

  const world = new THREE.Group(); scene.add(world);
  const anchors = {}, dev = {};
  const anchor = (name, parent, p) => { const o = new THREE.Object3D(); o.position.set(...p); parent.add(o); anchors[name] = o; return o; };
  const devGroup = (name, p, ry = 0) => { const g = new THREE.Group(); g.position.set(...p); g.rotation.y = ry; g.userData.dev = name; world.add(g); dev[name] = g; return g; };
  const shadow = (tex, w, d, p, ry = 0, o = 1) => { const m = add(world, flat(w, d), new THREE.MeshBasicMaterial({ map: tex, transparent: true, depthWrite: false, opacity: o }), p, [0, ry, 0]); m.renderOrder = -1; return m; };
  const live = {}; // materials and meshes the RGB / state update touches every frame

  // ── desk, mat, floor ──
  add(world, rbox(18, 0.5, 8, 0.14, 4), std(0xffffff, { map: T.wood, roughness: 0.6 }), [0, -0.25, 0]);
  const legMat = std(0x111419, { metalness: 0.6, roughness: 0.4 });
  for (const s of [-1, 1]) {
    add(world, rbox(0.4, 6.8, 0.7, 0.08), legMat, [s * 8.1, -3.9, 0]);
    add(world, rbox(0.55, 0.2, 6.6, 0.08), legMat, [s * 8.1, -7.3, 0]);
    add(world, rbox(0.5, 0.16, 7.2, 0.06), legMat, [s * 8.1, -0.58, 0]);
  }
  add(world, rbox(16, 0.14, 0.14, 0.05), legMat, [0, -0.62, -3.3]);
  live.strip = basic(0x3b82f6); add(world, new THREE.BoxGeometry(17.2, 0.05, 0.05), live.strip, [0, -0.52, 3.86]);
  add(world, new THREE.CircleGeometry(16, 72).rotateX(-PI / 2), new THREE.MeshBasicMaterial({ map: T.floor, transparent: true, depthWrite: false }), [0, -7.42, 0]);
  live.floorGlow = additive(T.glow, 0x3b82f6, { opacity: .5 }); add(world, flat(18, 7), live.floorGlow, [0, -7.4, 3.2]);
  add(world, rbox(11.4, 0.04, 3.9, 0.02, 2), std(0x0d1528, { roughness: 1 }), [0.4, 0.02, 1.85]);
  add(world, flat(11.3, 3.8), std(0xffffff, { map: T.mat, roughness: 0.95 }), [0.4, 0.041, 1.85]);

  // ── keyboard: 85 keys, one instance each, per-key RGB ──
  const KB_ROWS = [
    ['Esc', 'F1', 'F2', 'F3', 'F4', 'F5', 'F6', 'F7', 'F8', 'F9', 'F10', 'F11', 'F12', 'PrtSc', 'Ins', 'Del'].map(l => [l, 1]),
    [...'`1234567890-='].map(l => [l, 1]).concat([['Bksp', 2], ['Home', 1]]),
    [['Tab', 1.5], ...[...'QWERTYUIOP[]'].map(l => [l, 1]), ['\\', 1.5], ['PgUp', 1]],
    [['Caps', 1.75], ...[...'ASDFGHJKL;\''].map(l => [l, 1]), ['Enter', 2.25], ['PgDn', 1]],
    [['Shift', 2.25], ...[...'ZXCVBNM,./'].map(l => [l, 1]), ['Shift', 1.75], ['↑', 1], ['End', 1]],
    [['Ctrl', 1.25], ['Win', 1.25], ['Alt', 1.25], ['', 6.25], ['Alt', 1], ['Fn', 1], ['Ctrl', 1], ['←', 1], ['↓', 1], ['→', 1]],
  ];
  const keys = [];
  const kb = devGroup('keyboard', [-1.0, 0.04, 1.8]);
  {
    const tilt = new THREE.Group(); tilt.rotation.x = 0.055; kb.add(tilt);
    const U = 0.44, PLATE = 0.245, STEM = 0.06, CAPH = 0.19, CW = 16 * U, CD = 6 * U + 0.12;
    const caseMat = std(0x262b36, { metalness: 0.65, roughness: 0.32 }), capMat = std(0x171b23, { roughness: 0.46 });
    add(tilt, rbox(CW + 0.5, 0.24, CD + 0.5, 0.1), caseMat, [0, 0.12, 0]);
    for (const s of [-1, 1]) {
      add(tilt, rbox(CW + 0.5, 0.2, 0.25, 0.07), caseMat, [0, 0.3, s * (CD / 2 + 0.125)]);
      add(tilt, rbox(0.25, 0.2, CD + 0.5, 0.07), caseMat, [s * (CW / 2 + 0.125), 0.3, 0]);
    }
    add(tilt, flat(CW + 0.02, CD + 0.02), std(0x06070a, { roughness: 0.9 }), [0, PLATE, 0]);
    KB_ROWS.forEach((row, r) => { let acc = 0; for (const [label, w] of row) {
      keys.push({ label, w, row: r, x: -CW / 2 + (acc + w / 2) * U, z: -CD / 2 + U / 2 + r * U + (r ? 0.12 : 0), led: keys.length, col: Math.round(acc + w / 2 - 0.5) }); acc += w; } });
    // sculpted, tapered keycap per width; one InstancedMesh per width
    const capGeo = (w, h, d) => { const g = rbox(w, h, d, 0.045, 2), p = g.attributes.position;
      for (let i = 0; i < p.count; i++) { const k = (p.getY(i) + h / 2) / h; p.setX(i, p.getX(i) * (w / 2 - 0.05 * k) / (w / 2)); p.setZ(i, p.getZ(i) * (d / 2 - 0.05 * k) / (d / 2)); } return g; };
    const capY = PLATE + STEM + CAPH / 2, dummy = new THREE.Object3D(), byW = new Map();
    keys.forEach(k => { if (!byW.has(k.w)) byW.set(k.w, []); byW.get(k.w).push(k); });
    for (const [w, list] of byW) {
      const im = new THREE.InstancedMesh(capGeo(w * U - 0.06, CAPH, U - 0.06), capMat, list.length); im.userData.keys = [];
      list.forEach((k, i) => { dummy.position.set(k.x, capY, k.z); dummy.updateMatrix(); im.setMatrixAt(i, dummy.matrix); k.cap = [im, i]; im.userData.keys.push(k.led); });
      tilt.add(im);
    }
    // per-key LED glow under each cap
    const glow = new THREE.InstancedMesh(flat(1, 1), additive(T.keyGlow), keys.length);
    keys.forEach(k => { dummy.position.set(k.x, PLATE + 0.004, k.z); dummy.scale.set(k.w * U + 0.16, 1, U + 0.16); dummy.updateMatrix(); glow.setMatrixAt(k.led, dummy.matrix); glow.setColorAt(k.led, new THREE.Color(0)); });
    dummy.scale.set(1, 1, 1); tilt.add(glow); live.glow = glow;
    // shine-through legends from a canvas atlas, one instance per labelled key
    const labels = [...new Set(keys.map(k => k.label).filter(Boolean))];
    const atlas = ctex(1024, 1024, g => { g.fillStyle = '#fff'; g.textAlign = 'center'; g.textBaseline = 'middle';
      labels.forEach((l, i) => { const s = l.length < 2 ? 30 : l.length < 3 ? 22 : l.length < 4 ? 17 : 14; g.font = `600 ${s}px Segoe UI`; g.fillText(l, (i % 16) * 64 + 32, Math.floor(i / 16) * 64 + 33); }); });
    const legKeys = keys.filter(k => k.label), aLeg = new Float32Array(legKeys.length * 2), legGeo = flat(0.27, 0.27);
    const legMat = additive(atlas);
    legMat.onBeforeCompile = sh => { sh.vertexShader = sh.vertexShader.replace('#include <common>', '#include <common>\nattribute vec2 aLeg;').replace('#include <uv_vertex>', '#include <uv_vertex>\n  vMapUv = uv / 16.0 + aLeg;'); };
    const leg = new THREE.InstancedMesh(legGeo, legMat, legKeys.length);
    legKeys.forEach((k, i) => { const c = labels.indexOf(k.label); aLeg[i * 2] = (c % 16) / 16; aLeg[i * 2 + 1] = 1 - (Math.floor(c / 16) + 1) / 16;
      dummy.position.set(k.w > 1.3 ? k.x - k.w * U / 2 + U * 0.55 : k.x, PLATE + STEM + CAPH + 0.003, k.z); dummy.updateMatrix(); leg.setMatrixAt(i, dummy.matrix); leg.setColorAt(i, new THREE.Color(0)); k.leg = [leg, i]; });
    legGeo.setAttribute('aLeg', new THREE.InstancedBufferAttribute(aLeg, 2));
    tilt.add(leg); live.leg = leg;
    keys.forEach(k => { k.y0 = capY; k.legY = PLATE + STEM + CAPH + 0.003; k.legX = k.w > 1.3 ? k.x - k.w * U / 2 + U * 0.55 : k.x; });
    // underglow zone and the light it throws on the mat
    live.under = basic(0x3b82f6);
    add(kb, new THREE.BoxGeometry(CW + 0.3, 0.03, 0.03), live.under, [0, 0.02, CD / 2 + 0.27]);
    for (const s of [-1, 1]) add(kb, new THREE.BoxGeometry(0.03, 0.03, CD + 0.3), live.under, [s * (CW / 2 + 0.27), 0.02, 0]);
    live.deskGlow = additive(T.glow, 0x3b82f6, { opacity: 0.8 }); const dg = add(kb, flat(CW + 3.4, CD + 2.6), live.deskGlow, [0, 0.004, 0.2]); dg.userData.noPick = true;
    const find = l => keys.find(k => k.label === l);
    const top = k => [k.x, PLATE + STEM + CAPH + 0.02, k.z];
    anchor('kb.esc', tilt, top(find('Esc'))); anchor('kb.center', tilt, top(find('G'))); anchor('kb.space', tilt, top(keys.find(k => k.w > 6)));
    anchor('kb.arrows', tilt, top(find('↑'))); anchor('kb.edge', kb, [CW / 2 + 0.27, 0.03, CD / 2 + 0.27]); anchor('kb.port', tilt, [-CW / 2 + 0.7, 0.3, -CD / 2 - 0.26]);
    anchor('keyboard', kb, [0, 0.95, -0.2]);
    live.kbU = U;
    shadow(T.rectShadow, CW + 1.9, CD + 1.6, [-1.0, 0.043, 1.85], 0, 0.9);
  }
  // cable to the PC
  add(world, tube([[-3.6, 0.18, 0.15], [-3.9, 0.05, -0.5], [-2, 0.05, -1.2], [2.8, 0.05, -1.05], [5.7, 0.05, -1.4], [6.0, 0.05, -3.4], [6.4, 0.45, -3.95]], 0.035, 120, 6), std(0x1b1e26, { roughness: 0.7 }));

  // ── mouse: ATK A9 Air, a lofted superellipse shell with split buttons ──
  const ms = devGroup('mouse', [4.75, 0.045, 2.0], -0.1);
  {
    const L = 2.3, Wd = 1.2, Hd = 0.7, base = 0.07, N = 3.2;
    const prof = s => { s = clamp(s, 0, 1); const sn = Math.sin(PI * s);
      return [Wd / 2 * Math.pow(sn, s < 0.5 ? 0.24 : 0.36) * (1 - 0.07 * Math.exp(-(((s - 0.44) / 0.13) ** 2))) * (0.9 + 0.12 * s),
              Hd * (0.5 + 0.5 * Math.exp(-(((s - 0.66) / 0.3) ** 2))) * Math.pow(sn, s < 0.5 ? 0.22 : 0.34)]; };
    const at = (s, th, k = 1) => { const [w, h] = prof(s), c = Math.cos(th), sn = Math.sin(th);
      return new V3(k * w * Math.sign(c) * Math.pow(Math.abs(c), 2 / N), base + k * h * Math.pow(Math.abs(sn), 2 / N), -L / 2 + s * L); };
    const ns = 80, nt = 44, pos = [], idx = [];
    for (let i = 0; i <= ns; i++) { const s = 0.5 - 0.5 * Math.cos(PI * i / ns); for (let j = 0; j <= nt; j++) { const p = at(s, PI * j / nt); pos.push(p.x, p.y, p.z); } }
    for (let i = 0; i < ns; i++) for (let j = 0; j < nt; j++) { const a = i * (nt + 1) + j, b = a + nt + 1; idx.push(a, a + 1, b, b, a + 1, b + 1); }
    const shellGeo = new THREE.BufferGeometry(); shellGeo.setAttribute('position', new THREE.Float32BufferAttribute(pos, 3)); shellGeo.setIndex(idx); shellGeo.computeVertexNormals();
    live.skin = phys(0x2a2d34, { roughness: 0.5, clearcoat: 0.25, clearcoatRoughness: 0.4, envMapIntensity: 0.7 });
    add(ms, shellGeo, live.skin);
    // base plate
    const outline = new THREE.Shape(), steps = 40;
    for (let i = 0; i <= steps; i++) { const s = i / steps, [w] = prof(s); i ? outline.lineTo(w, L / 2 - s * L) : outline.moveTo(w, L / 2); }
    for (let i = steps; i >= 0; i--) { const s = i / steps, [w] = prof(s); outline.lineTo(-w, L / 2 - s * L); }
    add(ms, new THREE.ExtrudeGeometry(outline, { depth: base, bevelEnabled: false }).rotateX(-PI / 2), std(0x111317, { roughness: 0.8 }));
    // split lines between buttons and shell
    const seam = std(0x07080a, { roughness: 0.9 }), line = (fn, n = 28) => Array.from({ length: n + 1 }, (_, i) => fn(i / n));
    add(ms, tube(line(t => at(0.03 + t * 0.37, PI / 2, 1.004)), 0.011, 40, 5), seam);
    add(ms, tube(line(t => at(0.40, PI * (0.24 + t * 0.52), 1.004)), 0.011, 40, 5), seam);
    for (const th of [0.24, 0.76]) add(ms, tube(line(t => at(0.04 + t * 0.36, PI * th, 1.004)), 0.011, 40, 5), seam);
    // wheel in its slot
    const wp = at(0.18, PI / 2);
    add(ms, new THREE.SphereGeometry(1, 24, 12), std(0x050607, { roughness: 1 }), [0, wp.y - 0.004, wp.z], [0, 0, 0], [0.075, 0.016, 0.21]);
    add(ms, new THREE.CylinderGeometry(0.115, 0.115, 0.085, 22, 1), std(0x1b1d22, { roughness: 0.85, flatShading: true }), [0, wp.y - 0.055, wp.z], [0, 0, PI / 2]);
    add(ms, new THREE.CylinderGeometry(0.118, 0.118, 0.02, 22, 1), std(0x9aa3b5, { metalness: .8, roughness: .3 }), [0, wp.y - 0.055, wp.z], [0, 0, PI / 2]);
    // side buttons
    const sideMat = std(0x22252c, { roughness: 0.5 });
    for (const s of [0.34, 0.5]) { const p = at(s, 0.87 * PI); add(ms, new THREE.CapsuleGeometry(0.042, 0.16, 4, 10), sideMat, [p.x - 0.018, p.y, p.z], [PI / 2, 0, 0]); }
    anchor('mouse.rear', ms, at(0.84, PI / 2, 1.03).toArray()); anchor('mouse.top', ms, at(0.6, PI / 2, 1.02).toArray()); anchor('mouse.front', ms, at(0.1, PI * 0.35, 1.02).toArray());
    anchor('mouse.nose', ms, at(0.02, PI / 2).toArray()); anchor('mouse.base', ms, [0.3, 0.03, 0.6]); anchor('mouse.left', ms, at(0.25, 0.64 * PI, 1.02).toArray());
    anchor('mouse.side', ms, at(0.42, 0.9 * PI, 1.03).toArray()); anchor('mouse.wheel', ms, [0, wp.y + 0.06, wp.z]);
    anchor('mouse', ms, [0, 1.15, 0.2]);
    shadow(T.blob, 1.8, 3.0, [4.75, 0.043, 2.05], -0.1, 0.95);
  }

  // ── headset: MCHOSE V9 PRO, white silver, on a stand ──
  const hs = devGroup('headset', [-6.9, 0, -1.2], 0.55);
  {
    const white = live.hsShell = phys(0xe8ecf2, { roughness: 0.36, clearcoat: 0.6, clearcoatRoughness: 0.25, side: THREE.DoubleSide });
    const silver = std(0xd2d8e2, { metalness: 0.9, roughness: 0.26 }), leather = std(0x2b2f37, { roughness: 0.82 });
    const fabric = std(0x17191e, { roughness: 1, side: THREE.DoubleSide }), standMat = std(0x232833, { metalness: 0.7, roughness: 0.3 }), rubber = std(0x15171c, { roughness: 0.9 });
    add(hs, lathe([[0, 0], [0.8, 0], [0.9, 0.025], [0.94, 0.08], [0.9, 0.14], [0.6, 0.17], [0, 0.17]]), standMat);
    add(hs, new THREE.CylinderGeometry(0.055, 0.07, 3.3, 24), standMat, [0, 1.82, 0]);
    const sR = 0.95; add(hs, tube(Array.from({ length: 13 }, (_, i) => { const a = -0.55 + 1.1 * i / 12; return [sR * Math.sin(a), 3.47 - sR + sR * Math.cos(a), 0]; }), 0.065, 24, 10), rubber);
    const Y0 = 2.24, cy = Y0 - 0.55, arc = (a, b, p0, p1, n = 48) => Array.from({ length: n + 1 }, (_, i) => { const p = p0 + (p1 - p0) * i / n; return new V3(a * Math.cos(p), Y0 + b * Math.sin(p), 0); });
    add(hs, new THREE.ExtrudeGeometry(rrShape(0.4, 0.09, 0.04), { steps: 90, bevelEnabled: false, extrudePath: curve(arc(1.3, 1.45, 0.12 * PI, 0.88 * PI)) }), white);
    add(hs, new THREE.ExtrudeGeometry(rrShape(0.32, 0.09, 0.04), { steps: 70, bevelEnabled: false, extrudePath: curve(arc(1.19, 1.34, 0.24 * PI, 0.76 * PI)) }), leather);
    live.hsRing = basic(0x7db2ff);
    for (const s of [-1, 1]) {
      const pe = 0.12 * PI, ex = 1.3 * Math.cos(pe) * s, ey = Y0 + 1.45 * Math.sin(pe), cupX = 1.42 * s, fR = 0.8;
      add(hs, tube([[ex, ey, 0], [s * 1.34, ey - 0.13, 0], [cupX, cy + fR + 0.02, 0]], 0.042, 12, 10), silver);
      add(hs, tube(Array.from({ length: 25 }, (_, i) => { const p = PI * i / 24; return [cupX, cy + fR * Math.sin(p), fR * Math.cos(p)]; }), 0.032, 40, 8), silver);
      for (const z of [-fR, fR]) add(hs, new THREE.SphereGeometry(0.055, 12, 8), silver, [cupX, cy, z]);
      const cup = new THREE.Group(); cup.position.set(0, cy, 0); cup.scale.set(1, 1.1, 1); hs.add(cup);
      add(cup, lathe([[0.56, 0], [0.64, 0.04], [0.68, 0.14], [0.67, 0.26], [0.6, 0.36], [0.5, 0.4], [0, 0.4]], 56), white, [s * 1.2, 0, 0], [0, 0, -s * PI / 2]);
      add(cup, new THREE.CylinderGeometry(0.47, 0.47, 0.04, 56), silver, [s * 1.6, 0, 0], [0, 0, PI / 2]);
      add(cup, new THREE.TorusGeometry(0.5, 0.017, 8, 72), live.hsRing, [s * 1.615, 0, 0], [0, PI / 2, 0]);
      add(cup, new THREE.TorusGeometry(0.46, 0.13, 18, 56), leather, [s * 1.14, 0, 0], [0, PI / 2, 0]);
      add(cup, new THREE.CircleGeometry(0.42, 40), fabric, [s * 1.1, 0, 0], [0, PI / 2, 0]);
    }
    const micPts = [[-1.58, cy - 0.32, 0.22], [-1.67, cy - 0.62, 0.5], [-1.57, cy - 0.86, 0.92], [-1.28, cy - 0.94, 1.22]].map(v3);
    add(hs, new THREE.SphereGeometry(0.06, 14, 10), silver, micPts[0].toArray());
    add(hs, tube(micPts, 0.028, 40, 8), rubber);
    const mc = curve(micPts), tip = mc.getPoint(1), tan = mc.getTangent(1);
    const foam = add(hs, new THREE.CapsuleGeometry(0.075, 0.16, 6, 14), fabric); foam.position.copy(tip).addScaledVector(tan, 0.07); foam.quaternion.setFromUnitVectors(new V3(0, 1, 0), tan);
    live.micLed = basic(0x4ade80); const led = add(hs, new THREE.SphereGeometry(0.035, 12, 8), live.micLed); led.position.copy(mc.getPoint(0.93)).add(new V3(0, 0.04, 0));
    anchor('hs.cupR', hs, [1.64, cy - 0.3, 0.2]); anchor('hs.plateR', hs, [1.64, cy + 0.25, 0]); anchor('hs.cupL', hs, [-1.64, cy + 0.2, 0]); anchor('hs.cupL2', hs, [-1.62, cy - 0.25, -0.35]);
    anchor('hs.mic', hs, foam.position.toArray()); anchor('hs.led', hs, led.position.toArray()); anchor('hs.band', hs, [0, Y0 + 1.5, 0]);
    anchor('headset', hs, [0, Y0 + 1.95, 0]);
    shadow(T.blob, 2.6, 2.6, [-6.9, 0.002, -1.2], 0, 0.9);
  }

  // ── monitor ──
  {
    const g = new THREE.Group(); g.position.set(0.2, 0, -2.6); world.add(g);
    const dark = std(0x0c0f15, { roughness: 0.45, metalness: 0.3 }), shell = std(0x1c212b, { roughness: 0.5, metalness: 0.4 }), alu = std(0x3a404c, { metalness: 0.85, roughness: 0.3 });
    add(g, rbox(3.3, 0.09, 1.7, 0.04), alu, [0, 0.045, 0.2]);
    add(g, rbox(0.72, 3.0, 0.2, 0.08), alu, [0, 1.5, -0.42], [-0.06, 0, 0]);
    const panel = new THREE.Group(); panel.position.set(0, 3.95, -0.1); panel.rotation.x = -0.04; g.add(panel);
    add(panel, rbox(9.2, 5.3, 0.14, 0.05), dark);
    add(panel, rbox(7.0, 4.0, 0.5, 0.22), shell, [0, 0.05, -0.27]);
    add(panel, new THREE.PlaneGeometry(8.98, 5.05), basic(0xffffff, { map: T.screen }), [0, 0.06, 0.071]);
    add(panel, new THREE.CylinderGeometry(0.075, 0.075, 4.4, 20), alu, [0, 2.75, 0.06], [0, 0, PI / 2]);
    add(panel, new THREE.BoxGeometry(4.2, 0.015, 0.05), basic(0xfff1d6), [0, 2.675, 0.1]);
    add(world, flat(6.5, 3.2), additive(T.glow, 0xffe0b0, { opacity: 0.16 }), [0.2, 0.05, -1.2]);
    live.bias = additive(T.glow, 0x3b82f6, { opacity: 0.55 }); add(world, new THREE.PlaneGeometry(15, 8), live.bias, [0.2, 3.9, -3.35]);
    shadow(T.rectShadow, 4.4, 2.6, [0.2, 0.002, -2.4], 0, 0.8);
  }

  // ── PC with glass panels and spinning RGB fans ──
  const rotors = [];
  live.fanRing = basic(0x3b82f6);
  live.blade = new THREE.MeshStandardMaterial({ color: 0xcfd8ea, transparent: true, opacity: 0.55, roughness: 0.3, side: THREE.DoubleSide, depthWrite: false, emissive: 0x000000 });
  const fanFrame = std(0x15181f, { roughness: 0.6 }), fanHub = std(0x1c2029, { roughness: 0.5 });
  const bladeGeo = r => { const parts = [], r0 = r * 0.28, r1 = r - 0.03;
    for (let i = 0; i < 9; i++) { const s = new THREE.Shape(); s.moveTo(r0, -0.05); s.quadraticCurveTo((r0 + r1) / 2, -0.16, r1, -0.1); s.quadraticCurveTo(r1 + 0.03, 0.06, r1 - 0.02, 0.16); s.quadraticCurveTo((r0 + r1) / 2, 0.12, r0, 0.08);
      parts.push(new THREE.ShapeGeometry(s, 6).rotateX(0.45).rotateZ(i * PI * 2 / 9)); } return mergeGeometries(parts); };
  const makeFan = (parent, r, p, ry = 0) => { const g = new THREE.Group(); g.position.set(...p); g.rotation.y = ry; parent.add(g);
    const sh = rrShape(2 * r + 0.16, 2 * r + 0.16, 0.12), hole = new THREE.Path(); hole.absarc(0, 0, r + 0.02, 0, PI * 2, true); sh.holes.push(hole);
    add(g, new THREE.ExtrudeGeometry(sh, { depth: 0.16, bevelEnabled: false, curveSegments: 28 }).translate(0, 0, -0.08), fanFrame);
    add(g, new THREE.TorusGeometry(r + 0.02, 0.028, 8, 72), live.fanRing, [0, 0, 0.085]);
    const rotor = new THREE.Group(); g.add(rotor); rotors.push(rotor);
    add(rotor, new THREE.CylinderGeometry(r * 0.3, r * 0.3, 0.12, 32), fanHub, [0, 0, 0], [PI / 2, 0, 0]);
    rotor.add(new THREE.Mesh(bladeGeo(r), live.blade)); };
  {
    const g = new THREE.Group(); g.position.set(7.5, 0, -1.9); world.add(g);
    const W = 2.5, H = 5.7, D = 4.6, metal = std(0x12151b, { metalness: 0.55, roughness: 0.38 }), inner = std(0x0b0d12, { roughness: 0.8 });
    for (const [x, z] of [[-1, -1], [1, -1], [-1, 1], [1, 1]]) add(g, new THREE.CylinderGeometry(0.12, 0.14, 0.12, 16), inner, [x * (W / 2 - 0.3), 0.06, z * (D / 2 - 0.4)]);
    add(g, rbox(W, 0.16, D, 0.05), metal, [0, 0.2, 0]);
    add(g, rbox(W, 0.16, D, 0.05), metal, [0, H - 0.08, 0]);
    add(g, rbox(0.1, H - 0.16, D, 0.03), metal, [-W / 2 + 0.05, H / 2 + 0.06, 0]);
    add(g, rbox(W, H - 0.16, 0.1, 0.03), metal, [0, H / 2 + 0.06, -D / 2 + 0.05]);
    add(g, rbox(0.1, H - 0.16, 0.1, 0.03), metal, [W / 2 - 0.05, H / 2 + 0.06, D / 2 - 0.05]);
    add(g, new THREE.PlaneGeometry(D - 0.3, H - 0.6), std(0xffffff, { map: T.pcb, roughness: 0.7 }), [-W / 2 + 0.11, H / 2 + 0.15, 0], [0, PI / 2, 0]);
    add(g, rbox(W - 0.22, 1.0, D - 0.22, 0.04), metal, [0, 0.8, 0]);
    live.pcStrip = basic(0x3b82f6);
    add(g, new THREE.BoxGeometry(0.02, 0.04, D - 0.6), live.pcStrip, [W / 2 - 0.12, 1.32, 0]);
    // GPU
    add(g, rbox(1.24, 0.42, 3.3, 0.05), std(0x1b1f27, { metalness: 0.6, roughness: 0.35 }), [-W / 2 + 0.74, 2.3, -0.15]);
    add(g, rbox(1.2, 0.04, 3.2, 0.015), std(0x8f98a8, { metalness: 0.85, roughness: 0.3 }), [-W / 2 + 0.74, 2.53, -0.15]);
    add(g, new THREE.BoxGeometry(0.02, 0.06, 2.7), live.pcStrip, [-W / 2 + 1.37, 2.36, -0.15]);
    // CPU block + RAM
    add(g, new THREE.CylinderGeometry(0.33, 0.33, 0.22, 40), std(0x1a1d24, { metalness: 0.5 }), [-W / 2 + 0.25, H - 1.7, -0.55], [0, 0, PI / 2]);
    add(g, new THREE.TorusGeometry(0.3, 0.025, 8, 48), live.fanRing, [-W / 2 + 0.37, H - 1.7, -0.55], [0, PI / 2, 0]);
    live.ram = [];
    for (let i = 0; i < 4; i++) { add(g, rbox(0.42, 1.1, 0.05, 0.01), inner, [-W / 2 + 0.33, H - 1.7, 0.2 + i * 0.12]);
      const m = basic(0xffffff); live.ram.push(m); add(g, new THREE.BoxGeometry(0.04, 1.08, 0.055), m, [-W / 2 + 0.55, H - 1.7, 0.2 + i * 0.12]); }
    add(g, tube([[-W / 2 + 0.4, H - 1.5, -0.45], [0, H - 1.0, 0.4], [0.35, H - 0.75, D / 2 - 0.5]], 0.05, 30, 8), inner);
    add(g, tube([[-W / 2 + 0.4, H - 1.9, -0.45], [0.1, H - 1.45, 0.45], [0.45, H - 1.2, D / 2 - 0.5]], 0.05, 30, 8), inner);
    for (const y of [1.95, 3.17, 4.39]) makeFan(g, 0.55, [0.15, y, D / 2 - 0.22]);
    makeFan(g, 0.5, [0.25, H - 1.3, -D / 2 + 0.22], PI);
    const glass = phys(0x9fb3d6, { roughness: 0.04, metalness: 0, transparent: true, opacity: 0.16, depthWrite: false, envMapIntensity: 2, side: THREE.DoubleSide });
    add(g, new THREE.PlaneGeometry(D - 0.16, H - 0.4), glass, [W / 2 - 0.02, H / 2 + 0.06, -0.03], [0, PI / 2, 0]).renderOrder = 2;
    add(g, new THREE.PlaneGeometry(W - 0.16, H - 0.4), glass, [-0.03, H / 2 + 0.06, D / 2 - 0.02]).renderOrder = 2;
    add(g, new THREE.TorusGeometry(0.09, 0.02, 8, 24), live.fanRing, [0.7, H, D / 2 - 0.3], [PI / 2, 0, 0]);
    live.pcLight = new THREE.PointLight(0x3b82f6, 7, 6, 2); live.pcLight.position.set(0.3, 3.2, 0.4); g.add(live.pcLight);
    shadow(T.rectShadow, 3.7, 5.9, [7.5, 0.002, -1.9], PI / 2 * 0, 0.9);
  }

  // ── decor: plant and mug ──
  {
    const pg = new THREE.Group(); pg.position.set(5.6, 0, -3.35); world.add(pg);
    add(pg, lathe([[0, 0], [0.34, 0], [0.38, 0.04], [0.46, 0.8], [0.49, 0.84], [0.44, 0.84], [0.42, 0.78], [0, 0.78]], 40), std(0xe9e4dc, { roughness: 0.7, side: THREE.DoubleSide }));
    const leafMat = std(0x2f8a55, { roughness: 0.55, side: THREE.DoubleSide }), stemMat = std(0x2a6b40);
    for (let i = 0; i < 10; i++) {
      const yaw = i * 2.4 + rnd() * 0.3, pitch = 0.35 + rnd() * 0.6, len = 0.7 + rnd() * 0.55, w = 0.2 + rnd() * 0.12;
      const s = new THREE.Shape(); s.moveTo(0, 0); s.bezierCurveTo(w, len * 0.3, w * 0.8, len * 0.8, 0, len); s.bezierCurveTo(-w * 0.8, len * 0.8, -w, len * 0.3, 0, 0);
      const geo = new THREE.ShapeGeometry(s, 10), p = geo.attributes.position;
      for (let k = 0; k < p.count; k++) { const y = p.getY(k) / len; p.setZ(k, 0.32 * y * y * len - Math.abs(p.getX(k)) * 0.3); } geo.computeVertexNormals();
      const b = new V3(Math.sin(yaw) * 0.12, 0.95 + rnd() * 0.45, Math.cos(yaw) * 0.12);
      add(pg, tube([[0, 0.78, 0], [b.x * 0.5, (0.78 + b.y) / 2, b.z * 0.5], b], 0.018, 8, 5), stemMat);
      const leaf = add(pg, geo, leafMat, b.toArray()); leaf.rotation.order = 'YXZ'; leaf.rotation.set(pitch, yaw, 0);
    }
    shadow(T.blob, 1.5, 1.5, [5.6, 0.002, -3.35]);
    const mg = new THREE.Group(); mg.position.set(-6.2, 0, 2.5); world.add(mg);
    const mugMat = phys(0x3b82f6, { roughness: 0.3, clearcoat: 0.8, side: THREE.DoubleSide });
    add(mg, lathe([[0, 0], [0.3, 0], [0.33, 0.03], [0.34, 0.62], [0.31, 0.62], [0.3, 0.06], [0, 0.06]], 40), mugMat);
    add(mg, new THREE.TorusGeometry(0.15, 0.04, 10, 24, PI), mugMat, [0.34, 0.32, 0], [0, 0, -PI / 2]);
    add(mg, new THREE.CircleGeometry(0.3, 32).rotateX(-PI / 2), std(0x2a170d, { roughness: 0.2 }), [0, 0.52, 0]);
    shadow(T.blob, 1.1, 1.1, [-6.2, 0.002, 2.5]);
  }

  // ── hover rim (fresnel) and dim, injected into each device's own materials ──
  const RIM = { value: new THREE.Color(0x7db2ff) }, devU = {};
  const patch = (m, U) => { const prev = m.onBeforeCompile, lit = m.isMeshStandardMaterial;
    m.onBeforeCompile = (sh, r) => { prev?.call(m, sh, r); Object.assign(sh.uniforms, { uRim: U.rim, uDim: U.dim, uRimColor: RIM });
      sh.fragmentShader = 'uniform float uRim; uniform float uDim; uniform vec3 uRimColor;\n' + sh.fragmentShader.replace('#include <opaque_fragment>',
        (lit ? 'outgoingLight += uRimColor * uRim * 2.4 * pow(1.0 - saturate(dot(geometryNormal, geometryViewDir)), 1.7) + uRimColor * uRim * 0.06;\n' : '') + 'outgoingLight *= 1.0 - 0.6 * uDim;\n#include <opaque_fragment>'); };
    m.customProgramCacheKey = () => (lit ? 'rimL' : 'rimB') + (prev ? '+leg' : ''); };
  for (const d of DEVICES) { const U = devU[d] = { rim: { value: 0 }, dim: { value: 0 } }, seen = new Set();
    dev[d].traverse(o => { if (o.isMesh) for (const m of [].concat(o.material)) if (!seen.has(m)) { seen.add(m); patch(m, U); } }); }


  // ── framing boxes ──
  world.updateMatrixWorld(true);
  const devBox = {}; for (const d of DEVICES) { const b = devBox[d] = new THREE.Box3(); dev[d].traverse(o => { if (o.isMesh && !o.userData.noPick) b.expandByObject(o); }); }
  const homeBox = new THREE.Box3(new V3(-8.6, -0.3, -4), new V3(8.8, 6.8, 4));

  // ── camera rig: one goal, eased; perspective dolly-zooms into orthographic ──
  const MODES = { '3d': { az: 0.36, el: 0.42, fov: 30, pad: 1.0 }, iso: { az: PI / 4, el: Math.atan(1 / Math.SQRT2), fov: 0, pad: 1.02 }, strip: { az: 0, el: 0.2, fov: 0, pad: 1.0 } };
  const FOCUS3D = { mouse: { az: 0.6, el: 0.62, pad: 1.55 }, keyboard: { az: 0.12, el: 0.92, pad: 1.1 }, headset: { az: -0.32, el: 0.22, pad: 1.2 } };
  const ORTHO_FOV = 0.6;
  const cur = { tx: 0, ty: 0, tz: 0, az: 0, el: 0, lt: 0, lf: 0, it: 0, ir: 0, ib: 0, il: 0 }, goal = { ...cur };
  let mode = '3d', focus = null, user = { az: 0, el: 0, zoom: 1 }, snap = true, cam = persp;
  function computeGoal() {
    const W = canvas.clientWidth || 400, H = canvas.clientHeight || 600, m = MODES[mode];
    let { az, el, pad } = m, box = homeBox;
    if (focus && mode !== 'strip') { box = devBox[focus]; if (mode === '3d') ({ az, el, pad } = FOCUS3D[focus]); else pad = 1.45; }
    if (mode === '3d') { az += user.az; el = clamp(el + user.el, 0.06, 1.35); }
    const rw = Math.max(40, W - goal.il - goal.ir), rh = Math.max(40, H - goal.it - goal.ib);
    const right = new V3(Math.cos(az), 0, -Math.sin(az)), dir = new V3(Math.sin(az) * Math.cos(el), Math.sin(el), Math.cos(az) * Math.cos(el)), up = dir.clone().cross(right);
    const c = box.getCenter(new V3()); let u0 = 1e9, u1 = -1e9, v0 = 1e9, v1 = -1e9;
    for (let i = 0; i < 8; i++) { const p = new V3(i & 1 ? box.max.x : box.min.x, i & 2 ? box.max.y : box.min.y, i & 4 ? box.max.z : box.min.z).sub(c);
      const u = p.dot(right), v = p.dot(up); u0 = Math.min(u0, u); u1 = Math.max(u1, u); v0 = Math.min(v0, v); v1 = Math.max(v1, v); }
    const t = c.addScaledVector(right, (u0 + u1) / 2).addScaledVector(up, (v0 + v1) / 2);
    const fh = Math.max(v1 - v0, (u1 - u0) * rh / rw) * pad * H / rh * (mode === 'strip' ? 1 : user.zoom);
    Object.assign(goal, { tx: t.x, ty: t.y, tz: t.z, az, el, lt: Math.log(Math.tan((m.fov || ORTHO_FOV) * PI / 360)), lf: Math.log(fh) });
    if (snap) { Object.assign(cur, goal); snap = false; }
    invalidate();
  }
  function stepRig(dt) {
    const a = 1 - Math.exp(-dt * (sc.reduceMotion ? 60 : 4.5)); let moving = false;
    for (const k in goal) { const d = goal[k] - cur[k]; if (Math.abs(d) > (k[0] === 'i' ? 0.3 : 0.0005)) { cur[k] += d * a; moving = true; } else cur[k] = goal[k]; }
    return moving;
  }
  function applyCamera() {
    const W = canvas.clientWidth || 1, H = canvas.clientHeight || 1, az = cur.az, el = cur.el;
    const dir = new V3(Math.sin(az) * Math.cos(el), Math.sin(el), Math.cos(az) * Math.cos(el)), tgt = new V3(cur.tx, cur.ty, cur.tz), fh = Math.exp(cur.lf), th = Math.exp(cur.lt);
    const rw = W - cur.il - cur.ir, rh = H - cur.it - cur.ib, cx = cur.il + rw / 2, cy = cur.it + rh / 2;
    if (!MODES[mode].fov && Math.abs(cur.lt - goal.lt) < 0.02) {
      const hw = fh / 2 * W / H; Object.assign(ortho, { left: -hw, right: hw, top: fh / 2, bottom: -fh / 2, near: 0.1, far: 400 });
      ortho.position.copy(tgt).addScaledVector(dir, 120); ortho.lookAt(tgt); cam = ortho;
    } else {
      const d = fh / 2 / th; Object.assign(persp, { fov: 2 * Math.atan(th) * 180 / PI, aspect: W / H, near: Math.max(0.05, d - 40), far: d + 80 });
      persp.position.copy(tgt).addScaledVector(dir, d); persp.lookAt(tgt); cam = persp;
    }
    cam.setViewOffset(W, H, W / 2 - cx, H / 2 - cy, W, H);
  }

  // ── per-frame scene state: RGB effects, fans, shells, mic LED, rim ──
  const kc = new THREE.Color(), tc = new THREE.Color(), avg = new THREE.Color(), sync = new THREE.Color(), ripples = [], pressed = new Map(), dummy = new THREE.Object3D();
  const hash = n => { const x = Math.sin(n * 127.1) * 43758.5453; return x - Math.floor(x); };
  // Pure black or white swatches would read as a hole or a blown-out blob; keep shells in a visible range.
  const shell = (out, hex, fallback) => { out.set(hex || fallback); const hsl = out.getHSL({}); return out.setHSL(hsl.h, hsl.s, clamp(hsl.l, 0.08, 0.8)); };
  const fxOf = K => K.brightness ? FX[K.effect] || 'static' : 'off';
  let tRGB = 0, hover = null, rimMoving = false;
  function keyColor(k, t, now, out) {
    const K = sc.keyboard; if (!K) return out.setRGB(0, 0, 0);
    const fx = fxOf(K), lit = K.brightness / 4, spd = 0.35 + K.speed * 0.35, nx0 = (k.x + 3.6) / 7.2, nx = K.reverse ? 1 - nx0 : nx0;
    let inten = 1;
    if (fx === 'off') inten = 0;
    else if (fx === 'breathe') inten = 0.1 + 0.9 * (0.5 + 0.5 * Math.sin(t * spd * 2.2));
    else if (fx === 'wave') inten = 0.18 + 0.82 * Math.pow(0.5 + 0.5 * Math.sin(nx * 9 - t * spd * 5), 2);
    else if (fx === 'ripple') { const d = Math.hypot(k.x, (k.z - 0.1) * 1.4), ph = (t * spd * 2.2) % 4.5; inten = 0.1 + 0.9 * Math.exp(-((d - ph * 1.3) ** 2) * 2.5); }
    else if (fx === 'rain') { const c = k.col, sp = 0.5 + hash(c) * 0.9, pos = ((t * spd * sp * 0.55 + hash(c + 9.7) * 3) % 1.5) * 7 - 0.8, dd = k.row - pos;
      inten = 0.07 + 0.93 * (dd <= 0.3 ? Math.exp(-(dd * dd) * 0.7) : Math.exp(-(dd * dd) * 6)); }
    else if (fx === 'snow') inten = 0.06 + 0.94 * Math.pow(Math.max(0, Math.sin(t * spd * 1.4 + hash(k.led) * 40)), 12);
    else if (fx === 'scan') inten = 0.06 + 0.94 * Math.exp(-(((nx - (0.5 + 0.5 * Math.sin(t * spd * 1.6))) * 7) ** 2));
    else if (fx === 'bars') inten = (5 - k.row) / 6 < 0.5 + 0.5 * Math.sin(t * spd * 3 + hash(k.col) * 6.3) ? 1 : 0.06;
    else if (fx === 'clouds') inten = 0.2 + 0.8 * (0.5 + 0.5 * Math.sin(nx * 4 - t * spd * 0.8 + Math.sin(k.row * 1.3 + t * spd * 0.5) * 1.5));
    K.rainbow ? out.setHSL(((nx * 0.85 - t * spd * 0.22) % 1 + 1) % 1, 0.95, 0.55) : out.set(K.color);
    let flash = 0; for (const r of ripples) { const age = now - r.t0, d = Math.hypot(k.x - r.x, k.z - r.z); flash = Math.max(flash, Math.exp(-((d - age * 5.5) ** 2) * 5) * Math.max(0, 1 - age / 0.9)); }
    out.multiplyScalar(inten * lit);
    if (flash) out.lerp(tc.setRGB(1, 1, 1), flash * 0.85);
    return out;
  }
  function updateWorld(now, dt) {
    const animOK = sc.fps !== 'demand', K = sc.keyboard, lit = K ? K.brightness / 4 : 0.6, ns = now / 1000;
    if (animOK) tRGB += dt;
    for (let i = ripples.length - 1; i >= 0; i--) if (ns - ripples[i].t0 > 1.2) ripples.splice(i, 1);
    avg.setRGB(0, 0, 0);
    for (const k of keys) { keyColor(k, tRGB, ns, kc); live.glow.setColorAt(k.led, kc); avg.add(kc);
      if (k.leg) live.leg.setColorAt(k.leg[1], tc.copy(kc).multiplyScalar(1.35).addScalar(0.03)); }
    live.glow.instanceColor.needsUpdate = live.leg.instanceColor.needsUpdate = true;
    avg.multiplyScalar(1 / keys.length);
    const lum = Math.max(avg.r, avg.g, avg.b);
    kbLight.color.copy(avg).multiplyScalar(lum ? 1 / lum : 0); kbLight.intensity = 9 * lum;
    live.under.color.copy(avg).multiplyScalar(1.8); live.deskGlow.color.copy(avg).multiplyScalar(0.6);
    // pressed keys dip
    for (const [led, t0] of pressed) { const k = keys[led], a = (now - t0) / 200, dy = a < 1 ? -0.07 * Math.sin(a * PI) : 0;
      const [im, i] = k.cap; dummy.position.set(k.x, k.y0 + dy, k.z); dummy.updateMatrix(); im.setMatrixAt(i, dummy.matrix); im.instanceMatrix.needsUpdate = true;
      if (k.leg) { dummy.position.set(k.legX, k.legY + dy, k.z); dummy.updateMatrix(); live.leg.setMatrixAt(k.leg[1], dummy.matrix); live.leg.instanceMatrix.needsUpdate = true; }
      if (a >= 1) pressed.delete(led); }
    // PC, LED strip and bias light follow the keyboard colour
    K?.rainbow ? sync.setHSL((tRGB * (0.05 + K.speed * 0.03)) % 1, 0.9, 0.55) : sync.set(K?.color || '#3B82F6');
    const pcLvl = 0.35 + 0.65 * lit;
    live.fanRing.color.copy(sync).multiplyScalar(1.4 * pcLvl); live.blade.emissive.copy(sync).multiplyScalar(0.55 * pcLvl);
    live.pcStrip.color.copy(sync).multiplyScalar(1.3 * pcLvl); live.strip.color.copy(sync).multiplyScalar(1.3 * pcLvl);
    live.floorGlow.color.copy(sync).multiplyScalar(0.5 * pcLvl); live.bias.color.copy(sync).multiplyScalar(0.5 * pcLvl);
    live.pcLight.color.copy(sync); live.pcLight.intensity = 7 * pcLvl;
    live.ram.forEach((m, i) => m.color.setHSL(((tRGB * 0.08 + i * 0.12) % 1), 0.9, 0.55).multiplyScalar(pcLvl));
    if (animOK) rotors.forEach((r, i) => r.rotation.z -= dt * (mode === '3d' ? 9 + i : 2.5));
    shell(live.skin.color, sc.mouse?.hex, '#2A2D34');
    shell(live.hsShell.color, sc.headset?.hex, '#E8ECF2');
    live.micLed.color.set(sc.headset?.micMuted ? 0xff4d4d : 0x4ade80);
    live.hsRing.color.set(0x7db2ff).multiplyScalar(0.15 + 0.85 * (sc.headset?.volume ?? 0) / 100);
    // hover rim, and dim for unfocused or disconnected devices; the open device keeps its softer rim under the
    // pointer, so the keys being tapped stay readable
    const a = 1 - Math.exp(-dt * 10); rimMoving = false;
    for (const d of DEVICES) { const U = devU[d], rg = d === focus ? 0.35 : d === hover ? 0.9 : 0, dg = (focus && d !== focus) || !sc[d] ? 1 : 0;
      for (const [u, g] of [[U.rim, rg], [U.dim, dg]]) { if (Math.abs(g - u.value) > 0.004) { u.value += (g - u.value) * a; rimMoving = true; } else u.value = g; } }
  }
  const rgbAnimated = () => sc.keyboard && fxOf(sc.keyboard) !== 'off' && (sc.keyboard.rainbow || fxOf(sc.keyboard) !== 'static');
  const capFps = () => sc.fps === '30' ? 30 : 60;
  // 3D animates (fans, RGB) at the cap; Isometric and Strip draw on demand and tick RGB at 20 fps.
  const steadyFps = () => sc.fps === 'demand' ? 0 : mode === '3d' ? capFps() : rgbAnimated() ? 20 : 0;

  // ── render loop: capped, and stops entirely when nothing moves or the flyout is hidden ──
  let raf = 0, lastFrame = 0, dirty = true, rigMoving = false, dragging = false;
  function invalidate() { dirty = true; if (!raf && !document.hidden) raf = requestAnimationFrame(loop); }
  function loop(now) {
    raf = 0;
    if (document.hidden) return;
    const transient = dirty || rigMoving || rimMoving || pressed.size || ripples.length || dragging;
    const target = transient ? capFps() : steadyFps();
    if (!target) return;
    if (now - lastFrame >= 1000 / target - 2) frame(now);
    raf = requestAnimationFrame(loop);
  }
  function frame(now) {
    const dt = Math.min(0.1, lastFrame ? (now - lastFrame) / 1000 : 0.016); lastFrame = now;
    rigMoving = stepRig(dt); applyCamera(); updateWorld(now, dt);
    renderer.render(scene, cam); dirty = false;
    api.onFrame?.();
  }
  document.addEventListener('visibilitychange', () => { lastFrame = 0; invalidate(); });

  // ── picking, hover, orbit, wheel ──
  const ray = new THREE.Raycaster(), ndc = new THREE.Vector2(), pickables = DEVICES.map(d => dev[d]);
  function pick(e) {
    const r = canvas.getBoundingClientRect(); ndc.set((e.clientX - r.left) / r.width * 2 - 1, -((e.clientY - r.top) / r.height) * 2 + 1);
    ray.setFromCamera(ndc, cam);
    const hits = ray.intersectObjects(pickables, true).filter(h => !h.object.userData.noPick); if (!hits.length) return {};
    let o = hits[0].object; while (o && !o.userData.dev) o = o.parent;
    const cap = hits.find(h => h.object.userData.keys);
    return { dev: o?.userData.dev, key: cap && o?.userData.dev === 'keyboard' ? cap.object.userData.keys[cap.instanceId] : null };
  }
  function pressKey(led) { pressed.set(led, performance.now()); ripples.push({ x: keys[led].x, z: keys[led].z, t0: performance.now() / 1000 }); invalidate(); }
  let down = null;
  canvas.addEventListener('pointerdown', e => { down = { x: e.clientX, y: e.clientY, az: user.az, el: user.el }; dragging = false; canvas.setPointerCapture(e.pointerId); });
  canvas.addEventListener('pointermove', e => {
    if (down) { const dx = e.clientX - down.x, dy = e.clientY - down.y;
      if (!dragging && Math.hypot(dx, dy) > 5) { dragging = true; canvas.style.cursor = 'grabbing'; }
      if (dragging && mode === '3d') { user.az = clamp(down.az - dx * 0.006, -1.1, 1.1); user.el = clamp(down.el + dy * 0.004, -0.4, 0.7); computeGoal(); }
      return; }
    const h = pick(e).dev || null; if (h !== hover) { hover = h; invalidate(); }
    canvas.style.cursor = hover && (hover !== focus || focus === 'keyboard') ? 'pointer' : mode === '3d' ? 'grab' : 'default';
  });
  canvas.addEventListener('pointerup', e => {
    if (!down) return; const wasDrag = dragging; down = null; dragging = false; canvas.style.cursor = '';
    if (wasDrag) { invalidate(); return; }
    const hit = pick(e); if (hit.key != null && focus === 'keyboard') return pressKey(hit.key);
    api.onPick?.(hit.dev || null);
  });
  canvas.addEventListener('pointerleave', () => { if (hover) { hover = null; invalidate(); } });
  canvas.addEventListener('wheel', e => { if (mode === 'strip') return; e.preventDefault(); user.zoom = clamp(user.zoom * Math.exp(e.deltaY * 0.001), 0.5, 1.8); computeGoal(); }, { passive: false });

  const ro = new ResizeObserver(() => { const p = canvas.parentElement; if (!p) return; renderer.setSize(p.clientWidth, p.clientHeight, false); computeGoal(); });
  const tv = new V3();
  const api = {
    attach(el) { el.appendChild(canvas); ro.disconnect(); ro.observe(el); },
    setScene(s) { sc = s; invalidate(); },
    setMode(m) { if (m === mode || !MODES[m]) return; mode = m; user = { az: 0, el: 0, zoom: 1 }; computeGoal(); },
    setFocus(d) { if (d === focus) return; focus = d; user = { az: 0, el: 0, zoom: 1 }; computeGoal(); },
    setInsets({ top = 0, right = 0, bottom = 0, left = 0 }) { if (goal.it === top && goal.ir === right && goal.ib === bottom && goal.il === left) return;
      Object.assign(goal, { it: top, ir: right, ib: bottom, il: left }); computeGoal(); },
    // Screen position of a named anchor on a model, in canvas pixels.
    project(name) { const o = anchors[name]; if (!o) return null; o.getWorldPosition(tv).project(cam); return { x: (tv.x + 1) / 2 * canvas.clientWidth, y: (1 - tv.y) / 2 * canvas.clientHeight, z: tv.z }; },
    invalidate,
    onPick: null, onFrame: null,
  };
  return api;
}
