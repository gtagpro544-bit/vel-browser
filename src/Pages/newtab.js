'use strict';
const $ = id => document.getElementById(id);
let editing = -1;

function draw() {
  const s = state.settings, n = s.newTab, body = document.body;
  const picture = n.background === 'image' && state.hasImage;

  const back = $('back').style;
  back.setProperty('--backdrop',
    picture ? `url("/background?${n.imageVersion}")`
    : n.background === 'color' ? n.color1
    : n.background === 'gradient' ? `linear-gradient(${n.angle}deg, ${n.color1}, ${n.color2})`
    : s.colors.gradient ? `linear-gradient(135deg, ${s.colors.frame}, ${s.colors.frame2})` : s.colors.frame);
  back.setProperty('--shade', picture ? n.shade / 100 : 0);
  back.filter = picture && n.blur ? `blur(${n.blur}px)` : '';
  back.inset = picture && n.blur ? `-${n.blur * 2}px` : '0'; // hide the soft edge a blur leaves

  body.classList.toggle('center', n.align === 'center');
  body.classList.toggle('pictured', picture);
  // Text has to stand out from the page's own color, not only from the theme's.
  const under = n.background === 'color' || n.background === 'gradient' ? n.color1 : s.colors.frame;
  if (!picture) {
    const text = readable(s.colors.text, under);
    body.style.setProperty('--text', text);
    body.style.setProperty('--muted', fade(text, .7));
    body.style.setProperty('--hover', fade(text, .1));
    body.style.setProperty('--line', fade(text, .25));
    body.style.color = text;
  } else body.removeAttribute('style');

  $('clock').hidden = !n.clock;
  $('clock').style.setProperty('--clock', n.clockSize + 'px');
  $('hello').hidden = !n.greeting;
  $('search').hidden = !n.search;
  const engine = s.engines.find(e => e.id === s.engine) ?? s.engines[0];
  $('engine').textContent = engine.name;
  $('q').placeholder = 'Search or type an address';
  $('own').textContent = n.css;

  $('tiles').hidden = !n.showTiles;
  $('tiles').replaceChildren(...n.tiles.map((t, i) =>
    h('a', { class: 'tile', href: t.url, title: t.url + '\nRight-click to edit', oncontextmenu: e => { e.preventDefault(); edit(i); } },
      siteIcon(t.url, t.title), h('span', {}, t.title || hostOf(t.url)))),
    h('button', { class: 'tile add', onclick: () => edit(-1) }, h('span', { class: 'site-icon' }, '+'), h('span', {}, 'Add')));
  tick();
}

function tick() {
  const n = state.settings.newTab, now = new Date(), hour = now.getHours();
  const two = v => String(v).padStart(2, '0');
  const time = `${n.clock24 ? two(hour) : hour % 12 || 12}:${two(now.getMinutes())}${n.seconds ? ':' + two(now.getSeconds()) : ''}`;
  const text = time + (n.clock24 ? '' : hour < 12 ? 'am' : 'pm');
  if ($('clock').dataset.text !== text) {
    $('clock').dataset.text = text;
    $('clock').replaceChildren(time, ...(n.clock24 ? [] : [h('small', {}, hour < 12 ? 'am' : 'pm')]));
  }
  const part = hour < 5 ? 'Good night' : hour < 12 ? 'Good morning' : hour < 18 ? 'Good afternoon' : 'Good evening';
  const hello = n.name.trim() ? `${part}, ${n.name.trim()}` : part;
  if ($('hello').textContent !== hello) $('hello').textContent = hello;
}

function edit(i) {
  editing = i;
  const t = state.settings.newTab.tiles[i];
  $('tileHead').textContent = t ? 'Edit shortcut' : 'Add a shortcut';
  $('tileName').value = t?.title ?? '';
  $('tileUrl').value = t?.url ?? '';
  $('tileUrl').classList.remove('bad');
  $('tileRemove').hidden = !t;
  $('dialog').showModal();
  (t ? $('tileName') : $('tileUrl')).focus();
}

$('tileForm').addEventListener('submit', e => {
  const url = asAddress($('tileUrl').value);
  if (!url) { e.preventDefault(); $('tileUrl').classList.add('bad'); $('tileUrl').focus(); return; }
  const tiles = [...state.settings.newTab.tiles];
  const tile = { title: $('tileName').value.trim() || hostOf(url).replace(/^www\./, ''), url };
  if (editing < 0) tiles.push(tile); else tiles[editing] = tile;
  set('newTab.tiles', tiles);
  draw();
});
$('tileCancel').addEventListener('click', () => $('dialog').close());
$('tileRemove').addEventListener('click', () => {
  set('newTab.tiles', state.settings.newTab.tiles.filter((_, i) => i !== editing));
  $('dialog').close();
  draw();
});

$('search').addEventListener('submit', e => { e.preventDefault(); if ($('q').value.trim()) post({ type: 'go', text: $('q').value, newTab: false }); });
$('engine').addEventListener('click', () => { post({ type: 'nextEngine' }); $('q').focus(); });
$('edit').addEventListener('click', () => post({ type: 'open', url: 'vel://settings/#newtab' }));

on('state', draw);
setInterval(tick, 1000);
draw();
