'use strict';
// Shared by VEL's own pages: talking to the browser, theme colors, building elements.

let state = JSON.parse(document.getElementById('state').textContent);

const post = message => window.chrome.webview.postMessage(message);
const listeners = {};
const on = (type, run) => { listeners[type] = run; };
window.chrome.webview.addEventListener('message', e => {
  if (e.data.type === 'state') { state = { ...state, ...e.data.state }; paint(); }
  listeners[e.data.type]?.(e.data);
});

/** Change one setting, here and in the browser, e.g. set('bar.width', 700). */
function set(path, value) {
  const parts = path.split('.');
  const last = parts.pop();
  parts.reduce((o, k) => o[k], state.settings)[last] = value;
  post({ type: 'set', path, value });
  paint();
}
const get = path => path.split('.').reduce((o, k) => o?.[k], state.settings);

/** h('a', { class: 'x', onclick }, 'text', child) */
function h(tag, props = {}, ...children) {
  const el = document.createElement(tag);
  for (const [k, v] of Object.entries(props)) {
    if (v == null || v === false) continue;
    if (k.startsWith('on')) el.addEventListener(k.slice(2), v);
    else if (k === 'style') for (const [p, x] of Object.entries(v)) el.style.setProperty(p, x);
    else if (k in el && typeof v !== 'string') el[k] = v;
    else el.setAttribute(k, v);
  }
  el.append(...children.flat().filter(c => c != null && c !== false));
  if (props.value != null) el.value = props.value;
  return el;
}

// ---- colors (the same readability rule the window uses) ----
const rgb = hex => { const m = /^#?([\da-f]{6})$/i.exec(hex ?? ''); const n = m ? parseInt(m[1], 16) : 0x161d2b; return [n >> 16, n >> 8 & 255, n & 255]; };
const light = hex => { const [r, g, b] = rgb(hex).map(v => { v /= 255; return v <= .03928 ? v / 12.92 : ((v + .055) / 1.055) ** 2.4; }); return .2126 * r + .7152 * g + .0722 * b; };
const contrast = (a, b) => { const x = light(a), y = light(b); return (Math.max(x, y) + .05) / (Math.min(x, y) + .05); };
const readable = (text, back) => contrast(text, back) >= 3 ? text : contrast('#ffffff', back) > contrast('#000000', back) ? '#ffffff' : '#141416';
const fade = (hex, a) => `rgb(${rgb(hex).join(' ')} / ${a})`;

function paint() {
  const s = state.settings, c = s.colors, css = document.documentElement.style;
  const back = document.body.dataset.on === 'frame' ? c.frame : c.toolbar;
  const text = readable(c.text, back);
  const values = {
    '--frame': c.frame, '--toolbar': c.toolbar, '--field': c.field, '--accent': c.accent,
    '--on-accent': readable('#ffffff', c.accent), '--text': text, '--field-text': readable(c.text, c.field),
    '--muted': fade(text, .66), '--line': fade(text, .15), '--hover': fade(text, .08),
    '--radius': s.radius + 'px', '--font': `"${s.font.replace(/["\\]/g, '')}"`,
  };
  for (const [k, v] of Object.entries(values)) css.setProperty(k, v);
  css.colorScheme = light(back) > .3 ? 'light' : 'dark';
}

const hostOf = url => { try { return new URL(url).host; } catch { return ''; } };
/** "youtube.com" becomes "https://youtube.com"; returns null if it can't be an address. */
function asAddress(text) {
  text = text.trim();
  if (!text || /\s/.test(text)) return null;
  if (!/^[a-z][a-z\d+.-]*:\/\//i.test(text)) text = (/^(localhost|\d+(\.\d+){3})([:/]|$)/i.test(text) ? 'http://' : 'https://') + text;
  try { const u = new URL(text); return ['http:', 'https:', 'file:', 'vel:'].includes(u.protocol) ? u.href : null; } catch { return null; }
}

/** A site's icon if VEL has seen it, otherwise its first letter. */
function siteIcon(url, title) {
  const box = h('span', { class: 'site-icon' }, (title || hostOf(url) || '?').trim()[0]?.toUpperCase() ?? '?');
  const host = hostOf(url);
  if (host) {
    const img = h('img', { src: '/icon/' + host, alt: '' });
    img.addEventListener('load', () => box.replaceChildren(img));
  }
  return box;
}

paint();
