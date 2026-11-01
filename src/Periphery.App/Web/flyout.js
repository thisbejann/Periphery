// The flyout page: the live 3D desk, callout cards joined to the part of each device they change, a
// settings popover behind the gear, and a panel with every setting of the open device. State comes from
// the app as one snapshot (FlyoutBridge.cs); every change goes back as a message and the next snapshot
// redraws the cards, so the view models stay the only source of truth.
import { createEngine, DEVICES } from './desk.js';

const webview = window.chrome?.webview;
const send = msg => webview?.postMessage(msg);
const $ = id => document.getElementById(id);

let app = null;     // the last { type: 'state' } snapshot
let view = 'home';  // 'home', or the kind of the device whose cards are open
let pop = null;     // null, 'prefs' (the gear) or 'all' (every setting of the open device)

const NAMES = { headset: 'Headset', keyboard: 'Keyboard', mouse: 'Mouse' };
const ICON = {
  mouse: '<svg aria-hidden="true" class="i" viewBox="0 0 24 24"><rect x="6.5" y="3" width="11" height="18" rx="5.5"/><path d="M12 3v6"/></svg>',
  keyboard: '<svg aria-hidden="true" class="i" viewBox="0 0 24 24"><rect x="2.5" y="6.5" width="19" height="11" rx="2"/><path d="M6 10h.01M9 10h.01M12 10h.01M15 10h.01M18 10h.01M7.5 14h9"/></svg>',
  headset: '<svg aria-hidden="true" class="i" viewBox="0 0 24 24"><path d="M4 15v-3a8 8 0 0 1 16 0v3"/><rect x="3" y="14" width="4" height="6.5" rx="1.5"/><rect x="17" y="14" width="4" height="6.5" rx="1.5"/></svg>',
  prefs: '<svg aria-hidden="true" class="i" viewBox="0 0 24 24"><circle cx="12" cy="12" r="3"/><path d="M19.4 15a1.7 1.7 0 0 0 .3 1.8l.1.1a2 2 0 1 1-2.8 2.8l-.1-.1a1.7 1.7 0 0 0-1.8-.3 1.7 1.7 0 0 0-1 1.5V21a2 2 0 1 1-4 0v-.1a1.7 1.7 0 0 0-1.1-1.5 1.7 1.7 0 0 0-1.8.3l-.1.1a2 2 0 1 1-2.8-2.8l.1-.1a1.7 1.7 0 0 0 .3-1.8 1.7 1.7 0 0 0-1.5-1H3a2 2 0 1 1 0-4h.1a1.7 1.7 0 0 0 1.5-1.1 1.7 1.7 0 0 0-.3-1.8l-.1-.1a2 2 0 1 1 2.8-2.8l.1.1a1.7 1.7 0 0 0 1.8.3H9a1.7 1.7 0 0 0 1-1.5V3a2 2 0 1 1 4 0v.1a1.7 1.7 0 0 0 1 1.5 1.7 1.7 0 0 0 1.8-.3l.1-.1a2 2 0 1 1 2.8 2.8l-.1.1a1.7 1.7 0 0 0-.3 1.8V9a1.7 1.7 0 0 0 1.5 1H21a2 2 0 1 1 0 4h-.1a1.7 1.7 0 0 0-1.5 1z"/></svg>',
};
const THUMB = {
  '3d': '<svg aria-hidden="true" viewBox="0 0 80 40"><path d="M10 33 L70 33 L60 21 L20 21Z" fill="rgba(125,178,255,.22)" stroke="#7DB2FF" stroke-width="1.2"/><rect x="31" y="7" width="18" height="11" rx="1.5" fill="#7DB2FF" opacity=".75"/><path d="M38 18v3" stroke="#7DB2FF"/><rect x="62" y="12" width="5" height="12" rx="1" fill="#7DB2FF" opacity=".5"/><rect x="26" y="25" width="22" height="4" rx="1" fill="#7DB2FF" opacity=".8"/><ellipse cx="54" cy="27" rx="2.2" ry="3" fill="#F28A2E"/></svg>',
  iso: '<svg aria-hidden="true" viewBox="0 0 80 40"><path d="M40 10 L68 22 L40 34 L12 22Z" fill="rgba(125,178,255,.22)" stroke="#7DB2FF" stroke-width="1.2"/><path d="M34 8 L46 13 L46 4 L34 -1Z" transform="translate(0 6)" fill="#7DB2FF" opacity=".75"/><path d="M30 22 L42 27 L48 24 L36 19Z" fill="#7DB2FF" opacity=".85"/><ellipse cx="52" cy="23" rx="2.2" ry="1.5" fill="#F28A2E"/></svg>',
  strip: '<svg aria-hidden="true" viewBox="0 0 80 40"><rect x="5" y="12" width="70" height="17" rx="5" fill="rgba(125,178,255,.22)" stroke="#7DB2FF" stroke-width="1.2"/><rect x="31" y="15" width="18" height="8" rx="1" fill="#7DB2FF" opacity=".75"/><rect x="27" y="24" width="20" height="2.4" rx="1" fill="#7DB2FF"/><rect x="11" y="17" width="7" height="9" rx="3" fill="none" stroke="#7DB2FF"/><ellipse cx="55" cy="25" rx="2.4" ry="1.4" fill="#F28A2E"/><rect x="64" y="15" width="5" height="11" rx="1" fill="#7DB2FF" opacity=".5"/></svg>',
};

