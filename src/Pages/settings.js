'use strict';
const main = document.getElementById('main');
const dialog = document.getElementById('dialog');

const THEMES = {
  //          frame      frame 2    toolbar    fields     text       accent
  Harbor:    ['#161D2B', '#25304A', '#222C3F', '#2E3A52', '#E8ECF4', '#FF9466'],
  Midnight:  ['#000000', '#10131C', '#101014', '#1E1E25', '#F2F2F5', '#6EA8FF'],
  Ember:     ['#1C1210', '#4A1B12', '#2A1B18', '#3D2924', '#F6E9E4', '#FF5A36'],
  Forest:    ['#12201A', '#23483A', '#1B2E25', '#284335', '#E6F1EA', '#7FD69A'],
  Ocean:     ['#0B2530', '#0F4457', '#123442', '#1C4859', '#E3F3F7', '#3FD0E0'],
  Grape:     ['#1E1530', '#43276F', '#2A1F42', '#3A2D59', '#EFE9FB', '#C08CFF'],
  Dusk:      ['#3A1D3F', '#A8483F', '#4A2748', '#5F355A', '#FFEDE1', '#FFB347'],
  Terminal:  ['#050805', '#0C2210', '#0C120C', '#162316', '#B6F7B0', '#3CFF5A'],
  Paper:     ['#E4E2DC', '#D0CCC0', '#FAF9F6', '#ECEAE4', '#26241F', '#2F5DDE'],
  Mint:      ['#C9EBDD', '#A9DCE4', '#F1FBF7', '#DDF3EA', '#14342A', '#0B8F6A'],
  Arctic:    ['#D6E4F2', '#B4CDE8', '#F5F9FD', '#E3ECF6', '#17283B', '#1B6FD0'],
  Bubblegum: ['#FFD3E4', '#FFAFD6', '#FFF0F6', '#FFE0EC', '#4A1F35', '#E0317F'],
};
const TOOLS = {
  back: 'Back', forward: 'Forward', reload: 'Reload', home: 'Home', address: 'Address', engine: 'Search engine', bookmark: 'Bookmark this page',
  history: 'History', downloads: 'Downloads', private: 'New private tab', settings: 'Settings', menu: 'Menu',
};

// ---------------------------------------------------------------- controls

const row = (label, help, ...controls) => h('div', { class: 'row' }, h('div', {}, label, help && h('small', {}, help)), h('div', { class: 'controls' }, controls));

function toggle(path, label, help, redraw) {
  return row(label, help, h('input', { type: 'checkbox', class: 'switch', role: 'switch', 'aria-label': label, checked: get(path), onchange: e => { set(path, e.target.checked); redraw && draw(); } }));
}

function slider(path, label, min, max, step, show = v => v, help) {
  const out = h('output', {}, show(get(path)));
  let waiting = false;
  const input = h('input', { type: 'range', min: String(min), max: String(max), step: String(step), 'aria-label': label, value: get(path), oninput: () => {
    out.textContent = show(+input.value);
    if (waiting) return;
    waiting = true; // at most one update per frame while dragging
    requestAnimationFrame(() => { waiting = false; set(path, +input.value); });
  } });
  return row(label, help, input, out);
}
const px = v => v + ' px', pct = v => Math.round(v * 100) + '%';

function pick(path, label, options, help, redraw) {
  const box = h('div', { class: 'pick', role: 'group', 'aria-label': label });
  const fill = () => box.replaceChildren(...Object.entries(options).map(([v, name]) =>
    h('button', { 'aria-pressed': String(get(path) === v), onclick: () => { set(path, v); fill(); redraw && draw(); } }, name)));
  fill();
  return row(label, help, box);
}

function color(path, label, help) {
  const swatch = h('input', { type: 'color', value: get(path), 'aria-label': label, oninput: () => { hex.value = swatch.value.toUpperCase(); hex.classList.remove('bad'); change(swatch.value); } });
  const hex = h('input', { type: 'text', class: 'hex', value: get(path).toUpperCase(), maxlength: '7', spellcheck: 'false', 'aria-label': label + ' as a code', oninput: () => {
    const ok = /^#[\da-f]{6}$/i.test(hex.value);
    hex.classList.toggle('bad', !ok);
    if (ok) { swatch.value = hex.value; change(hex.value); }
  } });
  const change = v => {
    set(path, v.toUpperCase());
    if (path.startsWith('colors.') && get('colors.theme') !== 'Custom') { set('colors.theme', 'Custom'); document.querySelectorAll('.theme').forEach(t => t.setAttribute('aria-pressed', 'false')); }
  };
  return row(label, help, hex, swatch);
}

