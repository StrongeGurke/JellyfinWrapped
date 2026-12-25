/* JellyfinWrapped web client: header button, story player, customizing and sharing. No external code. */
(function () {
  'use strict';
  if (window.__jellyfinWrapped) { return; }

  var LOCALE = /^en/i.test(navigator.language || '') ? navigator.language : 'en-GB';
  var ZONE = '';
  try { ZONE = Intl.DateTimeFormat().resolvedOptions().timeZone || ''; } catch (e) { /* the server uses its own */ }

  var me = null;          // what the server knows about the user
  var userId = null;
  var button = null;
  var note = null;
  var player = null;      // the open player
  var asked = { day: '', at: 0 };   // when the server was last asked about this user
  var ownAi = { provider: '', key: '', model: '' };   // only in memory
  var linkUsed = '';

  /* ---------- helpers ---------- */

  function api() { return window.ApiClient; }

  function signedIn() {
    var client = api();
    return !!(client && client.accessToken && client.accessToken() && client.getCurrentUserId && client.getCurrentUserId());
  }

  /** Jellyfin writes names with a capital first letter. */
  function camel(value) {
    if (Array.isArray(value)) { return value.map(camel); }
    if (value && typeof value === 'object') {
      var result = {};
      Object.keys(value).forEach(function (key) { result[key.charAt(0).toLowerCase() + key.slice(1)] = camel(value[key]); });
      return result;
    }
    return value;
  }

  function call(method, path, body, query) {
    var options = { type: method, url: api().getUrl('JellyfinWrapped/' + path, query || {}) };
    if (body) { options.data = JSON.stringify(body); options.contentType = 'application/json'; }
    if (method === 'GET' || /^Me\/Ai/.test(path) && method === 'POST') { options.dataType = 'json'; }
    return Promise.resolve(api().ajax(options)).then(camel);
  }

  function el(tag, className, text) {
    var node = document.createElement(tag);
    if (className) { node.className = className; }
    if (text !== undefined && text !== null) { node.textContent = text; }
    for (var i = 3; i < arguments.length; i++) { if (arguments[i]) { node.appendChild(arguments[i]); } }
    return node;
  }

  function press(className, text, onClick, label) {
    var node = el('button', className, text);
    node.type = 'button';
    if (label) { node.setAttribute('aria-label', label); node.title = label; }
    node.addEventListener('click', onClick);
    return node;
  }

  function svg(tag, attributes, parent) {
    var node = document.createElementNS('http://www.w3.org/2000/svg', tag);
    Object.keys(attributes || {}).forEach(function (name) { node.setAttribute(name, attributes[name]); });
    if (parent) { parent.appendChild(node); }
    return node;
  }

  var ICONS = {
    wrapped: 'M12 2l2.2 6.3L20.5 10.500l-6.300 2.200L12 19l-2.200-6.300L3.500 10.500l6.300-2.200zM19 15l1 2.800 2.800 1-2.800 1L19 22.600l-1-2.800-2.800-1 2.800-1zM5 1.500l.8 2.200 2.200.8-2.200.8L5 7.500l-.8-2.200L2 4.500l2.200-.8z',
    pause: 'M7 5h3.500v14H7zM13.500 5H17v14h-3.500z', play: 'M8 5v14l11-7z',
    look: 'M4 7h9.200a3 3 0 0 0 5.600 0H20V5h-1.200a3 3 0 0 0-5.600 0H4zM4 13h1.200a3 3 0 0 0 5.600 0H20v-2h-9.200a3 3 0 0 0-5.600 0H4zM4 19h9.200a3 3 0 0 0 5.600 0H20v-2h-1.200a3 3 0 0 0-5.600 0H4z',
    share: 'M12 3l5 5h-3.500v7h-3V8H7zM5 13h2v6h10v-6h2v8H5z', close: 'M6.400 5L5 6.400 10.600 12 5 17.600 6.400 19l5.600-5.600 5.600 5.600 1.400-1.400-5.600-5.600L19 6.400 17.600 5 12 10.600z',
    prev: 'M15 5l1.500 1.500L11 12l5.500 5.500L15 19l-7-7z', next: 'M9 5L7.500 6.500 13 12l-5.500 5.500L9 19l7-7z',
    up: 'M12 8l6 6-1.400 1.400L12 10.800l-4.600 4.600L6 14z', down: 'M12 16l-6-6 1.400-1.400L12 13.200l4.600-4.600L18 10z'
  };

  function icon(name) {
    var node = svg('svg', { viewBox: '0 0 24 24', 'aria-hidden': 'true' });
    svg('path', { d: ICONS[name] }, node);
    return node;
  }

  function iconButton(name, label, onClick) {
    var node = press('jw-icon', null, onClick, label);
    node.appendChild(icon(name));
    return node;
  }

  function number(value, digits) { return Number(value).toLocaleString(LOCALE, { maximumFractionDigits: digits || 0 }); }

  function plural(count, one, many) { return number(count) + ' ' + (count === 1 ? one : many || one + 's'); }

  function percent(part) { return part > 0 && part < 0.01 ? '<1%' : Math.round(part * 100) + '%'; }

  /** A length of time as a number and its unit. */
  function amount(seconds, unit) {
    if (unit === 'minutes') { var m = Math.round(seconds / 60); return { value: m, digits: 0, unit: m === 1 ? 'minute' : 'minutes' }; }
    if (unit === 'days' && seconds >= 86400) { return { value: seconds / 86400, digits: 1, unit: 'days' }; }
    if (seconds < 3600) { return amount(seconds, 'minutes'); }
    var digits = seconds < 36000 ? 1 : 0;
    var h = Number((seconds / 3600).toFixed(digits));
    return { value: h, digits: digits, unit: h === 1 ? 'hour' : 'hours' };
  }

  function time(seconds, unit) {
    var a = amount(seconds, unit);
    return number(a.value, a.digits) + ' ' + a.unit;
  }

  /** The server sends days without a time zone. Noon keeps them on the right day. */
  function date(value, options) {
    var day = new Date(value.length > 10 ? value : value + 'T12:00');
    return day.toLocaleDateString(LOCALE, options || { day: 'numeric', month: 'long' });
  }

  function hour(value) { return new Date(2026, 0, 1, value).toLocaleTimeString(LOCALE, { hour: 'numeric' }); }

  function image(id, type, height, cors) {
    var node = el('img');
    node.alt = '';
    node.decoding = 'async';
    if (cors) { node.crossOrigin = 'anonymous'; }
    node.src = api().getUrl('Items/' + id + '/Images/' + type, { maxHeight: height, quality: 90 });
    return node;
  }

  /** A poster, or the title on a colored card if there is no picture. */
  function poster(title, id, height) {
    var box = el('span', 'jw-poster');
    box.appendChild(el('span', 'jw-poster-text', title));
    if (id) {
      var picture = image(id, 'Primary', height || 480);
      picture.addEventListener('error', function () { picture.remove(); });
      picture.addEventListener('load', function () { box.classList.add('jw-loaded'); });
      box.appendChild(picture);
    }
    return box;
  }

  function still() { return window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches; }

  function countUp(node, value, digits) {
    if (still() || value < 3) { node.textContent = number(value, digits); return; }
    var start = null;
    function step(now) {
      start = start || now;
      var part = Math.min(1, (now - start) / 1500);
      node.textContent = number(value * (1 - Math.pow(1 - part, 4)), part === 1 ? digits : 0);
      if (part < 1 && node.isConnected) { window.requestAnimationFrame(step); }
    }
    node.textContent = '0';
    window.requestAnimationFrame(step);
  }

  function openItem(id) {
    close();
    var target = '/details?id=' + id + '&serverId=' + api().serverId();
    if (window.Emby && window.Emby.Page && window.Emby.Page.show) { window.Emby.Page.show(target); } else { window.location.hash = '#' + target; }
  }

  /** Text on an accent color. */
  function onColor(color) {
    var value = parseInt(color.slice(1), 16);
    return ((value >> 16) * 299 + ((value >> 8) & 255) * 587 + (value & 255) * 114) / 1000 > 140 ? '#0b0b12' : '#ffffff';
  }

  function fill(text) {
    var s = player.stats;
    var values = {
      name: (me && me.name) || 'you', year: s.label, period: s.label, hours: number(s.seconds / 3600),
      topSeries: s.topSeries[0] ? s.topSeries[0].title : 'your series', topMovie: s.topMovies[0] ? s.topMovies[0].title : 'your movies',
      topGenre: s.genres[0] ? s.genres[0].name : 'everything', persona: s.persona ? s.persona.title : ''
    };
    return text.replace(/\{(\w+)\}/g, function (all, key) { return Object.prototype.hasOwnProperty.call(values, key) ? values[key] : all; });
  }

  /* ---------- look ---------- */

  function dress(node, look, design) {
    var ai = look.theme === 'ai' ? design && design.theme : null;
    var theme = look.theme === 'ai' && !ai ? me ? me.standard.theme : 'aurora' : look.theme;
    node.classList.add('jw');
    node.setAttribute('data-theme', theme);
    node.setAttribute('data-font', (ai && ai.font) || look.font);
    ['--bg', '--bg2', '--ink', '--soft', '--a', '--b', '--on'].forEach(function (name) { node.style.removeProperty(name); });
    function paint(a, b, background, ink) {
      if (a) { node.style.setProperty('--a', a); node.style.setProperty('--on', onColor(a)); }
      if (b) { node.style.setProperty('--b', b); }
      if (background) {
        ink = ink || (onColor(background) === '#ffffff' ? '#ffffff' : '#12121a');
        node.style.setProperty('--bg', background);
        node.style.setProperty('--bg2', 'color-mix(in srgb, ' + background + ' 88%, ' + ink + ')');
        node.style.setProperty('--ink', ink);
        node.style.setProperty('--soft', 'color-mix(in srgb, ' + ink + ' 72%, ' + background + ')');
      }
    }
    if (ai) { paint(ai.accent, ai.accent2, ai.background, ai.text); } else if (look.theme === 'custom') { paint(look.accent || '#7c6cff', look.accent2 || '#4aa8ff', look.background || '#101020'); }
    return (ai && ai.effect) || look.effect;
  }

  function scene(node, effect, stats) {
    node.textContent = '';
    node.setAttribute('data-effect', effect);
    var count = { mesh: 4, stars: 70, bubbles: 16, rays: 1, grid: 1 }[effect] || 0;
    for (var i = 0; i < count; i++) {
      var bit = el('i');
      bit.style.setProperty('--x', (Math.random() * 100).toFixed(1) + '%');
      bit.style.setProperty('--y', (Math.random() * 100).toFixed(1) + '%');
      bit.style.setProperty('--s', (0.3 + Math.random()).toFixed(2));
      bit.style.setProperty('--d', (-Math.random() * 20).toFixed(1) + 's');
      node.appendChild(bit);
    }
    if (effect === 'posters' && stats) {
      var ids = stats.topSeries.concat(stats.topMovies).filter(function (t) { return t.id; });
      for (var p = 0; ids.length && p < 28; p++) { node.appendChild(poster('', ids[p % ids.length].id, 300)); }
    }
  }

  /* ---------- slides ---------- */

  function who() { return player.scope === 'server' ? 'Together you' : 'You'; }
  function whose() { return player.scope === 'server' ? 'Your server' : 'You'; }
  function my(text) { return player.scope === 'server' ? 'The server\u2019s ' + text : 'Your ' + text; }

  /** A ranking in the style the user likes. */
  function ranking(parent, items, detail) {
    var look = player.look;
    var style = items.length < 3 && look.listStyle === 'podium' ? 'list' : look.listStyle;
    items = items.slice(0, look.topCount);
    var most = items[0].seconds || 1;

    function entry(item, index, className) {
      var node = item.id ? press(className, null, function () { openItem(item.id); }) : el('div', className);
      node.style.setProperty('--i', index);
      node.title = item.title;
      return node;
    }

    function rows(list, from) {
      var box = el('div', 'jw-rows' + (list.length > 5 ? ' jw-rows--two' : '') + (from ? '' : ' jw-rows--top'));
      box.style.setProperty('--rows', Math.ceil(list.length / 2));
      list.forEach(function (item, i) {
        var row = entry(item, from + i, 'jw-row jw-in');
        row.appendChild(el('b', 'jw-rank', from + i + 1));
        row.appendChild(poster(item.title, item.id, 160));
        var words = el('span', 'jw-words', null, el('strong', null, item.title), el('small', null, detail(item)));
        var bar = el('span', 'jw-meter');
        bar.style.setProperty('--p', Math.max(2, 100 * item.seconds / most) + '%');
        words.appendChild(bar);
        row.appendChild(words);
        box.appendChild(row);
      });
      parent.appendChild(box);
    }

    if (style === 'list') { rows(items, 0); return; }
    var top = style === 'wall' ? items : items.slice(0, 3);
    var box = el('div', style === 'wall' ? 'jw-wall' : 'jw-podium');
    box.setAttribute('data-count', top.length);
    box.style.setProperty('--lines', Math.ceil(top.length / 5));
    top.forEach(function (item, i) {
      var card = entry(item, i, 'jw-card jw-in');
      card.appendChild(poster(item.title, item.id, 600));
      card.appendChild(el('b', 'jw-big-rank', i + 1));
      card.appendChild(el('strong', null, item.title));
      card.appendChild(el('small', null, detail(item)));
      box.appendChild(card);
    });
    parent.appendChild(box);
    if (style === 'podium' && items.length > 3) {
      parent.classList.add('jw-side');
      rows(items.slice(3), 3);
    }
  }

  function facts(parent, list) {
    var box = el('div', 'jw-facts');
    list.filter(Boolean).forEach(function (fact, i) {
      var card = el('div', 'jw-fact jw-in');
      card.style.setProperty('--i', i);
      if (fact.id) { card.appendChild(poster('', fact.id, 240)); }
      card.appendChild(el('div', null, null, el('strong', null, fact.value), el('span', null, fact.label), fact.text ? el('small', null, fact.text) : null));
      box.appendChild(card);
    });
    parent.appendChild(box);
  }

  /** One number per row, all in one color: only the first one stands out. */
  function bars(parent, list) {
    var most = list.reduce(function (a, b) { return Math.max(a, b.size); }, 0) || 1;
    var box = el('div', 'jw-bars');
    list.forEach(function (item, i) {
      var row = el('div', 'jw-bar-row jw-in');
      row.style.setProperty('--i', i);
      row.title = item.name + ': ' + item.hint;
      var fillBar = el('i');
      fillBar.style.setProperty('--p', Math.max(1.5, 100 * item.size / most) + '%');
      row.appendChild(el('span', 'jw-bar-name', item.name));
      row.appendChild(el('span', 'jw-bar', null, fillBar));
      row.appendChild(el('span', 'jw-bar-value', item.text));
      if (item.best) { row.classList.add('jw-best'); }
      box.appendChild(row);
    });
    parent.appendChild(box);
  }

  function columns(parent, list, label) {
    var most = list.reduce(function (a, b) { return Math.max(a, b.size); }, 0) || 1;
    var box = el('div', 'jw-columns');
    box.setAttribute('role', 'img');
    box.setAttribute('aria-label', label + ': ' + list.map(function (i) { return i.name + ' ' + i.hint; }).join(', '));
    list.forEach(function (item, i) {
      var column = el('div', 'jw-column' + (item.size === most ? ' jw-best' : ''));
      column.style.setProperty('--i', i);
      column.title = item.name + ': ' + item.hint;
      var fillBar = el('i');
      fillBar.style.setProperty('--p', (item.size ? Math.max(1.5, 100 * item.size / most) : 0) + '%');
      column.appendChild(el('span', 'jw-column-value', item.size === most || list.length <= 8 ? item.text : ''));
      column.appendChild(el('span', 'jw-column-track', null, fillBar));
      column.appendChild(el('small', null, item.name));
      box.appendChild(column);
    });
    parent.appendChild(box);
  }

  function clock(parent, hours) {
    var most = Math.max.apply(null, hours) || 1;
    var best = hours.indexOf(most);
    var sum = hours.reduce(function (a, b) { return a + b; }, 0) || 1;
    var node = svg('svg', { viewBox: '-150 -134 300 268', 'class': 'jw-clock', role: 'img', 'aria-label': 'Time by hour of the day. Most at ' + hour(best) + '.' });
    svg('circle', { r: 44, 'class': 'jw-clock-line' }, node);
    var middle = svg('text', { y: 1, 'class': 'jw-clock-middle' }, node);
    var below = svg('text', { y: 17, 'class': 'jw-clock-label' }, node);
    function tell(i) { middle.textContent = hour(i); below.textContent = percent(hours[i] / sum); }
    hours.forEach(function (seconds, i) {
      var turn = 'rotate(' + (i * 15 + 7.5) + ')';
      var group = svg('g', { transform: turn }, node);
      svg('line', { y1: -52, y2: -52 - 56 * seconds / most, 'class': 'jw-clock-bar' + (i === best ? ' jw-best' : ''), style: '--i:' + i }, group);
      var target = svg('rect', { x: -9, y: -114, width: 18, height: 70, fill: 'transparent' }, group);
      target.addEventListener('pointerenter', function () { tell(i); });
      target.addEventListener('pointerleave', function () { tell(best); });
    });
    [0, 6, 12, 18].forEach(function (i) {
      var angle = i * 15 * Math.PI / 180;
      svg('text', { x: (Math.sin(angle) * 122).toFixed(1), y: (4 - Math.cos(angle) * 122).toFixed(1), 'class': 'jw-clock-label' }, node).textContent = hour(i);
    });
    tell(best);
    parent.appendChild(node);
  }

  function calendar(parent, stats) {
    var days = stats.days;
    var values = Object.keys(days).map(function (k) { return days[k]; }).sort(function (a, b) { return a - b; });
    var strong = values[Math.floor(values.length * 0.95)] || 1;
    var first = new Date(stats.start + 'T12:00');
    var last = new Date(stats.end + 'T12:00');
    // The whole year keeps its shape, even if it is not over.
    if (stats.kind === 'year') { last = new Date(first.getFullYear(), 11, 31, 12); }
    var pad = (first.getDay() + 6) % 7;
    var wrap = el('div', 'jw-calendar jw-calendar--' + stats.kind);
    wrap.setAttribute('role', 'img');
    wrap.setAttribute('aria-label', 'Calendar: ' + plural(stats.activeDays, 'active day'));
    var hint = el('p', 'jw-hint', plural(stats.activeDays, 'active day'));
    if (stats.kind === 'year') {
      var months = el('div', 'jw-calendar-months');
      for (var m = 0; m < 12; m++) {
        var at = new Date(first.getFullYear(), m, 1, 12);
        var label = el('small', null, at.toLocaleDateString(LOCALE, { month: 'short' }));
        label.style.gridColumn = String(Math.floor((Math.round((at - first) / 86400000) + pad) / 7) + 1);
        months.appendChild(label);
      }
      wrap.appendChild(months);
    }
    var grid = el('div', 'jw-calendar-grid');
    for (var day = new Date(first), i = 0; day <= last && i < 400; day.setDate(day.getDate() + 1), i++) {
      var key = day.getFullYear() + '-' + String(day.getMonth() + 1).padStart(2, '0') + '-' + String(day.getDate()).padStart(2, '0');
      var cell = el('i', days[key] ? 'jw-on' : null);
      if (!i) { cell.style[stats.kind === 'year' ? 'gridRowStart' : 'gridColumnStart'] = String(pad + 1); }
      if (days[key]) { cell.style.setProperty('--v', Math.round(25 + 75 * Math.min(1, days[key] / strong)) + '%'); }
      cell.setAttribute('data-hint', date(key, { weekday: 'short', day: 'numeric', month: 'long' }) + ': ' + (days[key] ? time(days[key]) : 'nothing'));
      grid.appendChild(cell);
    }
    grid.addEventListener('pointerover', function (e) { if (e.target.dataset && e.target.dataset.hint) { hint.textContent = e.target.dataset.hint; } });
    grid.addEventListener('pointerleave', function () { hint.textContent = plural(stats.activeDays, 'active day'); });
    wrap.appendChild(grid);
    parent.appendChild(wrap);
    parent.appendChild(hint);
  }

  function talk(parent, slide) {
    if (slide.emoji) { parent.appendChild(el('div', 'jw-emoji jw-in', slide.emoji)); }
    if (slide.text) { parent.appendChild(el('p', 'jw-lead jw-in', fill(slide.text))); }
  }

  /** Every slide returns nothing if there is nothing to tell. */
  var SLIDES = {
    intro: function (s) {
      return {
        title: player.scope === 'server' ? 'This was your server in ' + s.label : s.kind === 'all' ? 'Everything you ever watched here' : 'This was your ' + s.label,
        style: 'intro',
        build: function (node) {
          var name = me && me.name && player.scope !== 'server' ? 'Hi ' + me.name + '. ' : '';
          node.appendChild(el('p', 'jw-lead jw-in', name + 'Lean back and press play on ' + (s.kind === 'all' ? 'your story so far.' : s.kind === 'month' ? 'the month that was.' : 'the year that was.')));
          var row = el('div', 'jw-actions jw-in');
          row.appendChild(press('jw-btn jw-btn--main', 'Let\u2019s go', function () { go(1); }));
          node.appendChild(row);
          var fan = el('div', 'jw-fan');
          s.topSeries.concat(s.topMovies).filter(function (t) { return t.id || player.sample; }).slice(0, 5).forEach(function (t, i, all) {
            var card = poster(player.sample ? t.title : '', t.id, 420);
            card.style.setProperty('--n', i - (all.length - 1) / 2);
            fan.appendChild(card);
          });
          node.appendChild(fan);
        }
      };
    },
    total: function (s) {
      var a = amount(s.seconds, player.look.unit);
      return {
        title: who() + ' pressed play a lot',
        style: 'total',
        build: function (node) {
          var big = el('div', 'jw-huge');
          var value = el('span');
          big.appendChild(value);
          big.appendChild(el('small', null, a.unit));
          node.appendChild(big);
          countUp(value, a.value, a.digits);
          var full = s.seconds / 86400;
          var text = full >= 1.5 ? 'That is ' + number(full, 1) + ' days without a break, ' : 'That is about ' + number(Math.max(1, s.seconds / 6600)) + ' movie nights, ';
          node.appendChild(el('p', 'jw-lead jw-in', text + 'spread over ' + plural(s.activeDays, 'day') + '.'));
          if (s.estimated) { node.appendChild(el('p', 'jw-hint', 'Includes estimates for the time before this plugin was installed.')); }
        }
      };
    },
    trend: function (s) {
      if (!s.previous) { return null; }
      var change = s.previous.change;
      return {
        title: Math.abs(change) < 0.05 ? 'Steady as ever' : change > 0 ? 'You turned it up' : 'You took it easier',
        build: function (node) {
          node.appendChild(el('div', 'jw-huge jw-in', (change > 0 ? '+' : change < 0 ? '\u2212' : '') + percent(Math.abs(change))));
          bars(node, [
            { name: s.kind === 'month' ? s.label.split(' ')[0] : s.label, size: s.seconds, text: time(s.seconds, player.look.unit), hint: time(s.seconds), best: true },
            { name: s.previous.label, size: s.previous.seconds, text: time(s.previous.seconds, player.look.unit), hint: time(s.previous.seconds) }
          ]);
          if (player.current) { node.appendChild(el('p', 'jw-hint', 'Compared up to the same day.')); }
        }
      };
    },
    mix: function (s) {
      var list = [['Series', s.seriesSeconds], ['Movies', s.movieSeconds], ['Music', s.musicSeconds], ['Videos', s.videoSeconds]].filter(function (p) { return p[1] > 0; });
      if (list.length < 2) { return null; }
      list.sort(function (a, b) { return b[1] - a[1]; });
      return {
        title: { Series: 'Series people never stop at one', Movies: 'Movies came first', Music: 'It was a musical one', Videos: 'Home videos won' }[list[0][0]],
        build: function (node) {
          bars(node, list.map(function (p, i) { return { name: p[0], size: p[1], text: percent(p[1] / s.seconds), hint: time(p[1]), best: !i }; }));
          facts(node, [
            s.series ? { value: number(s.series), label: 'series' } : null, s.episodes ? { value: number(s.episodes), label: s.episodes === 1 ? 'episode' : 'episodes' } : null,
            s.movies ? { value: number(s.movies), label: s.movies === 1 ? 'movie' : 'movies' } : null, s.songs ? { value: number(s.songs), label: s.songs === 1 ? 'song' : 'songs' } : null
          ]);
        }
      };
    },
    quiz: function (s) {
      var list = s.topSeries.length >= 3 ? s.topSeries : s.topMovies.length >= 3 ? s.topMovies : null;
      if (!list) { return null; }
      var right = list[0].key;
      return {
        title: list === s.topSeries ? 'Quick question: which series got most of your time?' : 'Quick question: which movie got most of your time?',
        waits: true,
        build: function (node) {
          var options = list.slice(0, 4).slice();
          // The same order whenever the slide comes back.
          options.sort(function (a, b) { return a.title.length % 7 - b.title.length % 7 || (a.title < b.title ? -1 : 1); });
          var box = el('div', 'jw-quiz');
          var answer = el('p', 'jw-lead');
          answer.setAttribute('role', 'status');
          options.forEach(function (option, i) {
            var node = press('jw-option jw-in', null, function () {
              Array.prototype.forEach.call(box.children, function (n) { n.disabled = true; n.classList.toggle('jw-right', n.dataset.key === right); });
              if (option.key !== right) { node.classList.add('jw-wrong'); }
              answer.textContent = option.key === right ? 'Correct! You know yourself well.' : 'Not quite. It was ' + list[0].title + '.';
              if (option.key === right) { confetti(); }
              player.answered = true;
              resume();
            });
            node.dataset.key = option.key;
            node.style.setProperty('--i', i);
            node.appendChild(poster(option.title, option.id, 240));
            node.appendChild(el('strong', null, option.title));
            box.appendChild(node);
          });
          node.appendChild(box);
          node.appendChild(answer);
        }
      };
    },
    series: function (s) {
      return !s.topSeries.length ? null : {
        title: s.topSeries.length > 1 ? my('top series') : whose() + ' had eyes only for one series',
        build: function (node) { ranking(node, s.topSeries, function (t) { return time(t.seconds, player.look.unit) + ', ' + plural(t.count, 'episode'); }); }
      };
    },
    movies: function (s) {
      return !s.topMovies.length ? null : {
        title: s.topMovies.length > 1 ? my('top movies') : my('movie of the ' + (s.kind === 'month' ? 'month' : 'year')),
        build: function (node) { ranking(node, s.topMovies, function (t) { return time(t.seconds, player.look.unit) + (t.count > 1 ? ', seen ' + t.count + ' times' : ''); }); }
      };
    },
    genres: function (s) {
      return s.genres.length < 2 ? null : {
        title: s.genres[0].name + ' is ' + (player.scope === 'server' ? 'what you all agree on' : 'your thing'),
        build: function (node) {
          bars(node, s.genres.slice(0, 6).map(function (g, i) { return { name: g.name, size: g.part, text: percent(g.part), hint: time(g.seconds), best: !i }; }));
          if (s.genres.length > 6) { node.appendChild(el('p', 'jw-hint', plural(s.genres.length - 6, 'more genre') + ' made it onto the screen.')); }
        }
      };
    },
    clock: function (s) {
      var best = s.hours.indexOf(Math.max.apply(null, s.hours));
      var names = ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'];
      return {
        title: best < 5 ? 'Who needs sleep?' : best < 11 ? 'Mornings are for watching' : best < 17 ? 'The afternoon is yours' : 'Prime time means ' + hour(best),
        style: 'split',
        build: function (node) {
          clock(node, s.hours);
          columns(node, s.weekdays.map(function (v, i) { return { name: names[i], size: v, text: percent(v / (s.seconds || 1)), hint: time(v) }; }), 'Time by weekday');
        }
      };
    },
    calendar: function (s) {
      var years = {};
      Object.keys(s.days).forEach(function (k) { years[k.slice(0, 4)] = (years[k.slice(0, 4)] || 0) + s.days[k]; });
      if (s.kind === 'all' && Object.keys(years).length < 2) { return null; }
      return {
        title: s.kind === 'all' ? 'Year after year' : s.activeDays > 200 ? 'Hardly a day without' : 'Day by day',
        style: 'wide',
        build: function (node) {
          if (s.kind === 'all') {
            columns(node, Object.keys(years).sort().map(function (y) { return { name: y, size: years[y], text: time(years[y]), hint: time(years[y]) }; }), 'Time by year');
          } else { calendar(node, s); }
          if (s.busiestDay) {
            node.appendChild(el('p', 'jw-lead jw-in', 'The biggest day was ' + date(s.busiestDay.date) + ': ' + time(s.busiestDay.seconds) + (s.busiestDay.title ? ', mostly ' + s.busiestDay.title.replace(/\.$/, '') : '') + '.'));
          }
        }
      };
    },
    records: function (s) {
      var list = [
        s.longestStreak && s.longestStreak.days > 1 ? { value: plural(s.longestStreak.days, 'day'), label: 'in a row', text: date(s.longestStreak.start) + ' to ' + date(s.longestStreak.end) } : null,
        s.binge ? { value: plural(s.binge.count, 'episode'), label: 'in one day', text: s.binge.title + ', ' + date(s.binge.date), id: s.binge.id } : null,
        s.busiestDay ? { value: time(s.busiestDay.seconds), label: 'on one day', text: (s.busiestDay.title ? s.busiestDay.title + ', ' : '') + date(s.busiestDay.date), id: s.busiestDay.id } : null
      ].filter(Boolean);
      return list.length < 2 ? null : { title: 'For the record books', build: function (node) { facts(node, list); } };
    },
    journey: function (s) {
      if (!s.first || !s.last || s.first.at === s.last.at) { return null; }
      return {
        title: 'From the first play to the last',
        build: function (node) {
          function part(label, m) { return { id: m.id, value: m.title, label: label + ' ' + date(m.at), text: m.episode }; }
          facts(node, [part('Started', s.first), part('Most recently', s.last),
            s.oldest && s.newest && s.oldest.year !== s.newest.year ? { id: s.oldest.id, value: s.oldest.title, label: 'The oldest, from ' + s.oldest.year } : null,
            s.oldest && s.newest && s.oldest.year !== s.newest.year ? { id: s.newest.id, value: s.newest.title, label: 'The newest, from ' + s.newest.year } : null]);
        }
      };
    },
    people: function (s) {
      var many = s.actors.filter(function (p) { return p.titles > 1; });
      var list = (many.length ? many : s.actors).slice(0, 5);
      if (!list.length) { return null; }
      return {
        title: list[0].titles > 1 ? list[0].name + ' kept showing up' : 'Familiar faces',
        build: function (node) {
          var box = el('div', 'jw-people');
          list.concat(s.directors.slice(0, 1)).forEach(function (p, i) {
            var card = p.id ? press('jw-person jw-in', null, function () { openItem(p.id); }) : el('div', 'jw-person jw-in');
            card.style.setProperty('--i', i);
            card.appendChild(poster(p.name.split(/\s+/).map(function (w) { return w.charAt(0); }).slice(0, 2).join(''), p.id, 320));
            card.appendChild(el('strong', null, p.name));
            card.appendChild(el('small', null, (p.director ? 'Director, ' : '') + plural(p.titles, 'title')));
            box.appendChild(card);
          });
          node.appendChild(box);
        }
      };
    },
    decades: function (s) {
      if (s.decades.length < 2) { return null; }
      var best = s.decades.reduce(function (a, b) { return b.seconds > a.seconds ? b : a; });
      return {
        title: 'At home in the ' + best.name,
        build: function (node) { columns(node, s.decades.map(function (d) { return { name: d.name, size: d.seconds, text: percent(d.part), hint: time(d.seconds) }; }), 'Time by decade'); }
      };
    },
    rewatched: function (s) {
      return !s.rewatched.length ? null : {
        title: 'So good you came back',
        build: function (node) {
          facts(node, s.rewatched.slice(0, 4).map(function (t) { return { id: t.id, value: t.title, label: 'Seen ' + t.count + ' times', text: t.subtitle }; }));
        }
      };
    },
    music: function (s) {
      if (!s.topArtists.length && !s.topSongs.length) { return null; }
      return {
        title: s.topArtists.length ? s.topArtists[0].title + ' on repeat' : my('soundtrack'),
        style: 'split',
        build: function (node) {
          function list(name, items, text) {
            if (!items.length) { return; }
            var box = el('div', 'jw-half', null, el('h3', null, name));
            bars(box, items.slice(0, 5).map(function (t, i) { return { name: t.title, size: t.count, text: text(t), hint: plural(t.count, 'play'), best: !i }; }));
            node.appendChild(box);
          }
          list('Artists', s.topArtists, function (t) { return plural(t.count, 'play'); });
          list('Songs', s.topSongs, function (t) { return plural(t.count, 'play'); });
        }
      };
    },
    apps: function (s) {
      return s.clients.length < 2 ? null : {
        title: my('window to the library'),
        build: function (node) { bars(node, s.clients.slice(0, 5).map(function (c, i) { return { name: c.name, size: c.seconds, text: percent(c.part), hint: time(c.seconds), best: !i }; })); }
      };
    },
    community: function (s) {
      var c = s.comparison;
      return !c ? null : {
        title: c.rank === 1 ? 'Nobody here watched more' : c.rank <= c.of / 2 ? 'You are in the front row' : 'You pick with care',
        build: function (node) {
          node.appendChild(el('div', 'jw-huge jw-in', '#' + c.rank, el('small', null, 'of ' + c.of)));
          bars(node, [{ name: 'You', size: s.seconds, text: time(s.seconds, player.look.unit), hint: time(s.seconds), best: true },
            { name: 'Average', size: c.average, text: time(c.average, player.look.unit), hint: time(c.average) }]);
        }
      };
    },
    badges: function (s) {
      return !s.badges.length ? null : {
        title: plural(s.badges.length, 'achievement') + ' unlocked',
        build: function (node) {
          var box = el('div', 'jw-badges');
          s.badges.slice(0, 9).forEach(function (b, i) {
            var card = el('div', 'jw-badge jw-in', null, el('span', 'jw-badge-icon', b.emoji), el('strong', null, b.title), el('small', null, b.text));
            card.style.setProperty('--i', i);
            box.appendChild(card);
          });
          node.appendChild(box);
        }
      };
    },
    persona: function (s) {
      var p = (player.design && player.design.persona) || s.persona;
      return !p ? null : {
        title: 'Which makes you\u2026',
        build: function (node) {
          var card = el('div', 'jw-persona', null, el('span', 'jw-emoji', p.emoji), el('h3', null, p.title), el('p', null, p.text));
          card.addEventListener('pointermove', function (e) {
            var box = card.getBoundingClientRect();
            card.style.setProperty('--rx', ((0.5 - (e.clientY - box.top) / box.height) * 14).toFixed(1) + 'deg');
            card.style.setProperty('--ry', (((e.clientX - box.left) / box.width - 0.5) * 18).toFixed(1) + 'deg');
          });
          card.addEventListener('pointerleave', function () { card.style.setProperty('--rx', '0deg'); card.style.setProperty('--ry', '0deg'); });
          node.appendChild(card);
        },
        shown: confetti
      };
    },
    ai: function () {
      return !player.design ? null : player.design.slides.map(function (slide) {
        return { title: slide.title, style: 'talk', build: function (node) { talk(node, slide); } };
      });
    },
    custom: function () {
      return !me || !me.custom ? null : me.custom.map(function (slide) {
        return { title: fill(slide.title), style: 'talk', build: function (node) { talk(node, slide); } };
      });
    },
    summary: function (s) {
      return {
        title: s.kind === 'all' ? 'Your story so far' : s.label + ' in one picture',
        style: 'summary',
        build: function (node) {
          var box = el('div', 'jw-summary');
          function cell(name, value, className) { box.appendChild(el('div', 'jw-cell jw-in ' + (className || ''), null, el('small', null, name), value)); }
          function list(items) {
            var ol = el('ol');
            items.slice(0, 3).forEach(function (t) { ol.appendChild(el('li', null, t.title)); });
            return ol;
          }
          cell('Total', el('strong', 'jw-cell-big', time(s.seconds, player.look.unit)), 'jw-cell-main');
          var persona = (player.design && player.design.persona) || s.persona;
          if (persona) { cell('Type', el('strong', null, persona.emoji + ' ' + persona.title)); }
          if (s.genres.length) { cell('Genre', el('strong', null, s.genres[0].name)); }
          if (s.topSeries.length) { cell('Series', list(s.topSeries)); }
          if (s.topMovies.length) { cell('Movies', list(s.topMovies)); }
          if (s.topArtists.length) { cell('Artists', list(s.topArtists)); }
          node.appendChild(box);
          if (player.design && player.design.closing) { node.appendChild(el('p', 'jw-lead jw-in', player.design.closing)); }
          var row = el('div', 'jw-actions jw-in');
          row.appendChild(press('jw-btn jw-btn--main', 'Share as picture', openShare));
          if (!player.sample) { row.appendChild(press('jw-btn', 'Make it yours', function () { openPanel(); })); }
          row.appendChild(press('jw-btn', 'Watch again', function () { show(0, -1); }));
          node.appendChild(row);
        }
      };
    }
  };

  function confetti() {
    if (still() || !player) { return; }
    var box = el('div', 'jw-confetti');
    box.setAttribute('aria-hidden', 'true');
    for (var i = 0; i < 60; i++) {
      var bit = el('i');
      bit.style.setProperty('--x', (Math.random() * 100).toFixed(1) + 'vw');
      bit.style.setProperty('--d', (Math.random() * 0.7).toFixed(2) + 's');
      bit.style.setProperty('--r', Math.round(Math.random() * 900 - 450) + 'deg');
      bit.style.setProperty('--w', Math.round(Math.random() * 120 - 60) + 'px');
      box.appendChild(bit);
    }
    player.node.appendChild(box);
    window.setTimeout(function () { box.remove(); }, 4500);
  }

  function makeSlides() {
    var s = player.stats;
    if (!s.seconds) { return []; }
    var design = player.design;
    var ids = player.look.slides.slice();
    if (design && design.order.length) {
      var wanted = design.order.filter(function (id) { return ids.indexOf(id) !== -1 && id !== 'intro' && id !== 'summary'; });
      var rest = ids.filter(function (id) { return wanted.indexOf(id) === -1; });
      // What the AI did not mention keeps its place at the end, before the summary.
      ids = (rest.indexOf('intro') !== -1 ? ['intro'] : []).concat(wanted, rest.filter(function (id) { return id !== 'intro' && id !== 'summary'; }), rest.indexOf('summary') !== -1 ? ['summary'] : []);
    }
    var result = [];
    ids.forEach(function (id) {
      if (!SLIDES[id]) { return; }
      var made = SLIDES[id](s);
      (Array.isArray(made) ? made : made ? [made] : []).forEach(function (slide) {
        slide.id = id;
        if (design && design.headlines[id]) { slide.title = design.headlines[id]; }
        result.push(slide);
      });
    });
    return result;
  }

  /* ---------- player ---------- */

  function paused() { return player.paused || player.held || !!player.panel || !!player.dialog || !player.look.autoplay; }

  /** Runs or stops the bar of the current slide. Its end moves on. */
  function resume() {
    if (!player) { return; }
    var slide = player.slides[player.index];
    var waits = !slide || slide.waits && !player.answered || player.index === player.slides.length - 1;
    player.node.classList.toggle('jw-paused', paused());
    player.node.classList.toggle('jw-waits', waits);
    if (player.pauseButton) {
      var stopped = player.paused || !player.look.autoplay;
      player.pauseButton.textContent = '';
      player.pauseButton.appendChild(icon(stopped ? 'play' : 'pause'));
      player.pauseButton.setAttribute('aria-label', stopped ? 'Play' : 'Pause');
      player.pauseButton.title = stopped ? 'Play' : 'Pause';
    }
  }

  function show(index, direction, quiet) {
    var slides = player.slides;
    player.index = Math.max(0, Math.min(index, slides.length - 1));
    var slide = slides[player.index];
    player.answered = false;
    player.held = false;
    var old = Array.prototype.slice.call(player.stage.querySelectorAll('.jw-slide'));
    old.forEach(function (n) {
      if (quiet) { n.remove(); return; }
      n.classList.add('jw-leave');
      n.inert = true;
      window.setTimeout(function () { n.remove(); }, 450);
    });
    player.stage.style.setProperty('--dir', direction < 0 ? -1 : 1);
    if (!slide) { empty(); return; }

    var node = el('section', 'jw-slide jw-slide--' + (slide.style || 'plain'));
    node.setAttribute('data-id', slide.id);
    node.setAttribute('aria-label', slide.title);
    if (quiet) { node.classList.add('jw-quiet'); }
    var inner = el('div', 'jw-inner');
    var title = el('h2', 'jw-title', slide.title);
    title.tabIndex = -1;
    inner.appendChild(title);
    var body = el('div', 'jw-body');
    inner.appendChild(body);
    slide.build(body);
    node.appendChild(inner);
    player.stage.appendChild(node);
    player.node.setAttribute('data-tone', player.index % 4);
    player.live.textContent = slide.title;

    player.progress.textContent = '';
    player.progress.style.setProperty('--seconds', player.look.slideSeconds + 's');
    slides.forEach(function (s, i) {
      var part = press('jw-part' + (i < player.index ? ' jw-done' : i === player.index ? ' jw-now' : ''), null, function () { show(i, i - player.index); }, s.title);
      part.tabIndex = -1;
      var fillBar = el('i');
      if (i === player.index) { fillBar.addEventListener('animationend', function () { go(1); }); }
      part.appendChild(fillBar);
      player.progress.appendChild(part);
    });
    player.prev.disabled = player.index === 0;
    player.next.disabled = player.index === slides.length - 1;
    if (slide.shown && !quiet) { slide.shown(); }
    resume();
  }

  function go(by) {
    if (!player || !player.slides.length) { return; }
    var next = player.index + by;
    if (next < 0 || next >= player.slides.length) { return; }
    show(next, by);
  }

  function empty(title, text) {
    player.progress.textContent = '';
    player.prev.disabled = player.next.disabled = true;
    player.node.classList.add('jw-empty');
    var server = player.scope === 'server';
    var inner = el('div', 'jw-inner', null, el('h2', 'jw-title', title || 'Nothing to look back on yet'),
      el('p', 'jw-lead', text || (server ? 'The review of the server needs a few more people who take part.' : 'Watch something you like. It will show up here.')));
    player.stage.appendChild(el('section', 'jw-slide jw-slide--talk', null, inner));
    resume();
  }

  /** Draws everything again after a change, on the same slide. */
  function refresh() {
    if (!player || !player.stats) { return; }
    var design = me && me.own && me.own.useAi === false ? null : player.allDesign;
    player.design = player.scope === 'server' ? null : design;
    var id = player.slides[player.index] ? player.slides[player.index].id : null;
    var effect = dress(player.node, player.look, player.allDesign);
    if (effect !== player.effect) { player.effect = effect; scene(player.scene, effect, player.stats); }
    player.node.setAttribute('data-transition', player.look.transition);
    player.slides = makeSlides();
    var index = player.slides.findIndex(function (s) { return s.id === id; });
    Array.prototype.forEach.call(player.stage.querySelectorAll('.jw-slide'), function (n) { n.remove(); });
    show(index < 0 ? Math.min(player.index, Math.max(0, player.slides.length - 1)) : index, 1, true);
  }

  function load(period, scope, keep) {
    var opened = player;
    player.period = period;
    player.scope = scope;
    player.stage.textContent = '';
    player.node.classList.remove('jw-empty');
    player.stage.appendChild(el('div', 'jw-loading', null, el('i'), el('span', null, 'Rewinding\u2026')));
    return call('GET', 'Me/Wrapped', null, { period: period, scope: scope, zone: ZONE }).then(function (answer) {
      if (player !== opened || player.period !== period || player.scope !== scope) { return; }
      player.stage.textContent = '';
      player.stats = answer.stats || { seconds: 0, topSeries: [], topMovies: [], genres: [] };
      player.current = player.stats.kind === 'year' && player.stats.label === String(new Date().getFullYear());
      player.allDesign = answer.design || null;
      if (!keep) { player.index = 0; player.slides = []; }
      player.effect = null;
      refresh();
    }, function () {
      if (player !== opened) { return; }
      player.stage.textContent = '';
      empty('That did not work', 'Please close this and try again.');
    });
  }

  function open(options) {
    options = options || {};
    if (player) { close(); }
    if (note) { note.remove(); note = null; }
    var node = el('div', 'jw-player');
    node.setAttribute('role', 'dialog');
    node.setAttribute('aria-modal', 'true');
    node.setAttribute('aria-label', me ? me.title : 'Wrapped');
    player = {
      node: node, scene: el('div', 'jw-scene'), stage: el('div', 'jw-stage'), progress: el('div', 'jw-progress'), live: el('p', 'jw-hidden'),
      look: options.look || me.look, slides: [], index: 0, focus: document.activeElement, sample: !!options.sample, scope: 'me', overflow: document.documentElement.style.overflow
    };
    player.scene.setAttribute('aria-hidden', 'true');
    player.live.setAttribute('aria-live', 'polite');
    player.prev = iconButton('prev', 'Previous', function () { go(-1); });
    player.next = iconButton('next', 'Next', function () { go(1); });
    player.prev.classList.add('jw-prev');
    player.next.classList.add('jw-next');

    var bar = el('div', 'jw-top');
    var left = el('div', 'jw-top-left');
    left.appendChild(el('strong', 'jw-name', me ? me.title : 'Wrapped'));
    if (!player.sample && me.periods.length) { left.appendChild(periodSelect()); }
    bar.appendChild(left);
    var right = el('div', 'jw-top-right');
    player.pauseButton = iconButton('pause', 'Pause', togglePause);
    right.appendChild(player.pauseButton);
    if (!player.sample) { right.appendChild(iconButton('look', 'Make it yours', function () { if (player.panel) { closePanel(); } else { openPanel(); } })); }
    right.appendChild(iconButton('share', 'Share as picture', openShare));
    right.appendChild(iconButton('close', 'Close', close));
    bar.appendChild(right);

    [player.scene, player.stage, player.prev, player.next, player.progress, bar, player.live].forEach(function (n) { node.appendChild(n); });
    dress(node, player.look, null);
    document.body.appendChild(node);
    document.documentElement.style.overflow = 'hidden';
    document.addEventListener('keydown', onKey, true);
    touch(player.stage);
    // Not on a button, so that the space bar pauses.
    node.tabIndex = -1;
    node.focus({ preventScroll: true });

    if (player.sample) {
      player.stats = sample();
      refresh();
    } else {
      var period = options.period && me.periods.some(function (p) { return p.key === options.period && !p.opens; }) ? options.period : me.period;
      if (period) {
        player.select.value = 'me|' + period;
        load(period, 'me');
        if (me.announce) { me.announce = null; seen(period); }
      } else {
        var closed = me.periods.filter(function (p) { return p.opens; })[0];
        player.stats = { seconds: 0 };
        scene(player.scene, player.look.effect, null);
        empty(closed ? 'Not long now' : null, closed ? 'Your ' + closed.label + ' opens on ' + date(closed.opens) + '.' : null);
      }
    }
  }

  function periodSelect() {
    var select = el('select', 'jw-select');
    select.setAttribute('aria-label', 'Period');
    function group(name, scope, kinds) {
      var list = me.periods.filter(function (p) { return kinds.indexOf(p.kind) !== -1; });
      if (!list.length) { return; }
      var box = el('optgroup');
      box.label = name;
      list.forEach(function (p) {
        var item = el('option', null, scope === 'server' ? 'Server ' + p.label : p.opens ? p.label + ' (opens ' + date(p.opens, { day: 'numeric', month: 'short' }) + ')' : p.label);
        item.value = scope + '|' + p.key;
        item.disabled = !!p.opens;
        box.appendChild(item);
      });
      select.appendChild(box);
    }
    group('Years', 'me', ['year', 'all']);
    group('Months', 'me', ['month']);
    if (me.server) { group('Everyone together', 'server', ['year']); }
    select.addEventListener('change', function () {
      var parts = select.value.split('|');
      closePanel();
      load(parts[1], parts[0]);
      select.blur();
    });
    player.select = select;
    return select;
  }

  function close() {
    if (!player) { return; }
    var old = player;
    player = null;
    document.removeEventListener('keydown', onKey, true);
    document.documentElement.style.overflow = old.overflow;
    old.node.classList.add('jw-closing');
    window.setTimeout(function () { old.node.remove(); }, 250);
    if (old.focus && old.focus.isConnected && old.focus.focus) { old.focus.focus({ preventScroll: true }); }
  }

  function togglePause() {
    if (!player.look.autoplay) {
      // The button also works for people who turned autoplay off.
      player.look = Object.assign({}, player.look, { autoplay: true });
      player.paused = false;
    } else { player.paused = !player.paused; }
    resume();
  }

  function onKey(event) {
    if (!player || event.ctrlKey || event.metaKey || event.altKey) { return; }
    var writing = /^(INPUT|TEXTAREA|SELECT)$/.test(event.target.tagName) && event.target.type !== 'checkbox';
    event.stopPropagation();
    if (event.key === 'Escape') {
      event.preventDefault();
      if (player.dialog) { closeShare(); } else if (player.panel) { closePanel(); } else { close(); }
    } else if (event.key === 'Tab') {
      keepFocus(player.dialog || player.node, event);
    } else if (!writing && !player.dialog) {
      if (event.key === 'ArrowRight') { event.preventDefault(); go(1); }
      if (event.key === 'ArrowLeft') { event.preventDefault(); go(-1); }
      if (event.key === ' ' && event.target.tagName !== 'BUTTON') { event.preventDefault(); togglePause(); }
    }
  }

  function keepFocus(node, event) {
    var stops = Array.prototype.filter.call(node.querySelectorAll('button, input, select, textarea, summary'), function (n) { return !n.disabled && n.tabIndex >= 0 && n.offsetParent !== null; });
    if (!stops.length) { return; }
    var first = stops[0];
    var last = stops[stops.length - 1];
    if (!node.contains(document.activeElement)) { event.preventDefault(); first.focus(); return; }
    if (event.shiftKey && (document.activeElement === first || document.activeElement === node)) { event.preventDefault(); last.focus(); }
    if (!event.shiftKey && document.activeElement === last) { event.preventDefault(); first.focus(); }
  }

  /** Tap left or right to move, hold to pause, swipe as well. */
  function touch(stage) {
    var from = null;
    stage.addEventListener('pointerdown', function (e) {
      if (e.target.closest('button, input, select, a, .jw-calendar-grid, .jw-clock, .jw-persona')) { return; }
      from = { x: e.clientX, y: e.clientY, at: Date.now() };
      if (player) { player.held = true; resume(); }
    });
    function end(e) {
      if (!from || !player) { return; }
      var x = e.clientX - from.x;
      var y = e.clientY - from.y;
      var quick = Date.now() - from.at < 350;
      from = null;
      player.held = false;
      resume();
      if (e.type === 'pointercancel') { return; }
      if (Math.abs(x) > 60 && Math.abs(x) > Math.abs(y)) { go(x < 0 ? 1 : -1); } else if (quick && Math.abs(x) < 10 && Math.abs(y) < 10 && !String(window.getSelection())) {
        if (e.clientX > window.innerWidth * 0.7) { go(1); } else if (e.clientX < window.innerWidth * 0.3) { go(-1); }
      }
    }
    stage.addEventListener('pointerup', end);
    stage.addEventListener('pointercancel', end);
  }

  /* ---------- make it yours ---------- */

  var saveTimer = null;

  function save(now) {
    window.clearTimeout(saveTimer);
    function send() { return call('POST', 'Me/Preferences', me.own).catch(function () {}); }
    if (now) { return send(); }
    saveTimer = window.setTimeout(send, 500);
    return null;
  }

  function choose(name, value) {
    me.own[name] = value;
    me.look[name] = value;
    player.look = me.look;
    save();
    refresh();
  }

  function closePanel() {
    if (!player || !player.panel) { return; }
    var old = player.panel;
    player.panel = null;
    player.node.classList.remove('jw-has-panel');
    old.remove();
    resume();
  }

  function openPanel(tab) {
    if (!player || player.sample) { return; }
    var keep = player.panel ? player.panel.querySelector('.jw-panel-body').scrollTop : 0;
    if (player.panel) { player.panel.remove(); }
    var tabs = [['slides', 'Slides'], ['titles', 'Privacy']];
    if (me.choices.look) { tabs.unshift(['look', 'Look']); }
    if (player.scope === 'me' && player.stats && player.stats.seconds && (me.ai.server || me.ai.paste || me.ai.ownKey)) { tabs.push(['ai', 'AI']); }
    var changed = tab && tab !== player.tab;
    player.tab = tab || player.tab || tabs[0][0];
    if (!tabs.some(function (t) { return t[0] === player.tab; })) { player.tab = tabs[0][0]; }
    var panel = el('aside', 'jw-panel');
    panel.setAttribute('aria-label', 'Make it yours');
    var head = el('div', 'jw-tabs');
    tabs.forEach(function (t) {
      var node = press('jw-tab', t[1], function () { openPanel(t[0]); });
      node.setAttribute('aria-pressed', String(t[0] === player.tab));
      head.appendChild(node);
    });
    head.appendChild(iconButton('close', 'Close settings', closePanel));
    panel.appendChild(head);
    var body = el('div', 'jw-panel-body');
    ({ look: lookTab, slides: slidesTab, titles: titlesTab, ai: aiTab })[player.tab](body);
    panel.appendChild(body);
    player.panel = panel;
    player.node.appendChild(panel);
    player.node.classList.add('jw-has-panel');
    if (!changed) { body.scrollTop = keep; }
    resume();
  }

  function group(parent, title, text) {
    var box = el('div', 'jw-group', null, el('h3', null, title), text ? el('p', 'jw-hint', text) : null);
    parent.appendChild(box);
    return box;
  }

  function chips(parent, title, name, values, names) {
    var box = el('div', 'jw-chips');
    values.forEach(function (value) {
      var node = press('jw-chip', names && names[value] || String(value).charAt(0).toUpperCase() + String(value).slice(1), function () { choose(name, value); openPanel(); });
      node.setAttribute('aria-pressed', String(me.look[name] === value));
      box.appendChild(node);
    });
    group(parent, title).appendChild(box);
  }

  function toggle(parent, text, on, change, hint) {
    var box = el('input');
    box.type = 'checkbox';
    box.checked = on;
    box.addEventListener('change', function () { change(box.checked); });
    parent.appendChild(el('label', 'jw-toggle', null, box, el('span', null, text, hint ? el('small', null, hint) : null)));
  }

  function lookTab(body) {
    var themes = el('div', 'jw-themes');
    var all = me.choices.themes.concat('custom');
    if (player.allDesign && player.allDesign.theme) { all.unshift('ai'); }
    all.forEach(function (value) {
      var node = press('jw-theme', null, function () { choose('theme', value); openPanel(); });
      dress(node, Object.assign({}, me.look, { theme: value }), player.allDesign);
      node.appendChild(el('i'));
      node.appendChild(el('span', null, value === 'ai' ? player.allDesign.theme.name : value === 'amoled' ? 'AMOLED' : value.charAt(0).toUpperCase() + value.slice(1)));
      node.setAttribute('aria-pressed', String(me.look.theme === value));
      themes.appendChild(node);
    });
    group(body, 'Theme').appendChild(themes);
    if (me.look.theme === 'custom') {
      var colors = el('div', 'jw-colors');
      [['accent', 'Main color', '#7c6cff'], ['accent2', 'Second color', '#4aa8ff'], ['background', 'Background', '#101020']].forEach(function (c) {
        var input = el('input');
        input.type = 'color';
        input.value = me.look[c[0]] || c[2];
        input.addEventListener('input', function () { choose(c[0], input.value); });
        colors.appendChild(el('label', null, c[1], input));
      });
      group(body, 'Your colors').appendChild(colors);
    }
    chips(body, 'Background', 'effect', me.choices.effects, { mesh: 'Glow', posters: 'Posters', none: 'Plain' });
    chips(body, 'Lettering', 'font', me.choices.fonts, { mono: 'Typewriter' });
    chips(body, 'Transition', 'transition', me.choices.transitions);
    chips(body, 'Rankings', 'listStyle', me.choices.listStyles);
    chips(body, 'Places in rankings', 'topCount', me.choices.topCounts);
    chips(body, 'Show time in', 'unit', me.choices.units);
    var play = group(body, 'Playback');
    toggle(play, 'Move on by itself', me.look.autoplay, function (on) { choose('autoplay', on); });
    var range = el('input', 'jw-range');
    range.type = 'range';
    range.min = 4;
    range.max = 30;
    range.value = me.look.slideSeconds;
    var text = el('span', null, 'Seconds per slide: ' + range.value);
    range.addEventListener('input', function () { text.textContent = 'Seconds per slide: ' + range.value; });
    range.addEventListener('change', function () { choose('slideSeconds', Number(range.value)); });
    play.appendChild(el('label', 'jw-field', null, text, range));
    body.appendChild(press('jw-btn', 'Back to the look of this server', function () {
      ['theme', 'accent', 'accent2', 'background', 'effect', 'font', 'transition', 'listStyle', 'unit', 'topCount', 'autoplay', 'slideSeconds'].forEach(function (name) {
        me.own[name] = null;
        me.look[name] = me.standard[name];
      });
      player.look = me.look;
      save();
      refresh();
      openPanel();
    }));
  }

  function slidesTab(body) {
    if (!me.choices.order) { body.appendChild(el('p', 'jw-hint', 'The slides are set by your server administrator.')); return; }
    var box = group(body, 'Pick and sort', 'Slides without anything to tell are skipped.');
    var on = me.look.slides;
    var names = {};
    me.choices.slides.forEach(function (s) { names[s.id] = s.name; });
    var list = on.concat(me.choices.slides.map(function (s) { return s.id; }).filter(function (id) { return on.indexOf(id) === -1; }));
    var rows = el('div', 'jw-sort');
    list.forEach(function (id) {
      var index = on.indexOf(id);
      var row = el('div', 'jw-sort-row' + (index < 0 ? ' jw-off' : ''));
      toggle(row, names[id], index >= 0, function (checked) {
        var next = checked ? on.concat(id) : on.filter(function (o) { return o !== id; });
        if (!next.length) { openPanel(); return; }
        choose('slides', next);
        openPanel();
      });
      function move(by) {
        var next = on.slice();
        next.splice(index, 1);
        next.splice(index + by, 0, id);
        choose('slides', next);
        openPanel();
      }
      if (index >= 0) {
        var up = iconButton('up', 'Move ' + names[id] + ' up', function () { move(-1); });
        var down = iconButton('down', 'Move ' + names[id] + ' down', function () { move(1); });
        up.disabled = index === 0;
        down.disabled = index === on.length - 1;
        row.appendChild(up);
        row.appendChild(down);
      }
      rows.appendChild(row);
    });
    box.appendChild(rows);
    body.appendChild(press('jw-btn', 'Back to the slides of this server', function () {
      me.own.slides = null;
      me.look.slides = me.standard.slides.slice();
      player.look = me.look;
      save();
      refresh();
      openPanel();
    }));
  }

  function titlesTab(body) {
    var box = group(body, 'Hide titles', 'Guilty pleasure? Hidden titles count nowhere, not even in the total.');
    var hidden = me.own.hidden;
    function change(next) {
      me.own.hidden = next;
      var opened = player;
      Promise.resolve(save(true)).then(function () { return player === opened ? load(player.period, player.scope, true) : null; })
        .then(function () { if (player === opened && player.panel) { openPanel(); } });
    }
    hidden.forEach(function (h) {
      toggle(box, h.title, true, function () { change(hidden.filter(function (o) { return o.key !== h.key; })); }, 'hidden');
    });
    if (player.scope === 'me' && player.stats && player.stats.seconds) {
      player.stats.topSeries.concat(player.stats.topMovies, player.stats.topArtists).forEach(function (t) {
        toggle(box, t.title, false, function () { change(hidden.concat({ key: t.key, title: t.title })); });
      });
    }
    var mine = group(body, 'Your data');
    toggle(mine, 'Take part in comparisons', me.own.participate, function (on) { me.own.participate = on; save(); }, 'Counts, without your name, for the ranks and the review of the server.');
    toggle(mine, 'Remember what I watch', me.own.record, function (on) { me.own.record = on; save(); }, 'Turned off, nothing new is added to your reviews.');
    var sure = false;
    var remove = press('jw-btn jw-btn--danger', 'Delete my history here', function () {
      if (!sure) { sure = true; remove.textContent = 'Really delete? This cannot be undone.'; return; }
      call('DELETE', 'Me/History').then(function () { close(); start(); }, function () { remove.textContent = 'That did not work. Please try again.'; });
    });
    mine.appendChild(remove);
    mine.appendChild(el('p', 'jw-hint', 'What Jellyfin itself marks as watched stays as it is.'));
  }

  var wish = '';
  var language = '';
  try { language = new Intl.DisplayNames(['en'], { type: 'language' }).of((navigator.language || 'en').split('-')[0]); } catch (e) { language = 'English'; }

  function field(parent, label, node) {
    node.className = 'jw-input';
    parent.appendChild(el('label', 'jw-field', null, el('span', null, label), node));
    return node;
  }

  function aiTab(body) {
    var intro = group(body, 'Let an AI direct your review', 'It writes slides of its own, new headlines and a color theme that fits what you watched. It gets titles and totals, never your name or when you watched what.');
    var status = el('p', 'jw-status');
    status.setAttribute('role', 'status');
    if (player.allDesign) {
      toggle(intro, 'Use what the AI made', me.own.useAi, function (on) { me.own.useAi = on; save(); refresh(); }, player.allDesign.source ? 'By ' + player.allDesign.source : null);
      intro.appendChild(press('jw-btn', 'Remove it', function () {
        call('DELETE', 'Me/Ai', null, { period: player.period }).then(function () {
          player.allDesign = null;
          if (me.look.theme === 'ai') { choose('theme', me.standard.theme); me.own.theme = null; save(); }
          refresh();
          openPanel();
        });
      }));
    }
    var text = field(intro, 'Your wishes (optional)', el('textarea'));
    text.rows = 3;
    text.maxLength = 1000;
    text.placeholder = 'Tell it like a film noir detective';
    text.value = wish;
    text.addEventListener('input', function () { wish = text.value; });
    var speak = field(intro, 'Language of the texts', el('input'));
    speak.maxLength = 40;
    speak.value = language;
    speak.addEventListener('input', function () { language = speak.value; });

    function request(more) { return Object.assign({ period: player.period, zone: ZONE, wish: wish, language: language }, more || {}); }
    function take(design) {
      player.allDesign = design;
      me.own.useAi = true;
      if (design.theme && me.choices.look) { me.own.theme = me.look.theme = 'ai'; player.look = me.look; }
      save();
      refresh();
      openPanel();
      show(0, -1);
      player.panel.querySelector('.jw-status').textContent = 'Done. Close this panel and enjoy.';
      confetti();
    }
    function ask(trigger, more) {
      var opened = player;
      trigger.disabled = true;
      status.textContent = 'Your AI is thinking. This can take a minute.';
      call('POST', 'Me/Ai', request(more)).then(function (answer) {
        if (player !== opened) { return; }
        me.ai.remaining = answer.remaining;
        trigger.disabled = false;
        if (answer.ok) { take(answer.design); } else { status.textContent = answer.message; }
      }, function () { trigger.disabled = false; status.textContent = 'The connection ended early. Your version may still arrive: open this again in a minute.'; });
    }

    if (me.ai.server) {
      var serverAi = group(body, 'With the AI of this server', plural(me.ai.remaining, 'request') + ' left today.');
      var make = press('jw-btn jw-btn--main', 'Create my version', function () { ask(make); });
      make.disabled = !me.ai.remaining;
      serverAi.appendChild(make);
    }
    if (me.ai.paste) {
      var chat = group(body, 'With any AI chat, no key needed', 'Works with ChatGPT, Claude, Gemini and every other assistant: copy the text, send it there, and paste the whole answer here.');
      var copy = press('jw-btn' + (me.ai.server ? '' : ' jw-btn--main'), 'Copy the text for the AI', function () {
        call('POST', 'Me/Ai/Prompt', request()).then(function (answer) {
          return copyText(answer.prompt).then(function () { copy.textContent = 'Copied. Now paste it into your AI chat.'; });
        }).catch(function () { status.textContent = 'That did not work. Please try again.'; });
      });
      chat.appendChild(copy);
      var pasted = field(chat, 'Answer of the AI', el('textarea'));
      pasted.rows = 4;
      chat.appendChild(press('jw-btn', 'Use this answer', function () {
        call('POST', 'Me/Ai/Paste', { period: player.period, text: pasted.value }).then(function (answer) {
          if (answer.ok) { take(answer.design); } else { status.textContent = answer.message; }
        }, function () { status.textContent = 'That did not work. Please try again.'; });
      }));
    }
    if (me.ai.ownKey) {
      var own = group(body, 'With your own API key', 'The key is used for this request and is stored neither here nor on the server.');
      var names = { anthropic: 'Claude', openai: 'OpenAI', gemini: 'Gemini', openrouter: 'OpenRouter' };
      var provider = field(own, 'Provider', el('select'));
      me.ai.providers.forEach(function (p) { var o = el('option', null, names[p] || p); o.value = p; provider.appendChild(o); });
      provider.value = ownAi.provider || me.ai.providers[0];
      var key = field(own, 'API key', el('input'));
      key.type = 'password';
      key.autocomplete = 'off';
      key.value = ownAi.key;
      var model = field(own, 'Model', el('input'));
      var known = el('datalist');
      known.id = 'jwModels';
      model.setAttribute('list', 'jwModels');
      model.value = ownAi.model;
      own.appendChild(known);
      var remember = function () { ownAi = { provider: provider.value, key: key.value.trim(), model: model.value.trim() }; return ownAi; };
      [provider, key, model].forEach(function (n) { n.addEventListener('change', remember); });
      function hint() { model.placeholder = provider.value === 'anthropic' ? 'claude-opus-5-6' : 'Load the list and pick one'; }
      provider.addEventListener('change', hint);
      hint();
      own.appendChild(press('jw-btn', 'Load models', function () {
        status.textContent = 'Loading\u2026';
        call('POST', 'Me/Ai/Models', remember()).then(function (answer) {
          status.textContent = answer.ok ? plural(answer.models.length, 'model') + ' found. Click into the model field to choose.' : answer.message;
          known.textContent = '';
          (answer.models || []).forEach(function (m) { var o = el('option'); o.value = m; known.appendChild(o); });
        }, function () { status.textContent = 'That did not work. Please try again.'; });
      }));
      var run = press('jw-btn', 'Create with my key', function () { ask(run, remember()); });
      own.appendChild(run);
    }
    body.appendChild(status);
  }

  function copyText(text) {
    // Without https the browser has no clipboard interface.
    if (navigator.clipboard && window.isSecureContext) { return navigator.clipboard.writeText(text); }
    var area = el('textarea', 'jw-hidden');
    area.value = text;
    (player ? player.node : document.body).appendChild(area);
    area.select();
    var done = document.execCommand('copy');
    area.remove();
    return done ? Promise.resolve() : Promise.reject(new Error('copy'));
  }

  /* ---------- picture to share ---------- */

  var FORMATS = { story: [1080, 1920, 'Story'], square: [1080, 1080, 'Square'], wide: [1920, 1080, 'Wide'] };
  var share = { format: 'story', name: true };

  function closeShare() {
    if (!player || !player.dialog) { return; }
    player.dialog.remove();
    player.dialog = null;
    resume();
  }

  function openShare() {
    if (!player || !player.stats || !player.stats.seconds) { return; }
    closeShare();
    closePanel();
    var box = el('div', 'jw-share');
    box.setAttribute('role', 'dialog');
    box.setAttribute('aria-modal', 'true');
    box.setAttribute('aria-label', 'Share as picture');
    var view = el('div', 'jw-share-view');
    var side = el('div', 'jw-share-side', null, el('h3', null, 'Share as picture'));
    var formats = el('div', 'jw-chips');
    var blob = null;
    var file = 'wrapped-' + player.stats.period + '.png';
    function draw() {
      Array.prototype.forEach.call(formats.children, function (n) { n.setAttribute('aria-pressed', String(n.dataset.format === share.format)); });
      paint(FORMATS[share.format][0], FORMATS[share.format][1], share.name).then(function (canvas) {
        if (!box.isConnected) { return; }
        view.textContent = '';
        canvas.setAttribute('role', 'img');
        canvas.setAttribute('aria-label', 'Preview of the picture');
        view.appendChild(canvas);
        canvas.toBlob(function (b) { blob = b; }, 'image/png');
      });
    }
    Object.keys(FORMATS).forEach(function (key) {
      var node = press('jw-chip', FORMATS[key][2], function () { share.format = key; draw(); });
      node.dataset.format = key;
      formats.appendChild(node);
    });
    side.appendChild(formats);
    if (me && me.name && player.scope === 'me') { toggle(side, 'With my name', share.name, function (on) { share.name = on; draw(); }); }
    var row = el('div', 'jw-actions');
    row.appendChild(press('jw-btn jw-btn--main', 'Download', function () {
      if (!blob) { return; }
      var link = el('a');
      link.href = URL.createObjectURL(blob);
      link.download = file;
      link.click();
      window.setTimeout(function () { URL.revokeObjectURL(link.href); }, 10000);
    }));
    if (navigator.canShare && window.File && navigator.canShare({ files: [new File([''], file, { type: 'image/png' })] })) {
      row.appendChild(press('jw-btn', 'Share', function () {
        if (blob) { navigator.share({ files: [new File([blob], file, { type: 'image/png' })] }).catch(function () {}); }
      }));
    }
    row.appendChild(press('jw-btn', 'Close', closeShare));
    side.appendChild(row);
    box.appendChild(view);
    box.appendChild(side);
    player.dialog = box;
    player.node.appendChild(box);
    draw();
    row.firstChild.focus();
    resume();
  }

  function picture(id) {
    return new Promise(function (done) {
      if (!id) { done(null); return; }
      var img = image(id, 'Primary', 900, true);
      img.onload = function () { done(img); };
      img.onerror = function () { done(null); };
      window.setTimeout(function () { done(null); }, 6000);
    });
  }

  function paint(width, height, withName) {
    var s = player.stats;
    var look = player.look;
    var design = player.design;
    var styles = window.getComputedStyle(player.node);
    var font = window.getComputedStyle(player.node.querySelector('.jw-name')).fontFamily;
    function color(name) {
      // Resolves color-mix() for the canvas.
      var probe = el('i');
      probe.style.color = 'var(' + name + ')';
      player.node.appendChild(probe);
      var value = window.getComputedStyle(probe).color;
      probe.remove();
      return value;
    }
    var c = { bg: color('--bg'), ink: color('--ink'), soft: color('--soft'), a: color('--a'), b: color('--b') };
    var weight = styles.getPropertyValue('--weight').trim() || '800';
    var best = [s.topSeries[0], s.topMovies[0], s.topSeries[1], s.topMovies[1], s.topSeries[2]].filter(function (t) { return t && t.id; }).slice(0, 3);
    return Promise.all(best.map(function (t) { return picture(t.id); })).then(function (images) {
      images = images.filter(Boolean);
      var canvas = el('canvas');
      canvas.width = width;
      canvas.height = height;
      var g = canvas.getContext('2d');
      var unit = Math.min(width, height) / 1080;
      var margin = 84 * unit;
      g.fillStyle = c.bg;
      g.fillRect(0, 0, width, height);
      [[0.95, 0.05, 0.85, c.a], [0, 0.5, 0.6, c.b], [0.9, 1, 0.6, c.b]].forEach(function (blob) {
        var r = blob[2] * Math.max(width, height) * 0.75;
        var glow = g.createRadialGradient(blob[0] * width, blob[1] * height, 0, blob[0] * width, blob[1] * height, r);
        glow.addColorStop(0, blob[3]);
        glow.addColorStop(1, 'transparent');
        g.globalAlpha = 0.42;
        g.fillStyle = glow;
        g.fillRect(0, 0, width, height);
      });
      g.globalAlpha = 1;

      function write(text, x, y, size, tone, most, strong) {
        g.font = (strong === false ? '500 ' : weight + ' ') + size * unit + 'px ' + font;
        g.fillStyle = tone;
        text = String(text);
        if (most && g.measureText(text).width > most) {
          while (text.length > 1 && g.measureText(text + '\u2026').width > most) { text = text.slice(0, -1); }
          text = text.trim() + '\u2026';
        }
        g.fillText(text, x, y);
        return g.measureText(text).width;
      }

      function posters(right, top, h) {
        images.slice().reverse().forEach(function (img, i) {
          var n = images.length - 1 - i;
          var ph = h * (1 - n * 0.14);
          var pw = ph * 2 / 3;
          g.save();
          g.translate(right - pw / 2 - n * h * 0.3, top + h / 2);
          g.rotate((2 - n * 5) * Math.PI / 180);
          g.shadowColor = 'rgba(0,0,0,.5)';
          g.shadowBlur = 50 * unit;
          g.shadowOffsetY = 20 * unit;
          g.beginPath();
          g.roundRect(-pw / 2, -ph / 2, pw, ph, 22 * unit);
          g.fillStyle = c.bg;
          g.fill();
          g.shadowColor = 'transparent';
          g.clip();
          var scale = Math.max(pw / img.width, ph / img.height);
          g.drawImage(img, -img.width * scale / 2, -img.height * scale / 2, img.width * scale, img.height * scale);
          g.restore();
        });
      }

      var tall = height > width * 1.2;
      var wide = width > height * 1.2;
      var column = wide ? width * 0.5 : width - 2 * margin;
      var heading = (withName && me && me.name && player.scope === 'me' ? me.name + ', ' : '') + s.label;
      write(me ? me.title : 'Wrapped', margin, margin + 38 * unit, 44, c.ink, column);
      write(heading, margin, margin + 92 * unit, 36, c.soft, column * (wide ? 1 : 0.6), false);
      var y;
      if (tall) { posters(width - margin, margin + 170 * unit, 640 * unit); y = 1080 * unit; } else if (wide) { posters(width - margin, height * 0.2, height * 0.6); y = 400 * unit; } else { posters(width - margin, margin, 400 * unit); y = 610 * unit; }

      var a = amount(s.seconds, look.unit);
      var value = number(a.value, a.digits);
      var size = tall ? 230 : wide ? 210 : 190;
      g.font = weight + ' ' + size * unit + 'px ' + font;
      while (g.measureText(value).width > column * 0.72 && size > 60) { size -= 8; g.font = weight + ' ' + size * unit + 'px ' + font; }
      var w = write(value, margin - 6 * unit, y, size, c.ink);
      write(a.unit, margin + w + 14 * unit, y, 52, c.a);

      y += (tall ? 110 : 90) * unit;
      var persona = (design && design.persona) || s.persona;
      if (persona && player.scope === 'me') { write(persona.title, margin, y, 54, c.a, column); y += 80 * unit; }
      var half = (column - 40 * unit) / 2;
      var lists = [['Top series', s.topSeries], ['Top movies', s.topMovies], ['Top artists', s.topArtists]].filter(function (l) { return l[1].length; }).slice(0, 2);
      if (lists.length < 2 && s.genres.length) { lists.push(['Top genres', s.genres.map(function (x) { return { title: x.name }; })]); }
      var lines = tall ? 5 : 3;
      lists.forEach(function (list, i) {
        var x = margin + i * (half + 40 * unit);
        write(list[0], x, y, 30, c.soft, half, false);
        list[1].slice(0, lines).forEach(function (t, n) { write((n + 1) + '  ' + t.title, x, y + (52 + n * 50) * unit, 36, c.ink, half); });
      });
      if (tall && s.genres.length) {
        write('Favorite genre', margin, height - margin - 50 * unit, 30, c.soft, half, false);
        write(s.genres[0].name, margin, height - margin, 44, c.ink, half);
        if (s.longestStreak && s.longestStreak.days > 1) {
          write('Longest streak', margin + half + 40 * unit, height - margin - 50 * unit, 30, c.soft, half, false);
          write(plural(s.longestStreak.days, 'day'), margin + half + 40 * unit, height - margin, 44, c.ink, half);
        }
      }
      return canvas;
    });
  }

  /* ---------- example for the settings page ---------- */

  function sample() {
    var days = {};
    var year = new Date().getFullYear();
    for (var d = 0; d < 365; d++) {
      if ((d * 7 + d % 5) % 3) {
        var at = new Date(year, 0, 1 + d, 12);
        days[year + '-' + String(at.getMonth() + 1).padStart(2, '0') + '-' + String(at.getDate()).padStart(2, '0')] = 1800 + (d * 7919) % 9000;
      }
    }
    function ranked(names, seconds) {
      return names.map(function (n, i) { return { key: n, title: n, id: null, year: 2020 - i * 7, seconds: Math.round(seconds / (i + 1.4)), count: 24 - i * 4 }; });
    }
    return {
      period: 'example', kind: 'year', label: String(year), start: year + '-01-01', end: year + '-12-31', seconds: 1512000, seriesSeconds: 1015200, movieSeconds: 410400, musicSeconds: 86400, videoSeconds: 0,
      movies: 61, episodes: 402, series: 23, songs: 310, activeDays: Object.keys(days).length, estimated: false,
      topSeries: ranked(['Harbor Lights', 'The Quiet Orbit', 'Paper Kingdoms', 'Second Winter', 'Low Tide'], 420000),
      topMovies: ranked(['Glass Mountain', 'A Fox in June', 'Northbound', 'The Last Matinee', 'Velvet Static'], 26000),
      topArtists: ranked(['Neon Orchard', 'Mila Hart', 'The Tin Foxes'], 40000), topSongs: ranked(['Slow Satellites', 'Copper Rain', 'Undertow'], 9000),
      rewatched: [], genres: [['Drama', 0.31], ['Science Fiction', 0.22], ['Comedy', 0.17], ['Crime', 0.12], ['Adventure', 0.1], ['Animation', 0.08]].map(function (g) { return { name: g[0], part: g[1], seconds: 1425600 * g[1] }; }),
      decades: [['1980s', 0.05], ['1990s', 0.12], ['2000s', 0.18], ['2010s', 0.36], ['2020s', 0.29]].map(function (g) { return { name: g[0], part: g[1], seconds: 1425600 * g[1] }; }),
      clients: [], actors: [], directors: [], hours: [60, 30, 9, 3, 1, 1, 4, 12, 18, 15, 14, 18, 25, 28, 30, 32, 40, 58, 80, 120, 170, 190, 150, 98].map(function (v) { return v * 1200; }),
      weekdays: [180, 170, 190, 200, 260, 320, 290].map(function (v) { return v * 900; }), months: [], days: days,
      busiestDay: { date: year + '-02-14', seconds: 32400, title: 'Harbor Lights', id: null, count: 11 }, binge: { date: year + '-02-14', seconds: 32400, title: 'Harbor Lights', id: null, count: 11 },
      longestStreak: { days: 19, start: year + '-10-03', end: year + '-10-21' }, first: null, last: null, oldest: null, newest: null,
      previous: { label: String(year - 1), seconds: 1220000, change: 0.239 }, comparison: { rank: 2, of: 9, average: 903600 },
      persona: { id: 'binger', emoji: '\ud83c\udf7f', title: 'The Binge Artist', text: '"Just one more" is not a promise. It is a lifestyle.' },
      badges: [{ emoji: '\ud83d\udd25', title: 'On fire', text: '19 days in a row' }, { emoji: '\ud83c\udf7f', title: 'Just one more', text: '11 episodes in one day' }, { emoji: '\ud83e\udd47', title: 'Three digits', text: '420 hours watched' }]
    };
  }

  /* ---------- button, announcement, start ---------- */

  function busy() {
    // Only the page itself, not what somebody searches for.
    var route = window.location.hash.split('?')[0];
    return /#!?\/video/.test(route) || /login|selectserver|wizard/.test(route) || !!document.querySelector('.videoPlayerContainer');
  }

  function visible(node) { return !!(node && node.offsetParent !== null); }

  function placeButton() {
    if (!me || !me.enabled || !me.button || busy() || !me.periods.length) { if (button) { button.remove(); } return; }
    if (!button) {
      button = press('headerButton headerButtonRight paper-icon-button-light jw-open', null, function () { open(); }, me.title);
      button.appendChild(icon('wrapped'));
    }
    button.classList.toggle('jw-new', !!me.announce);
    var header = document.querySelector('.skinHeader .headerRight');
    // Newer layouts and the dashboard draw their own toolbar.
    var toolbar = document.querySelector('header.MuiAppBar-root .MuiToolbar-root');
    if (visible(header)) {
      if (button.parentNode !== header) { header.insertBefore(button, header.querySelector('.headerUserButton')); }
    } else if (visible(toolbar)) {
      if (button.parentNode !== toolbar) { toolbar.insertBefore(button, toolbar.lastElementChild); }
    } else { button.remove(); }
  }

  function seen(period) { call('POST', 'Me/Seen', { period: period }).catch(function () {}); }

  function announce() {
    if (!me || !me.enabled || !me.announce || note || player || busy() || /#!?\/(dashboard|configurationpage)/.test(window.location.hash)) { return; }
    var period = me.announce;
    function done() {
      me.announce = null;
      seen(period);
      if (note) { note.remove(); note = null; }
      placeButton();
    }
    note = el('div', 'jw-note');
    note.setAttribute('role', 'status');
    dress(note, me.look, null);
    note.appendChild(el('i', 'jw-note-art', null, icon('wrapped')));
    note.appendChild(el('div', null, null, el('strong', null, 'Your ' + period + ' ' + me.title + ' is here'), el('p', null, 'See what you watched, loved and could not stop.'),
      el('div', 'jw-actions', null, press('jw-btn jw-btn--main', 'Watch now', function () { done(); open({ period: period }); }), press('jw-btn', 'Later', done))));
    document.body.appendChild(note);
  }

  /** ?wrapped or ?wrapped=2026 in the address opens the review, for links in messages. */
  function followLink() {
    var match = /[?&]wrapped(?:=([\w-]+))?(?:[&#]|$)/.exec(window.location.href);
    if (!match) { linkUsed = ''; return; }
    if (linkUsed === window.location.href || !me || !me.enabled) { return; }
    linkUsed = window.location.href;
    open({ period: match[1] });
  }

  function today() { return new Date().toDateString(); }

  /** Pages stay open for weeks. A new day can open a new year, or end the announcement of the old one. */
  function outdated() { return !player && !document.hidden && (asked.day !== today() || Date.now() - asked.at > 6 * 3600000); }

  function start() {
    var current = userId;
    asked = { day: today(), at: Date.now() };
    return call('GET', 'Me', null, { zone: ZONE }).then(function (answer) {
      if (current !== userId) { return; }
      if (me && player) { asked.at = 0; return; }   // do not change anything under an open review
      me = answer;
      if (note && !me.announce) { note.remove(); note = null; }
      placeButton();
      followLink();
      window.setTimeout(announce, 2500);
    }, function () {
      // Try again soon, for example after a restart of the server.
      window.setTimeout(function () { if (current === userId && !me) { userId = null; } }, 30000);
    });
  }

  function watch() {
    var now = signedIn() ? api().getCurrentUserId() : null;
    if (now !== userId) {
      userId = now;
      me = null;
      close();
      if (button) { button.remove(); button = null; }
      if (note) { note.remove(); note = null; }
      ownAi = { provider: '', key: '', model: '' };
      wish = '';
      if (now) { start(); }
    } else if (me) {
      if (outdated()) { start(); }
      placeButton();
      announce();
      if (note && busy()) { note.remove(); note = null; }
    }
  }

  window.addEventListener('hashchange', function () { followLink(); });

  window.__jellyfinWrapped = {
    /** Used by the settings page: the real player with made-up numbers. */
    preview: function (look) { open({ sample: true, look: look }); },
    open: function (period) { if (me && me.enabled) { open({ period: period }); } }
  };

  // The style sheet comes from the same place as this script.
  var link = el('link');
  link.rel = 'stylesheet';
  var self = document.currentScript || document.querySelector('script[src*="JellyfinWrapped/client.js"]');
  link.href = self ? self.src.replace('client.js', 'client.css') : '../JellyfinWrapped/client.css';
  document.head.appendChild(link);
  window.setInterval(watch, 1500);
  watch();
})();