const esc = s => String(s ?? '').replace(/[&<>"']/g, c => `&#${c.charCodeAt(0)};`);
// Every control carries the value it sends as JSON, so one handler serves toggles, swatches and steppers.
const val = v => esc(JSON.stringify(v));
const reduced = () => app?.prefs.reduceMotion || matchMedia('(prefers-reduced-motion: reduce)').matches;

// One model per kind on the desk: prefer a device we can configure, and a C-Media headset over a plain one.
const slot = kind => (app?.devices ?? []).filter(d => d.kind === kind)
  .sort((a, b) => !!b.settings - !!a.settings || !!b.settings?.hasDsp - !!a.settings?.hasDsp)[0] ?? null;
const current = () => view === 'home' ? null : slot(view);

function statusOf(d) {
  if (!d) return 'Not connected';
  const s = d.settings;
  if (!s) return 'Detected';
  if (!d.loaded) return d.busy ? 'Reading…' : d.status ? 'Unavailable' : '…';
  if (d.kind === 'mouse') return !s.online ? 'Asleep' : s.battery == null ? 'Online' : `${s.battery}%${s.charging ? ' · charging' : ''}`;
  if (d.kind === 'headset') return !s.on ? 'Off' : s.battery != null ? `${s.battery}%` : s.muted ? 'Muted' : `${s.volume}%`;
  return s.brightness ? `${s.rainbow ? 'Rainbow ' : ''}${effectName(s)}` : 'Lights off';
}
const effectName = s => { const label = s.effectOptions.find(o => o.value === s.effect)?.label ?? ''; return label.split(' · ')[1] ?? label; };

// ───────────────────────── callout cards ─────────────────────────
const card = (anchor, label, inner, { attrs = '', tag = 'div', cls = '', foot = '' } = {}) =>
  `<${tag} class="co ${cls}" data-anchor="${anchor}" ${attrs}><small>${label}</small><div class="r">${inner}</div>${foot}</${tag}>`;
const toggle = (anchor, label, key, on) =>
  card(anchor, label, `<b>${on ? 'On' : 'Off'}</b><span class="sw"></span>`, { tag: 'button', cls: on ? 'on' : '', attrs: `data-set="${key}" data-value="${val(!on)}" aria-label="${label}" aria-pressed="${on}"` });
const options = (key, value, list, label) =>
  `<select data-set="${key}" aria-label="${label}">${value == null || list.some(o => o.value === value) ? '' : '<option disabled selected>—</option>'}`
  + list.map(o => `<option value="${val(o.value)}"${o.value === value ? ' selected' : ''}>${esc(o.label)}</option>`).join('') + '</select>';
const choice = (anchor, label, key, value, list) =>
  card(anchor, label, `<b>${esc(list.find(o => o.value === value)?.label ?? 'Custom')}</b><i class="ch">›</i>${options(key, value, list, label)}`, { cls: 'choice' });
const slider = (anchor, label, key, value, max, unit, lead = '') =>
  card(anchor, label, `${lead}<input type="range" class="thin" data-set="${key}" min="0" max="${max}" value="${value}" style="--p:${value / max * 100}%" aria-label="${label}">`
    + `<b data-show="${key}" data-unit="${unit}" style="min-width:34px;text-align:right">${value}${unit}</b>`);
const battery = (anchor, pct, note) =>
  card(anchor, 'Battery', `<b>${pct == null ? '—' : pct + '%'}</b>${note ? `<em>${note}</em>` : ''}<span class="bat"><i style="width:${pct ?? 0}%"></i></span>`);
const away = (anchor, label, state, hint) =>
  card(anchor, label, `<b>${state}</b><button class="mini" data-retry title="Retry" aria-label="Retry">⟳</button>`, { cls: 'warn', foot: `<em>${hint}</em>` });
const more = () => `<button class="co" data-all><small>More</small><div class="r"><b>All settings</b><i class="ch">›</i></div></button>`;

function cardsHTML() {
  if (view === 'home') return DEVICES.map(k => { const d = slot(k);
    return `<button class="co home ${d ? '' : 'off'}" data-open="${k}" data-anchor="${k}" ${d ? `title="${esc(d.name)}"` : 'disabled'} aria-label="${NAMES[k]}: ${esc(statusOf(d))}">`
      + `<small>${NAMES[k]}</small><div class="r"><b>${esc(statusOf(d))}</b>${ICON[k]}</div></button>`; }).join('');
  const d = current(), s = d.settings;
  if (!s) return card(view, 'Detected', '<em>Periphery can see this device but doesn\'t know its protocol, so there are no settings.</em>', { cls: 'wide' });
  if (!d.loaded) return card(view, esc(d.name), `<b>${d.busy ? 'Reading…' : 'Unavailable'}</b><button class="mini" data-retry title="Retry" aria-label="Retry">⟳</button>`);
  if (view === 'mouse') return !s.online ? away('mouse.top', 'Mouse', 'Asleep', 'Move it, then retry') : battery('mouse.rear', s.battery, s.charging ? 'charging' : '')
    + (d.finish ? card('mouse.top', 'Colourway', `<b><i class="sk" style="background:${esc(d.finish.hex)}"></i>${esc(d.finish.name)}</b>`, { attrs: 'title="Picked in ATK HUB"' }) : '')
    + choice('mouse.wheel', 'DPI', 'activeStage', s.activeStage, s.stages.map((dpi, i) => ({ value: i, label: `${dpi} DPI · stage ${i + 1}` })))
    + toggle('mouse.front', 'Motion sync', 'motionSync', s.motionSync)
    + choice('mouse.nose', 'Polling rate', 'pollingHz', s.pollingHz, s.pollingOptions)
    + choice('mouse.base', 'Lift-off distance', 'liftOff', s.liftOff, s.liftOffOptions)
    + choice('mouse.left', 'Button debounce', 'debounceMs', s.debounceMs, s.debounceOptions)
    + choice('mouse.side', 'Sleep after', 'sleep', s.sleep, s.sleepOptions) + more();
  if (view === 'keyboard') return card('kb.esc', 'Brightness', `<button class="mini" data-set="brightness" data-value="${val(Math.max(0, s.brightness - 1))}" aria-label="Brightness down">−</button>`
      + `<b>${s.brightness} / 4</b><button class="mini" data-set="brightness" data-value="${val(Math.min(4, s.brightness + 1))}" aria-label="Brightness up">+</button>`)
    + toggle('kb.edge', 'Rainbow colors', 'rainbow', s.rainbow)
    + card('kb.center', 'Colour', swatches(s))
    + slider('kb.arrows', 'Speed', 'speed', s.speed, 4, '')
    + choice('kb.space', 'Effect', 'effect', s.effect, s.effectOptions)
    + choice('kb.port', 'Polling rate', 'polling', s.polling, s.pollingOptions) + more();
  const presets = s.eqPresets.map(p => ({ value: p, label: p }));
  return (s.on ? (s.hasBattery ? battery('hs.cupR', s.battery, s.power === 'On battery' ? '' : s.power.toLowerCase()) : '') : away('hs.cupR', 'Headset', 'Off', 'Turn it on, then retry'))
    + (s.hasSpeaker ? slider('hs.plateR', 'Volume', 'volume', s.volume, 100, '%',
      `<button class="mini ${s.muted ? 'muted' : ''}" data-set="muted" data-value="${val(!s.muted)}" title="Mute headphones" aria-label="Mute headphones" aria-pressed="${s.muted}">${s.muted ? '🔇' : '🎧'}</button>`) : '')
    + (s.hasMic ? slider('hs.mic', 'Mic level', 'micVolume', s.micVolume, 100, '%')
      + card('hs.led', 'Microphone', `<b>${s.micMuted ? 'Muted' : 'Live'}</b><span class="sw"></span>`,
        { tag: 'button', cls: s.micMuted ? 'muted' : 'on', attrs: `data-set="micMuted" data-value="${val(!s.micMuted)}" aria-label="Mute microphone" aria-pressed="${s.micMuted}"` }) : '')
    + (s.hasDsp ? toggle('hs.cupL', 'Equalizer', 'eqEnabled', s.eqEnabled) + choice('hs.cupL2', 'EQ preset', 'eqPreset', s.eqPreset, presets) + more() : '');
}
const swatches = s => `<span class="swatches">${s.swatches.map(c => `<button class="swatch ${!s.rainbow && s.color.toUpperCase() === c ? 'sel' : ''}" data-set="color" data-value="${val(c)}" style="background:${c}" title="${c}" aria-label="Colour ${c}"></button>`).join('')}</span>`;

// ───────────────────────── popovers: the gear, and every setting of a device ─────────────────────────
const line = (label, control, sub = '') => `<div class="pline"><span>${label}${sub ? `<small>${sub}</small>` : ''}</span>${control}</div>`;
const sw = (attrs, on, label) => `<button class="${on ? 'on' : ''}" ${attrs} aria-label="${label}" aria-pressed="${on}"><span class="sw"></span></button>`;
const setSw = (key, on, label) => sw(`data-set="${key}" data-value="${val(!on)}"`, on, label);
const range = (key, value, min, max, label, unit = '') => `<input type="range" class="thin" data-set="${key}" min="${min}" max="${max}" value="${value}" style="--p:${(value - min) / (max - min) * 100}%" aria-label="${label}"><b class="val" data-show="${key}" data-unit="${unit}">${value}${unit}</b>`;

function prefsHTML() {
  const p = app.prefs, pref = (key, label, sub) => line(label, sw(`data-pref="${key}" data-value="${val(!p[key])}"`, p[key], label), sub);
  const vm = [['3d', '3D', 'Live desk'], ['iso', 'Isometric', 'Diorama'], ['strip', 'Strip', 'Desk as tabs']];
  const fps = [['60', '60 fps cap'], ['30', '30 fps cap'], ['demand', 'On demand']];
  return `<div class="prefs"><h3>${ICON.prefs} Settings</h3>
    <div class="plabel">View</div>
    <div class="vm">${vm.map(([k, b, e]) => `<button class="${p.viewMode === k ? 'sel' : ''}" data-pref="viewMode" data-value="${val(k)}" aria-pressed="${p.viewMode === k}">${THUMB[k]}<b>${b}</b><em>${e}</em></button>`).join('')}</div>
    <div class="plabel">Rendering</div>
    <div class="seg">${fps.map(([k, l]) => `<button class="${p.fps === k ? 'sel' : ''}" data-pref="fps" data-value="${val(k)}" aria-pressed="${p.fps === k}">${l}</button>`).join('')}</div>
    <div class="pnote">${p.fps === 'demand' ? 'Draws only when something changes. RGB and fans freeze.' : '3D animates while visible. Isometric and Strip draw on demand and tick RGB at 20 fps.'}</div>
    ${pref('labels', 'Device labels', 'Status cards over the desk')}
    ${pref('reduceMotion', 'Reduce motion', 'Jump the camera instead of flying')}
    ${pref('startWithWindows', 'Start with Windows')}
    <div class="about">Periphery ${esc(app.version)} · three.js r169</div></div>`;
}

function allHTML(d) {
  const s = d.settings, h = `<div class="prefs"><h3>${ICON[d.kind]} ${esc(d.name)}</h3>`;
  if (d.kind === 'mouse') return h
    + `<div class="plabel">DPI</div>` + line('DPI stages', options('stageCount', s.stageCount, s.stageCountOptions.map(n => ({ value: n, label: `${n}` })), 'DPI stages'))
    + `<div class="stages">${s.stages.map((dpi, i) => `<label><input type="radio" name="stage" data-set="activeStage" data-value="${val(i)}" ${i === s.activeStage ? 'checked' : ''} aria-label="Make stage ${i + 1} active">`
      + `Stage ${i + 1}<span>${i === s.activeStage ? 'active' : ''}</span><input class="num" type="number" data-stage="${i}" value="${dpi}" ${s.canEditDpi ? '' : 'disabled'} aria-label="DPI for stage ${i + 1}"> DPI</label>`).join('')}</div>`
    + `<div class="pnote">${esc(s.dpiHint)}</div><div class="plabel">Sensor</div>`
    + line('Polling rate', options('pollingHz', s.pollingHz, s.pollingOptions, 'Polling rate'))
    + line('Lift-off distance', options('liftOff', s.liftOff, s.liftOffOptions, 'Lift-off distance'))
    + line('Button debounce', options('debounceMs', s.debounceMs, s.debounceOptions, 'Button debounce'))
    + line('Sleep after', options('sleep', s.sleep, s.sleepOptions, 'Sleep after'))
    + line('Motion sync', setSw('motionSync', s.motionSync, 'Motion sync'))
    + line('Angle snapping', setSw('angleSnapping', s.angleSnapping, 'Angle snapping'))
    + line('Ripple control', setSw('rippleControl', s.rippleControl, 'Ripple control'))
    + line('Long-distance mode', setSw('longDistance', s.longDistance, 'Long-distance mode'))
    + `<div class="about">${esc(s.sensor)} · firmware ${esc(s.firmware)}</div></div>`;
  if (d.kind === 'keyboard') return h
    + `<div class="plabel">Lighting</div>`
    + line('Effect', options('effect', s.effect, s.effectOptions, 'Effect'))
    + line('Brightness', range('brightness', s.brightness, 0, 4, 'Brightness'))
    + line('Speed', range('speed', s.speed, 0, 4, 'Speed'))
    + line('Reverse direction', setSw('reverse', s.reverse, 'Reverse direction'))
    + line('Rainbow colors', setSw('rainbow', s.rainbow, 'Rainbow colors'))
    + line('Colour', swatches(s)) + line('Hex', `<input class="hex" value="${esc(s.color)}" maxlength="7" spellcheck="false" aria-label="Colour hex">`)
    + `<div class="plabel">Keyboard</div>`
    + line('Polling rate', options('polling', s.polling, s.pollingOptions, 'Polling rate'))
    + line('Lock Windows key', setSw('winLock', s.winLock, 'Lock Windows key'))
    + line('Swap WASD and arrows', setSw('wasdSwap', s.wasdSwap, 'Swap WASD and arrows')) + '</div>';
  const fx = (key, list) => list.map((e, i) => line(esc(e.label), sw(`data-set="${key}" data-value="${val({ index: i, on: !e.on })}"`, e.on, esc(e.label)))).join('');
  return h
    + (s.hasSpeaker ? `<div class="plabel">Headphones</div>` + line('Volume', range('volume', s.volume, 0, 100, 'Volume', '%')) + line('Mute headphones', setSw('muted', s.muted, 'Mute headphones')) : '')
    + (s.hasMic ? `<div class="plabel">Microphone</div>` + line('Mic level', range('micVolume', s.micVolume, 0, 100, 'Mic level', '%')) + line('Mute microphone', setSw('micMuted', s.micMuted, 'Mute microphone')) : '')
    + (s.hasDsp ? `<div class="plabel">Equalizer</div>` + line('Equalizer', setSw('eqEnabled', s.eqEnabled, 'Equalizer'))
      + line('Preset', options('eqPreset', s.eqPreset, s.eqPresets.map(p => ({ value: p, label: p })), 'Equalizer preset'))
      + `<div class="bands ${s.eqEnabled ? '' : 'off'}">${s.bands.map((b, i) => `<label><b data-show="band${i}" data-unit="">${b.gain}</b><input type="range" data-band="${i}" min="${s.eqMin}" max="${s.eqMax}" value="${b.gain}" ${s.eqEnabled ? '' : 'disabled'} aria-label="${esc(b.label)} band">${esc(b.label)}</label>`).join('')}</div>`
      + `<div class="pnote">Band gains in dB (±${s.eqMax}).</div><div class="plabel">Effects</div>` + fx('effect', s.effects)
      + `<div class="plabel">Microphone effects</div>` + fx('micEffect', s.micEffects) : '')
    + (s.hasBattery && s.on ? `<div class="about">Battery ${s.battery ?? '—'}% · ${esc(s.power)}</div>` : '') + '</div>';
}

// ───────────────────────── the page ─────────────────────────
const flyout = $('flyout'), body = $('body'), backBtn = $('back'), gearBtn = $('gear'), refreshBtn = $('refresh'), summary = $('summary');
gearBtn.innerHTML = ICON.prefs;
body.innerHTML = `<div class="vbx"><div class="stage" aria-hidden="true"></div><div class="strip-frame"></div><svg class="leaders" aria-hidden="true"></svg><div class="cos"></div>
  <div class="vbx-cap"></div><div class="vbx-pop scroll"></div></div>`;
const root = body.firstElementChild, cos = root.querySelector('.cos'), svg = root.querySelector('.leaders'), popEl = root.querySelector('.vbx-pop'), cap = root.querySelector('.vbx-cap');

let engine;
try { engine = createEngine(); }
catch (err) { body.innerHTML = `<div class="load">Couldn't start the 3D desk: ${esc(err.message)}</div>`; throw err; }
engine.attach(root.querySelector('.stage'));

// A redraw replaces the cards' DOM, which would cut short a slider drag or a typed DPI; hold it until the
// gesture ends. The value the user is setting comes back in the next snapshot anyway.
let holding = false;
const editing = () => holding || document.activeElement?.matches('input.num, input.hex');
root.addEventListener('pointerdown', e => { if (!e.target.closest('canvas')) holding = true; });
addEventListener('pointerup', () => { if (holding) { holding = false; render(); } });
addEventListener('pointercancel', () => { holding = false; render(); });
root.addEventListener('focusout', () => setTimeout(render));

let drawn = { cards: null, pop: null };
function render() {
  if (!app) return;
  if (view !== 'home' && !slot(view)) { view = 'home'; if (pop === 'all') pop = null; }
  const mode = app.prefs.viewMode, home = view === 'home', d = current();
  if (pop === 'all' && !d?.settings) pop = null;

  summary.textContent = app.summary;
  summary.classList.toggle('live', app.devices.length > 0);
  refreshBtn.classList.toggle('spin', app.scanning);
  gearBtn.classList.toggle('on', pop === 'prefs');
  backBtn.classList.toggle('show', !home || !!pop);
  flyout.classList.toggle('reduced', reduced());
  root.dataset.mode = mode;
  root.classList.toggle('pop', !!pop);
  root.classList.toggle('nolabels', home && !app.prefs.labels);
  // Hidden cards stay in the DOM for the fade; inert keeps them out of reach of clicks, Tab and screen readers.
  cos.inert = !!pop || (home && !app.prefs.labels);

  engine.setScene(sceneState());
  engine.setMode(mode);
  engine.setFocus(home ? null : view);
  if (editing()) return;

  const popHTML = pop === 'prefs' ? prefsHTML() : pop === 'all' ? allHTML(d) : '';
  if (popHTML !== drawn.pop) { const top = popEl.scrollTop; redraw(popEl, popHTML); popEl.scrollTop = top; drawn.pop = popHTML; }
  popEl.classList.toggle('all', pop === 'all');
  const cardHTML = cardsHTML();
  if (cardHTML !== drawn.cards) { redraw(cos, cardHTML); drawn.cards = cardHTML; }
  cap.innerHTML = home ? (app.devices.length || app.scanning ? '' : '<b>No devices yet</b>Plug one in or press refresh.')
    : `<b>${esc(d.name)}</b>${esc(d.detail)}${d.status ? `<span class="warn">${esc(d.status)}</span>` : ''}`;
  layout(mode, home);
}

// Replaces a container's controls, keeping keyboard focus on the same control (a slider stepped with arrow keys).
function redraw(container, html) {
  const a = document.activeElement, keep = container.contains(a) ? ['set', 'band', 'stage', 'pref', 'open'].find(k => a.dataset[k] != null) : null;
  container.innerHTML = html;
  if (keep) container.querySelector(`[data-${keep}="${a.dataset[keep]}"]`)?.focus();
}

// Places the cards: home cards in three corners, a keyboard's under it, others in a column on the right.
function layout(mode, home) {
  const W = root.clientWidth, H = root.clientHeight, cards = [...cos.children];
  const grid = (y0, cols) => { const gap = 8, cw = (W - 24 - gap * (cols - 1)) / cols; cards.forEach(c => c.style.width = cw + 'px');
    const ys = Array(cols).fill(y0); cards.forEach((c, i) => { const col = i % cols; c.style.left = 12 + col * (cw + gap) + 'px'; c.style.top = ys[col] + 'px'; ys[col] += c.offsetHeight + gap; }); return Math.max(...ys); };
  let ins;
  if (mode === 'strip') { ins = { top: 6, left: 12, right: 12, bottom: H - 146 }; grid(164, home ? 3 : 2); }
  else if (home) { const [h, k, m] = cards, at = (c, x, y) => { c.style.left = x + 'px'; c.style.top = y + 'px'; };
    at(h, 12, 10); at(k, 12, H - k.offsetHeight - 12); at(m, W - m.offsetWidth - 12, H - m.offsetHeight - 12); ins = { top: 40, bottom: 40 }; }
  else if (view === 'keyboard') { const total = grid(0, 2), y0 = H - total - 4; cards.forEach(c => c.style.top = (parseFloat(c.style.top) + y0) + 'px'); ins = { top: 30, bottom: H - y0 + 6 }; }
  else { const cw = 166, x = W - cw - 10; cards.forEach(c => c.style.width = cw + 'px'); const total = cards.reduce((s, c) => s + c.offsetHeight + 7, -7);
    let y = Math.max(8, (H - total) / 2); cards.forEach(c => { c.style.left = x + 'px'; c.style.top = y + 'px'; y += c.offsetHeight + 7; }); ins = { right: cw + 18, top: 30, bottom: 40 }; }
  if (pop && mode !== 'strip') ins = { top: popEl.offsetHeight + 14 };
  engine.setInsets(ins);
}

function sceneState() {
  const k = slot('keyboard'), m = slot('mouse'), h = slot('headset'), ks = k?.settings, hs = h?.settings;
  return {
    fps: app.prefs.fps, reduceMotion: reduced(),
    keyboard: k && (ks ? { effect: ks.effect, brightness: ks.brightness, speed: ks.speed, rainbow: ks.rainbow, reverse: ks.reverse, color: ks.color }
      : { effect: 6, brightness: 2, speed: 2, rainbow: false, reverse: false, color: '#3B82F6' }),
    mouse: m && { hex: m.finish?.hex },
    headset: h && { hex: h.finish?.hex, micMuted: !!hs?.micMuted, volume: hs?.hasSpeaker ? hs.volume : 60 },
  };
}

// Leader lines from each card to its anchor on the model, redrawn with every frame the desk draws.
engine.onFrame = () => {
  if (pop || (view === 'home' && !app?.prefs.labels)) { svg.innerHTML = ''; return; }
  let out = '';
  for (const c of cos.children) { const p = engine.project(c.dataset.anchor); if (!p) continue;
    const x = c.offsetLeft, y = c.offsetTop, w = c.offsetWidth, h = c.offsetHeight; let d;
    if (x > p.x + 14) { const sy = y + Math.min(h / 2, 20); d = `M${x} ${sy} H${x - 12} L${p.x} ${p.y}`; }
    else if (x + w < p.x - 14) { const sy = y + Math.min(h / 2, 20); d = `M${x + w} ${sy} H${x + w + 12} L${p.x} ${p.y}`; }
    else if (y > p.y) d = `M${x + w / 2} ${y} V${y - 10} L${p.x} ${p.y}`;
    else d = `M${x + w / 2} ${y + h} V${y + h + 10} L${p.x} ${p.y}`;
    out += `<g class="${c.matches(':hover') ? 'hot' : ''}"><path d="${d}"/><circle class="ring" cx="${p.x}" cy="${p.y}" r="6"/><circle class="dot" cx="${p.x}" cy="${p.y}" r="2.4"/></g>`; }
  svg.innerHTML = out;
};
engine.onPick = kind => {
  if (pop) { pop = null; render(); return; }
  if (kind && slot(kind)) { if (kind !== view) open(kind); }
  else if (view !== 'home') goHome();
};

function open(kind) { view = kind; pop = null; send({ type: 'select', device: slot(kind).id }); render(); }
function goHome() { view = 'home'; pop = null; render(); }
function back() { if (pop) { pop = null; render(); } else goHome(); }
const setDevice = (key, value) => current() && send({ type: 'set', device: current().id, key, value });

root.addEventListener('click', e => {
  const t = e.target.closest('button'); if (!t || !root.contains(t)) return;
  if (t.dataset.open) open(t.dataset.open);
  else if (t.dataset.pref) send({ type: 'pref', key: t.dataset.pref, value: JSON.parse(t.dataset.value) });
  else if ('retry' in t.dataset) send({ type: 'retry', device: current()?.id });
  else if ('all' in t.dataset) { pop = 'all'; render(); }
  else if (t.dataset.set) setDevice(t.dataset.set, JSON.parse(t.dataset.value));
});
root.addEventListener('change', e => {
  const t = e.target;
  if (t.matches('select[data-set]')) { setDevice(t.dataset.set, JSON.parse(t.value)); t.blur(); }
  else if (t.matches('input[type=radio][data-set]')) setDevice(t.dataset.set, JSON.parse(t.dataset.value));
  else if (t.dataset.stage) setDevice('stageDpi', { index: +t.dataset.stage, dpi: +t.value });
  else if (t.matches('input.hex')) setDevice('color', t.value.trim());
});
root.addEventListener('input', e => {
  const r = e.target; if (r.type !== 'range') return;
  r.style.setProperty('--p', (r.value - r.min) / (r.max - r.min) * 100 + '%');
  const key = r.dataset.band ? `band${r.dataset.band}` : r.dataset.set;
  root.querySelectorAll(`[data-show="${key}"]`).forEach(b => b.textContent = r.value + b.dataset.unit);
  if (r.dataset.band) setDevice('band', { index: +r.dataset.band, gain: +r.value });
  else setDevice(r.dataset.set, +r.value);
});
root.addEventListener('keydown', e => { if (e.key === 'Enter' && e.target.matches('input.num, input.hex')) e.target.blur(); });
cos.addEventListener('pointerover', () => engine.invalidate());
cos.addEventListener('pointerout', () => engine.invalidate());

backBtn.onclick = back;
gearBtn.onclick = () => { pop = pop === 'prefs' ? null : 'prefs'; render(); };
$('close').onclick = () => send({ type: 'close' });
refreshBtn.onclick = () => send({ type: 'refresh' });
addEventListener('keydown', e => {
  if (e.key !== 'Escape') return;
  if (pop || view !== 'home') back();
  else send({ type: 'close' });
});
addEventListener('resize', render);
// Each time the flyout opens it rises out of the taskbar, like the system flyouts.
document.addEventListener('visibilitychange', () => {
  if (document.hidden || reduced()) return;
  flyout.classList.remove('enter'); void flyout.offsetWidth; flyout.classList.add('enter');
});

webview?.addEventListener('message', e => { if (e.data?.type === 'state') { app = e.data; render(); } });
send({ type: 'ready' });