function text(path, label, help, placeholder = '') {
  return row(label, help, h('input', { type: 'text', value: get(path), placeholder, spellcheck: 'false', 'aria-label': label, oninput: e => set(path, e.target.value) }));
}

function code(path, label, help, placeholder) {
  let timer;
  const area = h('textarea', { spellcheck: 'false', placeholder, 'aria-label': label, oninput: () => { clearTimeout(timer); timer = setTimeout(() => set(path, area.value), 350); } });
  area.value = get(path);
  return h('div', { class: 'row tall' }, h('div', {}, label, h('small', {}, help)), area);
}

/** Lets the rows of a list be dragged, or moved with Alt+Up and Alt+Down. */
function sortable(list, items, save) {
  let from = -1;
  [...list.children].forEach((el, i) => {
    const move = to => { if (to < 0 || to >= items.length || to === i) return; const copy = [...items]; copy.splice(to, 0, ...copy.splice(i, 1)); save(copy); };
    el.draggable = true;
    el.addEventListener('dragstart', e => { from = i; el.classList.add('held'); e.dataTransfer.effectAllowed = 'move'; });
    el.addEventListener('dragend', () => { from = -1; el.classList.remove('held'); });
    el.addEventListener('dragover', e => { if (from >= 0) { e.preventDefault(); el.classList.add('over'); } });
    el.addEventListener('dragleave', () => el.classList.remove('over'));
    el.addEventListener('drop', e => {
      e.preventDefault();
      if (from < 0 || from === i) return el.classList.remove('over');
      const copy = [...items], [held] = copy.splice(from, 1);
      copy.splice(from < i ? i - 1 : i, 0, held);
      save(copy);
    });
    el.addEventListener('keydown', e => { if (e.altKey && (e.key === 'ArrowUp' || e.key === 'ArrowDown')) { e.preventDefault(); e.stopPropagation(); move(i + (e.key === 'ArrowUp' ? -1 : 1)); } });
  });
  return list;
}
const grip = () => h('span', { class: 'grip', tabindex: '0', role: 'button', title: 'Drag to reorder, or press Alt+Up / Alt+Down', 'aria-label': 'Reorder' }, '⋮⋮');

function ask(title, body, action, run) {
  dialog.replaceChildren(h('form', { method: 'dialog', onsubmit: e => { if (run() === false) e.preventDefault(); } },
    h('h2', {}, title), body, h('div', { class: 'ends' }, h('button', { type: 'button', class: 'btn', onclick: () => dialog.close() }, 'Cancel'), h('button', { class: 'btn main' }, action))));
  dialog.showModal();
}

// ---------------------------------------------------------------- sections

