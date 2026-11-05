// Draws the controls a device's view model describes (ViewModels/Controls.cs), as a card on the desk or as a row
// in the "All settings" panel. Nothing here knows about a particular device.
export const esc = s => String(s ?? '').replace(/[&<>"']/g, c => `&#${c.charCodeAt(0)};`);
// Every control carries the value it sends as JSON, so one handler serves toggles, swatches and steppers.
export const val = v => esc(JSON.stringify(v));

export const card = (anchor, label, inner, { attrs = '', tag = 'div', cls = '', foot = '' } = {}) =>
  `<${tag} class="co ${cls}" data-anchor="${anchor}" ${attrs}><small>${label}</small><div class="r">${inner}</div>${foot}</${tag}>`;
export const options = (key, value, list, label) =>
  `<select data-set="${key}" aria-label="${label}">${list.some(o => o.value === value) ? '' : '<option disabled selected>—</option>'}`
  + list.map(o => `<option value="${val(o.value)}"${o.value === value ? ' selected' : ''}>${esc(o.label)}</option>`).join('') + '</select>';
export const choiceCard = (anchor, label, key, value, list, name = label) =>
  card(anchor, label, `<b>${esc(list.find(o => o.value === value)?.label ?? 'Custom')}</b><i class="ch">›</i>${options(key, value, list, name)}`, { cls: 'choice' });
export const toggleCard = (anchor, label, key, on, { name = label, text = ['Off', 'On'], mute = false } = {}) =>
  card(anchor, label, `<b>${esc(text[+on])}</b><span class="sw"></span>`, { tag: 'button', cls: mute ? (on ? 'muted' : 'on') : (on ? 'on' : ''), attrs: `data-set="${key}" data-value="${val(!on)}" aria-label="${name}" aria-pressed="${on}"` });
export const sliderCard = (anchor, label, key, value, min, max, unit, name = label, lead = '') =>
  card(anchor, label, `${lead}<input type="range" class="thin" data-set="${key}" min="${min}" max="${max}" value="${value}" style="--p:${(value - min) / (max - min) * 100}%" aria-label="${name}">`
    + `<b data-show="${key}" data-unit="${unit}" style="min-width:34px;text-align:right">${value}${unit}</b>`);
export const batteryCard = (anchor, label, pct, note) =>
  card(anchor, label, `<b>${pct == null ? '—' : pct + '%'}</b>${note ? `<em>${esc(note)}</em>` : ''}<span class="bat"><i style="width:${pct ?? 0}%"></i></span>`);
export const awayCard = (anchor, label, state, hint) =>
  card(anchor, label, `<b>${esc(state)}</b><button class="mini" data-retry title="Retry" aria-label="Retry">⟳</button>`, { cls: 'warn', foot: `<em>${esc(hint)}</em>` });
export const moreCard = () => `<button class="co" data-all><small>More</small><div class="r"><b>All settings</b><i class="ch">›</i></div></button>`;

export const line = (label, control, sub = '') => `<div class="pline"><span>${label}${sub ? `<small>${sub}</small>` : ''}</span>${control}</div>`;
export const sw = (attrs, on, label) => `<button class="${on ? 'on' : ''}" ${attrs} aria-label="${label}" aria-pressed="${on}"><span class="sw"></span></button>`;
export const setSw = (key, on, label) => sw(`data-set="${key}" data-value="${val(!on)}"`, on, label);
export const range = (key, value, min, max, label, unit = '') => `<input type="range" class="thin" data-set="${key}" min="${min}" max="${max}" value="${value}" style="--p:${(value - min) / (max - min) * 100}%" aria-label="${label}"><b class="val" data-show="${key}" data-unit="${unit}">${value}${unit}</b>`;

const leadButton = c =>
  `<button class="mini ${c.value ? 'muted' : ''}" data-set="${c.key}" data-value="${val(!c.value)}" title="${esc(c.name)}" aria-label="${esc(c.name)}" aria-pressed="${c.value}">${esc(c.icons[+c.value])}</button>`;

// Each type's two placements. A type without one (no card for a row of bands, no row for a battery) is never sent there.
const RENDER = {
  toggle: {
    card: c => toggleCard(c.anchor, esc(c.label), c.key, c.value, { name: esc(c.name), text: c.text ?? undefined, mute: c.mute }),
    line: c => line(esc(c.label), setSw(c.key, c.value, esc(c.name))),
  },
  choice: {
    card: c => choiceCard(c.anchor, esc(c.label), c.key, c.value, c.options, esc(c.name)),
    line: c => line(esc(c.label), options(c.key, c.value, c.options, esc(c.name))),
  },
  range: {
    card: c => sliderCard(c.anchor, esc(c.label), c.key, c.value, c.min, c.max, c.unit, esc(c.name), c.lead ? leadButton(c.lead) : ''),
    line: c => line(esc(c.label), range(c.key, c.value, c.min, c.max, esc(c.name), c.unit)),
  },
  bands: {
    line: c => `<div class="bands ${c.enabled ? '' : 'off'}">${c.bands.map((b, i) => `<label><b data-show="${c.key}${i}" data-unit="">${b.value}</b><input type="range" data-set="${c.key}" data-band="${i}" min="${c.min}" max="${c.max}" value="${b.value}" ${c.enabled ? '' : 'disabled'} aria-label="${esc(b.label)} band">${esc(b.label)}</label>`).join('')}</div>`,
  },
  stages: {
    line: c => `<div class="stages">${c.stages.map((dpi, i) => `<label><input type="radio" name="${c.key}" data-set="${c.key}" data-value="${val({ active: i })}" ${i === c.active ? 'checked' : ''} aria-label="Make stage ${i + 1} active">`
      + `Stage ${i + 1}<span>${i === c.active ? 'active' : ''}</span><input class="num" type="number" data-set="${c.key}" data-stage="${i}" value="${dpi}" ${c.editable ? '' : 'disabled'} aria-label="DPI for stage ${i + 1}"> DPI</label>`).join('')}</div>`,
  },
  info: {
    card: c => card(c.anchor, esc(c.label), `<b>${c.swatch ? `<i class="sk" style="background:${esc(c.swatch)}"></i>` : ''}${esc(c.value)}</b>`, { attrs: c.source ? `title="${esc(c.source)}"` : '' }),
  },
  battery: { card: c => batteryCard(c.anchor, esc(c.label), c.value, c.note) },
  away: { card: c => awayCard(c.anchor, esc(c.label), c.value, c.hint) },
};

export const controlCard = c => RENDER[c.type].card(c);

const sectionHTML = s => `<div class="plabel">${esc(s.title)}</div>` + s.controls.map(c => RENDER[c.type].line(c)).join('')
  + (s.note ? `<div class="pnote">${esc(s.note)}</div>` : '');

export const sectionsHTML = (sections, footer) => sections.map(sectionHTML).join('') + (footer ? `<div class="about">${esc(footer)}</div>` : '');