const SECTIONS = {
  look: ['Look', () => {
    const now = get('colors.theme');
    return [
      h('h1', {}, 'Look'), h('p', { class: 'lead' }, 'Start from a theme, then change any color. The whole browser updates as you go.'),
      h('div', { class: 'minis' }, Object.entries(THEMES).map(([name, [frame, frame2, toolbar, field, ink, accent]]) =>
        h('button', { class: 'mini theme', 'aria-pressed': String(now === name), onclick: () => { set('colors', { theme: name, frame, frame2, gradient: get('colors.gradient'), toolbar, field, text: ink, accent }); draw(); } },
          h('div', { class: 'win', style: { background: get('colors.gradient') ? `linear-gradient(135deg, ${frame}, ${frame2})` : frame } },
            h('div', { class: 'tabs' }, h('i', { style: { background: toolbar } }), h('i', { style: { background: ink, opacity: .18 } })),
            h('div', { class: 'bar', style: { background: toolbar } }, h('i', { style: { background: field } }), h('i', { style: { background: accent } })),
            h('i', { style: { background: ink, opacity: .1 } })), name))),
      h('h2', {}, 'Colors'),
      color('colors.accent', 'Accent', 'Buttons, highlights and the bar\'s cursor'),
      color('colors.frame', 'Window frame', 'Behind the tabs and around the page'),
      toggle('colors.gradient', 'Blend the frame into a second color', null, true),
      get('colors.gradient') && color('colors.frame2', 'Second frame color'),
      color('colors.toolbar', 'Toolbar and active tab'),
      color('colors.field', 'Address box and fields'),
      color('colors.text', 'Text', 'VEL switches to black or white wherever this would be unreadable'),
      h('h2', {}, 'Shape and type'),
      row('Font', null, h('select', { 'aria-label': 'Font', onchange: e => set('font', e.target.value) },
        [...new Set([get('font'), ...state.fonts])].map(f => h('option', { value: f, selected: f === get('font') }, f)))),
      slider('uiScale', 'Size of tabs and toolbar', .8, 1.5, .05, pct),
      slider('radius', 'Corner roundness', 0, 18, 1, px),
      slider('gap', 'Space around the page', 2, 24, 1, px),
      toggle('animations', 'Animate the search bar'),
    ];
  }],

  layout: ['Layout', () => {
    const tools = get('toolbar');
    return [
      h('h1', {}, 'Layout'), h('p', { class: 'lead' }, 'Move the tabs to any side and build the toolbar you want.'),
      h('div', { class: 'minis' }, Object.entries({ top: 'Tabs on top', left: 'Tabs on the left', right: 'Tabs on the right', bottom: 'Tabs at the bottom' }).map(([pos, name]) =>
        h('button', { class: 'mini place', 'aria-pressed': String(get('tabPosition') === pos), onclick: () => { set('tabPosition', pos); draw(); } },
          h('div', { class: 'win ' + pos }, pos === 'top' || pos === 'left' ? [h('i', { class: 't' }), h('i')] : [h('i'), h('i', { class: 't' })]), name))),
      get('tabPosition') === 'left' || get('tabPosition') === 'right'
        ? slider('sidebarWidth', 'Tab column width', 60, 420, 5, px, 'Below about 85 px only the icons show')
        : slider('tabWidth', 'Widest a tab can be', 90, 360, 5, px),
      pick('toolbarPosition', 'Toolbar', { top: 'Top', bottom: 'Bottom', hidden: 'Hidden' }, `Hidden still leaves you ${keyOf('openBar') || 'the search bar'} to go places and ${keyOf('settings') || 'this page'} for settings`),
      pick('addressAlign', 'Address text', { left: 'Left', center: 'Centered' }),
      toggle('showBookmarksBar', 'Show the bookmarks bar'),
      h('h2', {}, 'Toolbar buttons'), h('p', { class: 'lead' }, 'Drag to reorder. Switch off what you don\'t use.'),
      sortable(h('div', { class: 'list' }, tools.map((t, i) => h('div', { class: 'item' }, grip(), h('span', { class: 'grow' }, TOOLS[t.id]),
        h('input', { type: 'checkbox', class: 'switch', role: 'switch', 'aria-label': TOOLS[t.id], checked: t.on, onchange: e => set('toolbar', tools.map((x, j) => j === i ? { ...x, on: e.target.checked } : x)) })))),
        tools, list => { set('toolbar', list); draw(); }),
    ];
  }],

  search: ['Search engines', () => {
    const engines = get('engines');
    return [
      h('h1', {}, 'Search engines'),
      h('p', { class: 'lead' }, `Pick the one VEL uses. You can also switch with ${keyOf('nextEngine') || 'the toolbar button'}, from the toolbar, or by pressing Tab in the search bar. Typing a keyword first, like “yt cats”, searches there just once.`),
      sortable(h('div', { class: 'list' }, engines.map(e => h('div', { class: 'item' }, grip(),
        h('input', { type: 'radio', name: 'engine', checked: e.id === get('engine'), 'aria-label': 'Use ' + e.name, onchange: () => set('engine', e.id) }),
        h('div', { class: 'grow' }, h('div', {}, e.name), h('small', {}, (e.keyword ? `Keyword ${e.keyword}  ·  ` : '') + hostOf(e.url.replace('%s', 'x')))),
        h('label', { class: 'controls' }, h('small', {}, 'In bar'), h('input', { type: 'checkbox', class: 'switch', role: 'switch', checked: e.inBar, onchange: x => set('engines', get('engines').map(y => y.id === e.id ? { ...y, inBar: x.target.checked } : y)) })),
        h('button', { class: 'btn small', onclick: () => editEngine(e) }, 'Edit')))),
        engines, list => { set('engines', list); draw(); }),
      h('div', { class: 'tools' }, h('button', { class: 'btn main', onclick: () => editEngine() }, 'Add a search engine'),
        state.defaults.engines.some(d => !engines.some(e => e.id === d.id)) && h('button', { class: 'btn', onclick: () => { set('engines', [...engines, ...state.defaults.engines.filter(d => !engines.some(e => e.id === d.id))]); draw(); } }, 'Bring back removed ones')),
      h('h2', {}, 'Suggestions'),
      toggle('onlineSuggestions', 'Show live suggestions while typing', 'Sends what you type to the chosen search engine as you type it. Off, only your own tabs, bookmarks and history are suggested. Never used in private tabs. Works with ' + engines.filter(e => e.suggest).map(e => e.name).join(', ') + '.'),
    ];
  }],

  bar: ['Search bar', () => [
    h('h1', {}, 'Search bar'), h('p', { class: 'lead' }, `The bar that opens with ${keyOf('openBar') || 'a click on the address'}. Type a search or an address and press Enter.`),
    h('div', { class: 'tools' }, h('button', { class: 'btn main', onclick: () => post({ type: 'openBar' }) }, 'Try it')),
    pick('bar.position', 'Where it appears', { center: 'Middle', top: 'Top' }),
    pick('bar.openIn', 'Open results in', { current: 'This tab', new: 'A new tab' }, 'Alt+Enter does the opposite'),
    slider('bar.width', 'Width', 420, 1100, 10, px),
    slider('bar.textSize', 'Text size', 13, 30, 1, px),
    slider('bar.radius', 'Corner roundness', 0, 28, 1, px),
    slider('bar.dim', 'Darken the page behind it', 0, 85, 5, v => v + '%'),
    slider('bar.maxResults', 'Number of results', 1, 12, 1),
    toggle('bar.showEngines', 'Show search engine buttons'),
    toggle('bar.prefillAddress', 'Start with the current address', 'It is selected, so typing replaces it'),
  ]],

  newtab: ['New tab page', () => {
    const kind = get('newTab.background');
    return [
      h('h1', {}, 'New tab page'),
      h('div', { class: 'tools' }, h('button', { class: 'btn main', onclick: () => post({ type: 'go', text: 'vel://newtab/', newTab: true }) }, 'Open a new tab')),
      h('h2', {}, 'Background'),
      pick('newTab.background', 'Fill with', { theme: 'Theme', color: 'Color', gradient: 'Blend', image: 'Picture' }, null, true),
      (kind === 'color' || kind === 'gradient') && color('newTab.color1', 'Color'),
      kind === 'gradient' && color('newTab.color2', 'Second color'),
      kind === 'gradient' && slider('newTab.angle', 'Direction', 0, 360, 5, v => v + '°'),
      kind === 'image' && row('Picture', state.hasImage ? 'VEL keeps its own copy' : 'None chosen yet', h('button', { class: 'btn', onclick: () => post({ type: 'pickImage' }) }, state.hasImage ? 'Change picture' : 'Choose a picture')),
      kind === 'image' && slider('newTab.shade', 'Darken', 0, 90, 5, v => v + '%'),
      kind === 'image' && slider('newTab.blur', 'Blur', 0, 40, 1, px),
      h('h2', {}, 'What\'s on it'),
      pick('newTab.align', 'Line things up', { left: 'Left', center: 'Center' }),
      toggle('newTab.clock', 'Clock', null, true),
      get('newTab.clock') && slider('newTab.clockSize', 'Clock size', 48, 220, 4, px),
      get('newTab.clock') && toggle('newTab.clock24', '24-hour time'),
      get('newTab.clock') && toggle('newTab.seconds', 'Show seconds'),
      toggle('newTab.greeting', 'Greeting', null, true),
      get('newTab.greeting') && text('newTab.name', 'Your name', 'Added to the greeting. Stays on this PC.'),
      toggle('newTab.search', 'Search box'),
      toggle('newTab.showTiles', 'Site shortcuts', 'Add and edit them on the page itself: right-click one to change it'),
      code('newTab.css', 'Your own CSS', 'For anything the options above can\'t do. Try #clock, #hello, #search and .tile.', '#clock { font-weight: 800; }'),
    ];
  }],

  sites: ['Websites', () => [
    h('h1', {}, 'Websites'),
    h('h2', {}, 'Opening VEL'),
    pick('startup', 'Start with', { newtab: 'New tab', restore: 'Last tabs', home: 'Home page' }),
    text('homepage', 'Home page', 'Used by the Home button', 'example.com'),
    toggle('switchToNewTabs', 'Jump to links that open in a new tab', 'Off, they open in the background'),
    h('h2', {}, 'How sites look'),
    pick('pageTheme', 'Ask sites for', { auto: 'Match Windows', light: 'Light', dark: 'Dark' }),
    toggle('forceDark', 'Darken sites that have no dark mode', 'A few sites may look odd. Reload open pages to see it everywhere.'),
    slider('zoom', 'Zoom', .5, 2.5, .05, pct),
    code('siteCss', 'Your own CSS for every site', 'Added to each website you open. An error here can break pages; clear the box to undo it.', 'body { font-family: Georgia !important; }'),
    h('h2', {}, 'Privacy'),
    pick('tracking', 'Block trackers', { none: 'Off', basic: 'Basic', balanced: 'Balanced', strict: 'Strict' }, 'Strict can break some sites'),
    toggle('keepHistory', 'Remember the pages I visit'),
    toggle('savePasswords', 'Offer to save passwords'),
    toggle('autofill', 'Fill in names and addresses on forms'),
  ]],

  keys: ['Shortcuts', () => [
    h('h1', {}, 'Shortcuts'), h('p', { class: 'lead' }, 'Click a shortcut, then press the new keys. They need Ctrl, Alt or an F-key. Esc cancels.'),
    h('div', { class: 'list' }, state.commands.map(c => {
      const changed = c.id in get('shortcuts');
      return h('div', { class: 'item' }, h('span', { class: 'grow' }, c.name),
        changed && h('button', { class: 'btn quiet small', onclick: () => { const { [c.id]: _, ...rest } = get('shortcuts'); saveKeys(rest); } }, 'Undo'),
        keyOf(c.id) && h('button', { class: 'btn quiet small', onclick: () => saveKeys({ ...get('shortcuts'), [c.id]: '' }) }, 'Remove'),
        h('button', { class: 'btn small key', 'aria-label': `${c.name}: ${keyOf(c.id) || 'none'}`, onclick: e => record(c, e.currentTarget) }, keyOf(c.id) || 'None'));
    })),
    h('p', { class: 'note' }, 'Always there: Ctrl+1 to Ctrl+9 for tabs, Ctrl+F to find, Ctrl+P to print, Ctrl with + or − to zoom, F5 to reload, F12 for developer tools.'),
    Object.keys(get('shortcuts')).length > 0 && h('div', { class: 'tools' }, h('button', { class: 'btn', onclick: () => saveKeys({}) }, 'Reset all shortcuts')),
  ]],

  bookmarks: ['Bookmarks', () => {
    const items = state.bookmarks;
    const save = list => { state.bookmarks = list; post({ type: 'bookmarks', items: list }); draw(); };
    const edit = b => {
      const name = h('input', { type: 'text', value: b?.title ?? '' }), url = h('input', { type: 'text', value: b?.url ?? '', placeholder: 'example.com', spellcheck: 'false' });
      ask(b ? 'Edit bookmark' : 'Add a bookmark', h('div', {}, h('label', {}, 'Name', name), h('label', {}, 'Address', url)), 'Save bookmark', () => {
        const to = asAddress(url.value);
        if (!to) { url.classList.add('bad'); url.focus(); return false; }
        const next = { title: name.value.trim() || hostOf(to), url: to };
        save(b ? items.map(x => x === b ? next : x) : [...items, next]);
      });
    };
    return [
      h('h1', {}, 'Bookmarks'),
      h('div', { class: 'tools' }, h('button', { class: 'btn main', onclick: () => edit() }, 'Add a bookmark')),
      items.length === 0 ? h('p', { class: 'empty' }, `No bookmarks yet. Press ${keyOf('bookmark') || 'the star'} on a page to keep it here.`)
        : sortable(h('div', { class: 'list' }, items.map(b => h('div', { class: 'item' }, grip(), siteIcon(b.url, b.title),
          h('div', { class: 'grow' }, h('a', { href: b.url, draggable: 'false' }, b.title || b.url), h('small', {}, hostOf(b.url))),
          h('button', { class: 'btn small', onclick: () => edit(b) }, 'Edit'), h('button', { class: 'btn quiet small', onclick: () => save(items.filter(x => x !== b)) }, 'Remove')))), items, save),
    ];
  }],

  history: ['History', () => {
    const list = h('div', { id: 'pages' });
    const find = h('input', { type: 'search', placeholder: 'Search your history', 'aria-label': 'Search your history', oninput: () => post({ type: 'history', words: find.value }) });
    post({ type: 'history', words: '' });
    return [
      h('h1', {}, 'History'), h('div', { class: 'tools' }, find, h('button', { class: 'btn', onclick: clearData }, 'Clear browsing data…')),
      !get('keepHistory') && h('p', { class: 'note' }, 'VEL isn\'t remembering new pages. You can turn that back on under Websites.'), list,
    ];
  }],

  backup: ['Backup and reset', () => [
    h('h1', {}, 'Backup and reset'),
    row('Save your settings to a file', 'Theme, layout, search engines, shortcuts and new tab page. Not bookmarks or history.', h('button', { class: 'btn', onclick: () => post({ type: 'export' }) }, 'Save to file')),
    row('Load settings from a file', 'Replaces your current settings', h('button', { class: 'btn', onclick: () => post({ type: 'import' }) }, 'Load file')),
    row('Put every setting back', 'Bookmarks and history stay', h('button', { class: 'btn', onclick: () => ask('Put every setting back?', h('p', {}, 'Your theme, layout, search engines and shortcuts go back to how VEL came. This can\'t be undone.'), 'Reset settings', () => post({ type: 'reset' })) }, 'Reset settings')),
    h('p', { class: 'note' }, 'Everything VEL saves is in ' + state.folder),
  ]],
};

// ---------------------------------------------------------------- section helpers

const keyOf = id => get('shortcuts')[id] ?? state.commands.find(c => c.id === id).key;
const saveKeys = keys => { set('shortcuts', keys); draw(); };

let recording = null;
function record(command, button) {
  if (recording) draw();
  recording = command;
  document.querySelector(`[aria-label="${button.getAttribute('aria-label')}"]`)?.classList.add('waiting');
  document.querySelector('.key.waiting').textContent = 'Press keys…';
  post({ type: 'record' });
}
on('recorded', ({ key }) => {
  const command = recording;
  recording = null;
  if (!command) return;
  if (!key) return draw();
  const next = { ...get('shortcuts'), [command.id]: key };
  // The same keys can't do two things: whichever had them before gives them up.
  for (const c of state.commands) if (c.id !== command.id && keyOf(c.id) === key) next[c.id] = '';
  if (command.key === key) delete next[command.id];
  saveKeys(next);
});

function editEngine(e) {
  const engines = get('engines');
  const name = h('input', { type: 'text', value: e?.name ?? '' });
  const url = h('input', { type: 'text', value: e?.url ?? '', placeholder: 'https://example.com/search?q=%s', spellcheck: 'false' });
  const word = h('input', { type: 'text', value: e?.keyword ?? '', placeholder: 'ex', spellcheck: 'false' });
  const problem = h('p', { class: 'note', hidden: true });
  const fail = (input, why) => { input.classList.add('bad'); input.focus(); problem.textContent = why; problem.hidden = false; return false; };
  ask(e ? 'Edit ' + e.name : 'Add a search engine', h('div', {},
    h('label', {}, 'Name', name), h('label', {}, 'Search address, with %s where the words go', url), h('label', {}, 'Keyword (optional)', word), problem,
    e && engines.length > 1 && h('button', { type: 'button', class: 'btn quiet small', onclick: () => { dialog.close(); removeEngine(e); } }, 'Remove this search engine')),
  'Save search engine', () => {
    [name, url, word].forEach(i => i.classList.remove('bad'));
    if (!name.value.trim()) return fail(name, 'Give it a name.');
    const address = asAddress(url.value);
    if (!address || !/^https?:/i.test(address) || !url.value.includes('%s')) return fail(url, 'The address needs %s in it. Search for something on the site, copy the address, and swap your words for %s.');
    const key = word.value.trim().toLowerCase();
    if (/\s/.test(key)) return fail(word, 'A keyword is one word, without spaces.');
    const taken = key && engines.find(x => x.id !== e?.id && x.keyword.toLowerCase() === key);
    if (taken) return fail(word, `${taken.name} already uses that keyword.`);
    const full = /^https?:\/\//i.test(url.value.trim()) ? url.value.trim() : 'https://' + url.value.trim();
    const next = { ...(e ?? { id: 'own-' + Date.now().toString(36), inBar: true, suggest: '' }), name: name.value.trim(), url: full, keyword: key };
    set('engines', e ? engines.map(x => x.id === e.id ? next : x) : [...engines, next]);
    draw();
  });
}
function removeEngine(e) {
  const rest = get('engines').filter(x => x.id !== e.id);
  if (get('engine') === e.id) set('engine', rest[0].id);
  set('engines', rest);
  draw();
}

function clearData() {
  const box = (label, checked) => { const input = h('input', { type: 'checkbox', class: 'switch', checked }); return [input, h('label', { style: { display: 'flex', 'align-items': 'center', gap: '12px' } }, input, label)]; };
  const [visited, a] = box('Pages visited and download list', true), [cookies, b] = box('Cookies and site data (signs you out of sites)', false), [cache, c] = box('Stored images and files', true);
  ask('Clear browsing data', h('div', {}, a, b, c, h('p', { class: 'note' }, 'This can\'t be undone.')), 'Clear data', () => post({ type: 'clear', visited: visited.checked, cookies: cookies.checked, cache: cache.checked }));
}
on('cleared', () => { if (here() === 'history') draw(); });

on('history', ({ items }) => {
  const list = document.getElementById('pages');
  if (!list) return;
  let day = '';
  list.replaceChildren(...items.flatMap(x => {
    const when = new Date(x.last), title = when.toLocaleDateString(undefined, { weekday: 'long', day: 'numeric', month: 'long' });
    const line = h('div', { class: 'item' }, h('time', {}, when.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })), siteIcon(x.url, x.title),
      h('div', { class: 'grow' }, h('a', { href: x.url }, x.title || x.url), h('small', {}, hostOf(x.url))),
      h('button', { class: 'btn quiet small', onclick: () => { post({ type: 'forget', url: x.url }); line.remove(); } }, 'Remove'));
    const head = title !== day && h('div', { class: 'day' }, day = title);
    return head ? [head, line] : [line];
  }));
  if (!items.length) list.replaceChildren(h('p', { class: 'empty' }, 'Nothing here.'));
});

// ---------------------------------------------------------------- drawing

const here = () => SECTIONS[location.hash.slice(1)] ? location.hash.slice(1) : 'look';

function draw() {
  if (recording) { recording = null; post({ type: 'stopRecord' }); }
  const at = here(), scroll = scrollY;
  document.getElementById('nav').replaceChildren(
    h('div', { class: 'brand' }, h('img', { src: '/vel.png', alt: '' }), 'VEL'),
    ...Object.entries(SECTIONS).map(([id, [name]]) => h('a', { href: '#' + id, 'aria-current': id === at ? 'page' : null }, name)));
  main.replaceChildren(...SECTIONS[at][1]().flat().filter(Boolean));
  document.title = SECTIONS[at][0];
  scrollTo(0, scroll);
}
addEventListener('hashchange', () => { draw(); scrollTo(0, 0); });
on('state', () => { if (!dialog.open) draw(); });
draw();
