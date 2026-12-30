/*
  The live chart gallery (components/Charts.astro). Every chart is generated
  from a fixed seed and ends today: nobody's usage. The shapes
  and rules follow the app's own (src/ScreenTime.App/Views and
  src/ScreenTime.App/Charting): one continuous trend line with an
  unrecorded day at zero and the days well above trend marked, even heat-map
  steps, the top eight plus Other ranked per range, the busiest hour named
  in the corner, and the phone's headline from screen-on time rather than its apps.
*/

/** The theme on show: the visitor's choice (ThemeToggle.astro), else the system's. */
function currentTheme() {
  const chosen = document.documentElement.dataset.theme;
  if (chosen === 'light' || chosen === 'dark') return chosen;
  return window.matchMedia('(prefers-color-scheme: light)').matches ? 'light' : 'dark';
}

/* ------------------------------------------------------------------ data */

function mulberry32(seed) {
  return function () {
    seed |= 0; seed = (seed + 0x6d2b79f5) | 0;
    let t = Math.imul(seed ^ (seed >>> 15), 1 | seed);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

/** The newest day with data: the visitor's own today, so the demo never looks abandoned. */
const NOW = new Date();
const END = new Date(Date.UTC(NOW.getFullYear(), NOW.getMonth(), NOW.getDate()));
const DAY_MS = 86400000;
const MIN = 60000;

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
const MONTHS_LONG = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];
const WEEKDAYS_LONG = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];
const WEEKDAYS = ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'];
/** Day first, as the app writes dates: "22 Dec", and "Tuesday, 22 December 2026" in a tooltip. */
const fmtDay = (d) => `${d.getUTCDate()} ${MONTHS[d.getUTCMonth()]}`;
const fmtDayLong = (d) => `${WEEKDAYS_LONG[d.getUTCDay()]}, ${d.getUTCDate()} ${MONTHS_LONG[d.getUTCMonth()]} ${d.getUTCFullYear()}`;
const iso = (d) => d.toISOString().slice(0, 10);

/** Milliseconds -> the app's "8h 12m", "24m 36s", "45s" (Format.SplitDuration): rounded down, a zero second part dropped. */
function dur(ms) {
  const s = Math.floor(ms / 1000);
  const h = Math.floor(s / 3600), m = Math.floor((s % 3600) / 60), sec = s % 60;
  if (h) return m ? `${h}h ${m}m` : `${h}h`;
  if (m) return sec ? `${m}m ${sec}s` : `${m}m`;
  return `${sec}s`;
}
/** The same, split for a score card: [["8","h"],["12","m"]]. */
function durParts(ms) {
  return dur(ms).split(' ').map((p) => [p.replace(/[a-z]+$/, ''), p.replace(/^\d+/, '')]);
}
const count = (n) => Math.round(n).toLocaleString('en-US');
const pct = (x) => `${(x * 100).toFixed(1)}%`;
/** 14 to "14:00": 24-hour times, as in the app. */
const hourLabel = (h) => `${String(h).padStart(2, '0')}:00`;

/*
  Two invented devices with the demo's apps (scripts/seed-demo.ts) and their
  colours. `visit` is a typical visit in minutes, which turns time into opens.
  The phone's Launcher has no brand colour, so it takes the device accent,
  as in the app.
*/
const DEVICES = {
  windows: {
    days: 300, seed: 20260923, missing: [261, 262, 263],
    total: [6.5, 10.5], // hours of active time on a working day
    apps: [
      { name: 'VS Code', color: '#0065a9', logo: 'vs-code.svg', w: 3.2, visit: 24, peak: [10, 16] },
      { name: 'Google Chrome', color: '#fcd209', logo: 'chrome.svg', w: 2.3, visit: 19 },
      { name: 'Windows Terminal', color: '#ececf1', logo: 'windows-terminal.webp', w: 1.2, visit: 17 },
      { name: 'File Explorer', color: '#ffc928', logo: 'file-explorer.webp', w: 0.7, visit: 9, kind: 'system' },
      { name: 'Spotify', color: '#1ed760', w: 0.55, visit: 15 },
      { name: 'Discord', color: '#5865f2', logo: 'discord.svg', w: 0.5, visit: 16 },
      { name: 'Word', color: '#1146ac', logo: 'word.svg', w: 0.45, visit: 15 },
      { name: 'Firefox', color: '#ff7139', w: 0.32, visit: 17 },
      { name: 'Notepad', color: '#43afcf', logo: 'notepad.svg', w: 0.28, visit: 19 },
      { name: 'VLC', color: '#f48200', logo: 'vlc.webp', w: 0.26, visit: 15 },
      { name: 'Calculator', color: null, w: 0.004, visit: 1.5, sparse: 0.05 },
      { name: 'Snipping Tool', color: null, logo: 'snipping-tool.webp', w: 0.003, visit: 1, sparse: 0.035 },
    ],
    hours: [0, 0, 0, 0, 0, 0, 0, 0, 0.1, 3.3, 5.4, 7.6, 4.1, 3.9, 7.1, 7.6, 3.3, 5.2, 1.3, 0.1, 1.2, 4.9, 3.1, 0.2],
    detail: 'VS Code',
  },
  android: {
    days: 170, seed: 20260930, missing: [],
    total: [3.6, 7.8], // hours of screen-on time
    apps: [
      { name: 'YouTube', color: '#ff0033', logo: 'youtube.webp', w: 2.1, visit: 9 },
      { name: 'WhatsApp', color: '#23b33a', logo: 'whatsapp.svg', w: 1.5, visit: 2.6 },
      { name: 'Chrome', color: '#fcd209', logo: 'chrome.svg', w: 1.0, visit: 3.5 },
      { name: 'Spotify', color: '#1ed760', w: 0.6, visit: 6 },
      { name: 'Telegram', color: '#1d93d2', logo: 'telegram.svg', w: 0.5, visit: 2.4 },
      { name: 'Gmail', color: '#ea4335', logo: 'gmail.svg', w: 0.35, visit: 1.8 },
      { name: 'Maps', color: '#34a853', logo: 'maps.svg', w: 0.3, visit: 4 },
      { name: 'Launcher', color: null, w: 0.28, visit: 0.4, home: true },
      { name: 'Duolingo', color: '#58cc02', w: 0.22, visit: 7 },
      { name: 'Calendar', color: '#4797ff', logo: 'calendar.webp', w: 0.012, visit: 0.8, sparse: 0.3 },
    ],
    hours: [0.3, 0.1, 0, 0, 0, 0, 6.7, 7.3, 11.1, 7.7, 7.9, 7.8, 9.1, 11.8, 14.8, 11.6, 9.4, 10.9, 10.8, 12.1, 15.7, 14.3, 10.6, 2],
    attributed: 0.75, // apps cover this share of screen-on, as measured
    detail: 'YouTube',
  },
};

function build(device) {
  const cfg = DEVICES[device];
  const rnd = mulberry32(cfg.seed);
  const n = cfg.days;
  const days = [];
  const apps = cfg.apps.map((a) => ({ ...a, time: [], opens: [], sessions: [] }));
  const wsum = cfg.apps.reduce((s, a) => s + a.w, 0);
  for (let i = 0; i < n; i++) {
    const date = new Date(END.getTime() - (n - 1 - i) * DAY_MS);
    if (cfg.missing.includes(i)) {
      apps.forEach((a) => { a.time.push(null); a.opens.push(null); });
      days.push({ date, total: null, unlocks: null });
      continue;
    }
    const weekend = date.getUTCDay() === 5 || date.getUTCDay() === 6;
    const hours = cfg.total[0] + rnd() * (cfg.total[1] - cfg.total[0]) - (weekend ? (device === 'windows' ? 2.5 : -1.2) : 0)
      + Math.sin((n - i) / 45) * 0.9; // a slow drift, so the months differ
    const screen = Math.max(1, hours) * 60 * MIN;
    const appShare = device === 'android' ? cfg.attributed * (0.92 + rnd() * 0.16) : 1;
    let sum = 0;
    apps.forEach((a) => {
      let t = 0;
      const used = a.sparse ? rnd() < a.sparse : rnd() < Math.min(0.97, 0.55 + a.w * 0.35);
      if (used) t = (screen * appShare * a.w / wsum) * (0.45 + rnd() * 1.1);
      a.time.push(t);
      const o = t > 0 ? Math.max(1, Math.round(t / (a.visit * MIN) * (0.7 + rnd() * 0.6))) : 0;
      a.opens.push(o);
      sum += t;
    });
    // The laptop's total IS the sum of its apps (an exclusive timeline); the
    // phone's is screen-on, which its apps cover only part of.
    days.push({ date, total: device === 'windows' ? sum : screen, apps: sum, unlocks: Math.round(38 + rnd() * 20) });
  }
  for (const a of apps) {
    a.total = a.time.reduce((s, v) => s + (v ?? 0), 0);
    a.opensTotal = a.opens.reduce((s, v) => s + (v ?? 0), 0);
    a.days = a.time.filter((v) => v > 0).length;
  }
  apps.sort((a, b) => b.total - a.total);
  const recorded = days.filter((d) => d.total !== null);
  return {
    device, cfg, days, apps, recorded,
    total: recorded.reduce((s, d) => s + d.total, 0),
    appsTotal: recorded.reduce((s, d) => s + d.apps, 0),
  };
}

const DATA = { windows: build('windows'), android: build('android') };

/* ------------------------------------------------------------------ colour */

const SUPPORTS_RELATIVE = typeof CSS !== 'undefined' && CSS.supports('color', 'oklch(from #123456 l c h)');

/** The app's ink: an app colour clamped to the theme's lightness band. */
function ink(hex) {
  if (!hex) return 'var(--accent)';
  return SUPPORTS_RELATIVE ? `oklch(from ${hex} clamp(var(--ink-lo, 0), l, var(--ink-hi, 1)) c h)` : hex;
}
const OTHER = '#4b4b55';

// The app's own ramps: AppTheme.ScopeColors, from Onyx's accents.
const HEAT = {
  dark: {
    windows: ['#131519', '#372a5b', '#4f3888', '#6d4abf', '#8b5cf6', '#b092f6'],
    android: ['#131519', '#0d5435', '#0a7e48', '#05b25f', '#00e676', '#56eba3'],
  },
  light: {
    windows: ['#e1e6ed', '#decefa', '#be9cf6', '#9d6bf2', '#7c3aed', '#5d30ae'],
    android: ['#e1e6ed', '#bfdece', '#80bc9e', '#409b6e', '#007a3d', '#075c32'],
  },
};

/* ------------------------------------------------------------------ helpers */

/** A chart is drawn at its card's real width, so one unit is one pixel and its text is the size the style says. */
const widthOf = (id, least = 640) => Math.max(least, document.getElementById(id).clientWidth);

const esc = (s) => String(s).replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));

/*
  Axes END AT THE DATA, as the app's do: the smallest
  round step that covers the peak in six ticks or fewer, so the top line sits
  just above the tallest point instead of a whole step beyond it.
*/
function timeAxis(peakMs) {
  const steps = [5, 10, 15, 20, 30, 60, 120, 180, 240, 360, 480, 600, 720, 1200, 1440, 2880, 6000, 12000, 24000];
  const peakMin = Math.max(1, peakMs / MIN);
  const step = steps.find((s) => Math.ceil(peakMin / s) <= 6) ?? Math.ceil(peakMin / 6);
  const ticks = Math.max(1, Math.ceil(peakMin / step));
  const label = (v) => (step >= 60 ? `${(v * step) / 60}h` : `${v * step}m`);
  return { max: ticks * step * MIN, ticks, label: (i) => (i === 0 ? '0' : label(i)) };
}
function countAxis(peak) {
  const raw = Math.max(1, peak) / 6;
  const p = 10 ** Math.floor(Math.log10(Math.max(1, raw)));
  const step = [1, 2, 2.5, 5, 10].map((m) => m * p).find((s) => s >= raw) ?? 10 * p;
  const ticks = Math.max(1, Math.ceil(peak / step));
  return { max: ticks * step, ticks, label: (i) => count(i * step) };
}

function grid(axis, x0, x1, y0, y1) {
  let s = '';
  for (let i = 0; i <= axis.ticks; i++) {
    const y = y1 - ((y1 - y0) * i) / axis.ticks;
    s += `<line x1="${x0}" x2="${x1}" y1="${y}" y2="${y}" stroke="var(--grid)" />`;
    s += `<text x="${x0 - 8}" y="${y + 5}" text-anchor="end">${esc(axis.label(i))}</text>`;
  }
  return s;
}

function xDates(days, x, y, every) {
  return days.map((d, i) => (i % every === every - 1
    ? `<text x="${x(i)}" y="${y}" text-anchor="middle">${fmtDay(d.date)}</text>` : '')).join('');
}

function tipRow(color, label, value) {
  return `<div class="row"><i style="background:${color}"></i>${esc(label)} <span style="margin-left:auto;padding-left:10px">${esc(value)}</span></div>`;
}

function callout(label, date, value) {
  return `<div class="chart-top"><div class="callout"><span class="callout-label">${label}</span><span class="callout-date">${esc(date)}</span><div class="callout-value">${esc(value)}</div></div></div>`;
}

/** Monotone cubic (Fritsch-Carlson) through points, as Recharts draws type="monotone". */
function curve(pts, move = true) {
  const n = pts.length;
  if (n < 2) return n ? `${move ? 'M' : 'L'}${pts[0][0]},${pts[0][1]}` : '';
  const dx = [], m = [], t = [];
  for (let i = 0; i < n - 1; i++) { dx[i] = pts[i + 1][0] - pts[i][0]; m[i] = (pts[i + 1][1] - pts[i][1]) / dx[i]; }
  t[0] = m[0]; t[n - 1] = m[n - 2];
  for (let i = 1; i < n - 1; i++) t[i] = m[i - 1] * m[i] <= 0 ? 0 : (m[i - 1] + m[i]) / 2;
  for (let i = 0; i < n - 1; i++) {
    if (m[i] === 0) { t[i] = 0; t[i + 1] = 0; continue; }
    const a = t[i] / m[i], b = t[i + 1] / m[i], h = a * a + b * b;
    if (h > 9) { const k = 3 / Math.sqrt(h); t[i] = k * a * m[i]; t[i + 1] = k * b * m[i]; }
  }
  const f = (v) => v.toFixed(1);
  let d = `${move ? 'M' : 'L'}${f(pts[0][0])},${f(pts[0][1])}`;
  for (let i = 0; i < n - 1; i++) {
    const h = dx[i] / 3;
    d += `C${f(pts[i][0] + h)},${f(pts[i][1] + h * t[i])} ${f(pts[i + 1][0] - h)},${f(pts[i + 1][1] - h * t[i + 1])} ${f(pts[i + 1][0])},${f(pts[i + 1][1])}`;
  }
  return d;
}

/** A range menu's days: 7, 30, 90, or every day for All. */
function rangeDays(id, d) {
  const v = document.getElementById(id).value;
  return v === 'all' ? d.days.length : Math.min(d.days.length, Number(v));
}

/* Which measure each Time | Opens switch shows. */
const measure = { stack: 'time', hour: 'time', top: 'time', app: 'time' };

function wireMeasure(key) {
  const el = document.querySelector(`.mini-seg[data-for="${key}"]`);
  el.innerHTML = ['time', 'opens'].map((m) =>
    `<button type="button" role="radio" data-m="${m}" aria-checked="${measure[key] === m}">${m === 'time' ? 'Time' : 'Opens'}</button>`).join('');
  el.onclick = (e) => {
    const b = e.target.closest('[data-m]');
    if (!b) return;
    measure[key] = b.dataset.m;
    drawAll();
  };
}

/* ------------------------------------------------------------------ charts */

function statCard(label, value, sub, isDur) {
  const body = isDur
    ? durParts(value).map(([n, u]) => `<span data-count="${n}">${n}</span><span class="u">${u}</span>`).join('')
    : `<span data-count="${Math.round(value)}">${count(value)}</span>`;
  return `<div class="stat"><div class="stat-label">${label}</div><div class="stat-value">${body}</div><div class="stat-sub">${esc(sub)}</div></div>`;
}

function drawStats(d) {
  const latest = d.recorded[d.recorded.length - 1];
  const n = d.recorded.length;
  const listed = d.apps.filter((a) => a.total > 0).length;
  const el = document.getElementById('v-stats');
  const note = document.getElementById('v-stats-note');
  if (d.device === 'windows') {
    note.textContent = 'Active time: the sampler\'s exclusive timeline, so the apps add up to it.';
    el.className = 'stats stats-3';
    el.innerHTML = statCard('Latest day', latest.total, fmtDay(latest.date), true)
      + statCard('Daily average', d.total / n, `over ${n} days with data`, true)
      + statCard('All', d.total, `${listed} apps`, true);
  } else {
    note.textContent = 'Screen-on time and unlocks, from screen events. Never a sum of the apps.';
    el.className = 'stats stats-6';
    const unlocks = d.recorded.reduce((s, x) => s + x.unlocks, 0);
    el.innerHTML = statCard('Latest day', latest.total, `screen on · ${fmtDay(latest.date)}`, true)
      + statCard('Daily average', d.total / n, `over ${n} days with data`, true)
      + statCard('All', d.total, `${listed} apps`, true)
      + statCard('Unlocks, latest day', latest.unlocks, 'pick-ups')
      + statCard('Unlocks per day', unlocks / n, `over ${n} days with data`)
      + statCard('All unlocks', unlocks, 'pick-ups in all history');
  }
  countUp(el.querySelectorAll('[data-count]'));
}

function countUp(nodes) {
  if (window.matchMedia('(prefers-reduced-motion: reduce)').matches) return;
  nodes.forEach((el) => {
    const to = parseFloat(el.dataset.count.replace(/,/g, ''));
    const final = el.textContent;
    const t0 = performance.now();
    const step = (t) => {
      const p = Math.min(1, (t - t0) / 900);
      const now = Math.round(to * (1 - (1 - p) ** 3));
      el.textContent = final.includes(',') ? count(now) : now;
      if (p < 1) requestAnimationFrame(step); else el.textContent = final;
    };
    requestAnimationFrame(step);
  });
}

function drawTrend(d) {
  const W = widthOf('v-trend'), H = 340, L = 60, R = 22, T = 10, B = 32;
  const days = d.days;
  const peak = d.recorded.reduce((a, b) => (b.total > a.total ? b : a));
  const axis = timeAxis(peak.total);
  const x = (i) => L + ((W - L - R) * i) / (days.length - 1);
  const y = (v) => H - B - ((H - B - T) * v) / axis.max;
  // An unrecorded day is PLOTTED at zero so the line never breaks; the data
  // keeps the null, which is what the tooltip reads.
  const pts = days.map((dd, i) => [x(i), y(dd.total ?? 0)]);
  // Days well above trend: 1.5 times the mean of the recorded days, as the
  // app's OverviewPage.TrendFactor (a day of screen time cannot pass 24 hours,
  // so the sibling's 2.5 times would never fire).
  const mean = d.total / d.recorded.length;
  const spikes = days.map((dd, i) => (dd.total !== null && dd.total > mean * 1.5
    ? `<circle cx="${x(i)}" cy="${y(dd.total)}" r="4.5" fill="var(--accent)" stroke="var(--bg-panel)" stroke-width="1.5" class="fade"/>` : '')).join('');
  const line = curve(pts);
  const area = `${line}L${x(days.length - 1)},${y(0)}L${x(0)},${y(0)}Z`;
  const w = (W - L - R) / (days.length - 1);
  const hits = days.map((dd, i) => {
    const tip = `<b>${fmtDayLong(dd.date)}</b>${dd.total === null ? 'Not recorded' : `<span style="color:var(--accent-bright);font-weight:650;font-size:var(--fs-small)">${dur(dd.total)}</span>`}`;
    return `<rect x="${x(i) - w / 2}" y="${T}" width="${w}" height="${H - B - T}" fill="transparent" data-tip="${esc(tip)}"/>`;
  }).join('');
  document.getElementById('v-trend').innerHTML =
    callout('Heaviest day', fmtDay(peak.date), dur(peak.total)) +
    `<svg viewBox="0 0 ${W} ${H}" role="img" aria-label="Daily ${d.device === 'windows' ? 'active time' : 'screen-on time'} over ${days.length} days, heaviest ${fmtDay(peak.date)} at ${dur(peak.total)}">
      <defs><linearGradient id="g-trend" x1="0" x2="0" y1="0" y2="1">
        <stop offset="0" stop-color="var(--accent)" stop-opacity="0.32"/><stop offset="1" stop-color="var(--accent)" stop-opacity="0"/>
      </linearGradient></defs>
      ${grid(axis, L, W - R, T, H - B)}
      <path d="${area}" fill="url(#g-trend)" class="fade"/>
      <path d="${line}" fill="none" stroke="var(--accent)" stroke-width="2" stroke-linejoin="round" class="fade"/>
      ${spikes}${xDates(days, x, H - 6, Math.max(1, Math.round(days.length / 10)))}${hits}
    </svg>`;
}

/** The day's biggest of several series: its name and its value. */
const topOf = (named) => named.reduce((a, b) => (b.v > a.v ? b : a), { name: '', v: 0 });

/** The legend's squares: hover one to light its days, click to keep it. */
const heatSquares = (ramp) => `<span class="hm-squares">${ramp.map((c, i) => `<button type="button" data-step="${i}" aria-pressed="false" style="background:${c}"></button>`).join('')}</span>`;

/**
 * A heat map's key, as the app's (Onyx's HeatmapKey): the lit step's days stand
 * out in every block, and the summary says how many there are and what they span.
 */
function wireHeat(el, max, fmt, root = false) {
  const cells = [...el.querySelectorAll('.hm-cell')], squares = [...el.querySelectorAll('.hm-squares button')];
  const line = el.querySelector('.hm-foot > span'), rest = line.innerHTML;
  const edge = (n) => fmt(max * (root ? (n * n) / 25 : n / 5));
  const say = (n) => {
    const count = cells.filter((c) => c.dataset.step === String(n)).length, days = `${count} ${count === 1 ? 'day' : 'days'}`;
    return n === 0 ? `${days} at ${fmt(0)}` : n === 1 ? `${days} up to ${edge(1)}` : n === 5 ? `${days} over ${edge(4)}` : `${days} between ${edge(n - 1)} and ${edge(n)}`;
  };
  let hovered = null, kept = null;
  const paint = () => {
    const lit = hovered ?? kept;
    el.classList.toggle('hm-lit', lit !== null);
    cells.forEach((c) => c.classList.toggle('on', lit !== null && c.dataset.step === String(lit)));
    squares.forEach((s, i) => { s.classList.toggle('on', i === lit); s.setAttribute('aria-pressed', String(i === kept)); });
    if (lit === null) line.innerHTML = rest;
    else line.textContent = `${say(lit)} · ${kept === lit ? 'click again to clear' : 'click to keep'}`;
  };
  const hover = (n) => { if (hovered !== n) { hovered = n; paint(); } };
  squares.forEach((s, i) => {
    s.setAttribute('aria-label', `Show the ${say(i)}`);
    s.addEventListener('pointerenter', () => hover(i));
    s.addEventListener('focus', () => { if (s.matches(':focus-visible')) hover(i); });
    s.addEventListener('blur', () => hover(null));
    s.addEventListener('click', () => { kept = kept === i ? null : i; paint(); });
  });
  el.querySelector('.hm-squares').addEventListener('pointerleave', () => hover(null));
  paint(); // a map drawn over a lit one starts unlit
}

function drawHeat(d, expanded) {
  const ramp = HEAT[currentTheme()][d.device];
  const byDate = new Map(d.days.map((x) => [x.date.getTime(), x.total]));
  const first = d.days[0].date.getTime();
  const max = Math.max(...d.recorded.map((x) => x.total));
  // EVEN steps: a day of screen time cannot pass 24 hours, so the sibling's
  // low-skewed steps would put nearly every day in the top two shades.
  const step = (v) => (v <= 0 ? 0 : Math.min(5, Math.max(1, Math.ceil((v / max) * 5))));
  const at = new Map(d.days.map((x, i) => [x.date.getTime(), i]));
  const facts = (t) => {
    const top = topOf(d.apps.map((a) => ({ name: a.name, v: a.time[at.get(t)] ?? 0 })));
    return top.v > 0 ? `<div class="row">${esc(top.name)} <span style="margin-left:auto;padding-left:10px">${dur(top.v)}</span></div>` : '';
  };
  const satOf = (t) => t - ((new Date(t).getUTCDay() + 1) % 7) * DAY_MS;

  function block(startSat, hideBefore, label) {
    let cells = '<span></span>';
    let lastMonth = -1;
    for (let w = 0; w < 26; w++) {
      const m = new Date(startSat + w * 7 * DAY_MS).getUTCMonth();
      cells += `<span class="hm-month">${m !== lastMonth ? MONTHS[m] : ''}</span>`;
      lastMonth = m;
    }
    ['Sat', 'Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri'].forEach((name, dow) => {
      cells += `<span class="hm-day">${name}</span>`;
      for (let w = 0; w < 26; w++) {
        const t = startSat + (w * 7 + dow) * DAY_MS;
        const date = new Date(t);
        const v = byDate.get(t);
        if (t > END.getTime() || t < hideBefore) cells += '<span></span>';
        else if (t < first || v === null || v === undefined) {
          cells += `<span class="hm-cell hm-none" data-tip="${esc(`<b>${fmtDayLong(date)}</b>Not recorded`)}"></span>`;
        } else {
          cells += `<span class="hm-cell fade${t === END.getTime() ? ' today' : ''}" data-step="${step(v)}" style="background:${ramp[step(v)]}" data-tip="${esc(`<b>${fmtDayLong(date)}</b><span class="tip-value">${dur(v)}</span>${facts(t)}`)}"></span>`;
        }
      }
    });
    return (label ? `<div class="hm-block-label">${label}</div>` : '')
      + `<div class="hm" role="img" aria-label="Activity heat map, ${label || 'the last 26 weeks'}">${cells}</div>`;
  }

  let html = '';
  if (!expanded) {
    html = block(satOf(END.getTime()) - 25 * 7 * DAY_MS, 0, '');
  } else {
    // From the first RECORDED day, six months to a row; the days before it
    // in its week are hidden, not outlined.
    for (let s0 = satOf(first); s0 <= END.getTime(); s0 += 26 * 7 * DAY_MS) {
      const a = new Date(Math.max(s0, first));
      const b = new Date(Math.min(s0 + (26 * 7 - 1) * DAY_MS, END.getTime()));
      html += block(s0, first, `${fmtDay(a)}${a.getUTCFullYear() === b.getUTCFullYear() ? '' : ` ${a.getUTCFullYear()}`} to ${fmtDay(b)} ${b.getUTCFullYear()}`);
    }
  }
  html += `<div class="hm-foot"><span>${dur(d.total)} across ${d.recorded.length} active days</span>
    <button type="button" class="mini-btn" id="hm-toggle" aria-expanded="${expanded}">${expanded ? 'Back to 26 weeks' : 'Expand'}</button>
    <span class="hm-scale">Less <i class="none" title="Not recorded"></i>${heatSquares(ramp)} More</span></div>`;
  const el = document.getElementById('v-heat');
  el.innerHTML = html;
  wireHeat(el, max, dur);
  el.querySelector('#hm-toggle').addEventListener('click', () => drawHeat(d, !expanded));
}

/**
 * The top eight by the chosen measure over the last `n` days, the rest folded
 * into Other: each range ranks its own, as the app does.
 */
function ranked(d, m, n = d.days.length) {
  // The phone's home screen is what you pass through between apps, not
  // something you open, so it is left out of the OPENS ranking only.
  const pool = d.apps.filter((a) => !(m === 'opens' && a.home));
  const field = m === 'time' ? 'time' : 'opens';
  const sum = (a) => a[field].slice(-n).reduce((s, v) => s + (v ?? 0), 0);
  const scored = pool.map((a) => ({ a, v: sum(a) })).sort((x, y) => y.v - x.v);
  return {
    top: scored.slice(0, 8).map((x) => x.a), rest: scored.slice(8).map((x) => x.a),
    lead: scored[0], left: d.apps.filter((a) => m === 'opens' && a.home),
  };
}

function drawStack(d) {
  const m = measure.stack;
  const W = widthOf('v-stack'), H = 340, L = 60, R = 22, T = 10, B = 32;
  const n = rangeDays('r-stack', d);
  const { top, rest, left, lead } = ranked(d, m, n);
  const field = m === 'time' ? 'time' : 'opens';
  const days = d.days.slice(-n);
  const series = top.map((a) => ({ name: a.name, color: ink(a.color), logo: a.logo, vals: a[field].slice(-n) }));
  series.push({ name: 'Other', color: OTHER, vals: days.map((_, i) => rest.reduce((s, a) => s + (a[field].slice(-n)[i] ?? 0), 0)) });
  const totals = days.map((_, i) => series.reduce((s, se) => s + (se.vals[i] ?? 0), 0));
  const axis = m === 'time' ? timeAxis(Math.max(...totals)) : countAxis(Math.max(...totals));
  const x = (i) => L + ((W - L - R) * i) / (days.length - 1);
  const y = (v) => H - B - ((H - B - T) * v) / axis.max;
  const fmtV = m === 'time' ? dur : (v) => `${count(v)} opens`;

  let layers = '';
  const base = days.map(() => 0);
  series.forEach((se) => {
    const topv = days.map((_, i) => base[i] + (se.vals[i] ?? 0));
    const up = curve(days.map((_, i) => [x(i), y(topv[i])]));
    const down = curve(days.map((_, i) => [x(i), y(base[i])]).reverse(), false);
    layers += `<path d="${up}${down}Z" fill="${se.color}" fill-opacity="0.88" stroke="${se.color}" stroke-width="1" class="fade"/>`;
    topv.forEach((v, i) => (base[i] = v));
  });
  const w = (W - L - R) / (days.length - 1);
  const hits = days.map((dd, i) => {
    const tip = dd.total === null ? `<b>${fmtDayLong(dd.date)}</b>Not recorded`
      : `<b>${fmtDayLong(dd.date)}</b>` + series.map((se) => [se, se.vals[i] ?? 0]).sort((a, b) => b[1] - a[1]).slice(0, 5)
        .map(([se, v]) => tipRow(se.color, se.name, fmtV(v))).join('');
    return `<rect x="${x(i) - w / 2}" y="${T}" width="${w}" height="${H - B - T}" fill="transparent" data-tip="${esc(tip)}"/>`;
  }).join('');
  document.getElementById('v-stack-title').textContent = 'Apps by day';
  document.getElementById('v-stack-note').textContent = left.length
    ? `${left[0].name} is left out of opens: the home screen is what you pass through between apps, not something you open.` : '';
  document.getElementById('v-stack').innerHTML =
    callout(m === 'time' ? 'Top app' : 'Most opened', lead.a.name, m === 'time' ? dur(lead.v) : `${count(lead.v)} opens`) +
    `<svg viewBox="0 0 ${W} ${H}" role="img" aria-label="${m === 'time' ? 'Time' : 'Opens'} per day by app, top eight stacked with the rest as Other">
      ${grid(axis, L, W - R, T, H - B)}${layers}${xDates(days, x, H - 6, Math.max(1, Math.round(days.length / 10)))}${hits}</svg>`;
  document.getElementById('v-stack-legend').innerHTML =
    series.map((se) => `<span>${se.logo ? logoImg(se.logo, 14) : `<i style="background:${se.color}"></i>`}${esc(se.name)}</span>`).join('');
}

/**
 * An app's logo, where the site ships one (site/public/logos): the demo apps'
 * marks, as the app draws them.
 * Generic marks only, never a real device's inventory; apps without one keep
 * their initial or colour square.
 */
function logoImg(file, size) {
  return `<img class="app-logo" src="/logos/${file}" alt="" width="${size}" height="${size}" style="width:${size}px;height:${size}px" loading="lazy" decoding="async">`;
}

/** Vertical bars, all in the accent, as the app draws them. */
function bars(vals, labels, { axis, fmtV, tipLabel, W, H = 320, L = 60, every = 1, aria }) {
  const R = 6, T = 10, B = 32;
  const slot = (W - L - R) / vals.length;
  const bw = Math.max(2, slot * 0.72);
  const y = (v) => H - B - ((H - B - T) * v) / axis.max;
  let s = grid(axis, L, W - R, T, H - B);
  vals.forEach((v, i) => {
    const bx = L + slot * i + (slot - bw) / 2;
    if (v) {
      s += `<rect class="draw" style="animation-delay:${Math.min(i * 12, 400)}ms" x="${bx}" y="${y(v)}" width="${bw}" height="${y(0) - y(v)}" rx="3"
        fill="var(--accent)" data-tip="${esc(`<b>${tipLabel(i)}</b>${fmtV(v)}`)}"/>`;
    }
    if (i % every === 0) s += `<text x="${L + slot * i + slot / 2}" y="${H - 6}" text-anchor="middle">${esc(labels[i])}</text>`;
  });
  return `<svg viewBox="0 0 ${W} ${H}" role="img" aria-label="${esc(aria)}">${s}</svg>`;
}

function drawHour(d) {
  const m = measure.hour;
  const total = m === 'time' ? d.total : d.apps.reduce((s, a) => s + (a.home ? 0 : a.opensTotal), 0);
  const shape = d.cfg.hours;
  const sum = shape.reduce((s, v) => s + v, 0);
  const vals = shape.map((v) => (total * v) / sum);
  const peakH = vals.indexOf(Math.max(...vals));
  const fmtV = m === 'time' ? dur : (v) => `${count(v)} opens`;
  document.getElementById('v-hour').innerHTML =
    callout('Busiest hour', hourLabel(peakH), fmtV(vals[peakH])) +
    bars(vals, vals.map((_, h) => hourLabel(h).slice(0, 2)), {
      axis: m === 'time' ? timeAxis(vals[peakH]) : countAxis(vals[peakH]),
      W: widthOf('v-hour'), fmtV, tipLabel: (h) => `${hourLabel(h)} to ${hourLabel((h + 1) % 24)}`,
      aria: `${m === 'time' ? 'Time' : 'Opens'} by hour of day, busiest ${hourLabel(peakH)}`,
    });
}

/**
 * Averages, never totals: each column is divided by the days RECORDED in it,
 * as the app's do.
 */
function averageColumns(id, columns, label, head) {
  const W = widthOf(id, 300), H = 300, L = 52, R = 6, T = 10, B = 32;
  const best = columns.reduce((a, b) => ((b.average ?? 0) > (a.average ?? 0) ? b : a));
  const axis = timeAxis(best.average ?? 0);
  const slot = (W - L - R) / columns.length, bw = Math.min(56, slot * 0.72);
  const y = (v) => H - B - ((H - B - T) * v) / axis.max;
  if (head) document.getElementById(head).innerHTML =
    `<span class="callout-label">Busiest month</span><span class="callout-date">${best.title.split(' ')[0]}</span><div class="callout-value">${dur(best.average ?? 0)}</div>`;
  document.getElementById(id).innerHTML = `<svg viewBox="0 0 ${W} ${H}" role="img" aria-label="${label}, highest ${best.title} at ${dur(best.average ?? 0)} a day">
    ${grid(axis, L, W - R, T, H - B)}${columns.map((c, i) => {
      const x = L + slot * i;
      const tip = c.average === null ? `<b>${c.title}</b>Not recorded`
        : `<b>${c.title}</b><span style="color:var(--accent-bright);font-weight:650;font-size:var(--fs-small)">${dur(c.average)}</span> average<div>Total ${dur(c.total)}</div><div>From ${c.from}</div>`;
      return (c.average ? `<rect class="draw" style="animation-delay:${i * 30}ms" x="${x + (slot - bw) / 2}" y="${y(c.average)}" width="${bw}" height="${y(0) - y(c.average)}" rx="3" fill="var(--accent)"/>` : '')
        // Too narrow for every label: every other one, the last always named.
        + (slot >= 38 || (columns.length - 1 - i) % 2 === 0 ? `<text x="${x + slot / 2}" y="${H - 6}" text-anchor="middle">${c.label}</text>` : '')
        + `<rect x="${x}" y="${T}" width="${slot}" height="${H - B - T}" fill="transparent" data-tip="${esc(tip)}"/>`;
    }).join('')}</svg>`;
}

function averageOf(days) {
  const total = days.reduce((s, x) => s + x.total, 0);
  return { total, average: days.length ? total / days.length : null };
}

function drawWeek(d) {
  const days = d.days.slice(-rangeDays('r-week', d)).filter((x) => x.total !== null);
  averageColumns('v-week', [6, 0, 1, 2, 3, 4, 5].map((w) => {
    const own = days.filter((x) => x.date.getUTCDay() === w);
    return { label: WEEKDAYS[w], title: WEEKDAYS_LONG[w], from: `${own.length} ${WEEKDAYS_LONG[w]}${own.length === 1 ? '' : 's'}`, ...averageOf(own) };
  }), 'Average time by day of week');
}

function drawMonth(d) {
  averageColumns('v-month', Array.from({ length: 12 }, (_, i) => {
    const first = new Date(Date.UTC(END.getUTCFullYear(), END.getUTCMonth() - 11 + i, 1));
    const own = d.recorded.filter((x) => iso(x.date).slice(0, 7) === iso(first).slice(0, 7));
    return {
      label: MONTHS[first.getUTCMonth()], title: `${MONTHS_LONG[first.getUTCMonth()]} ${first.getUTCFullYear()}`,
      from: `${own.length} day${own.length === 1 ? '' : 's'}`, ...averageOf(own),
    };
  }), 'Average time by month', 'month-callout');
}

function drawWhere(d) {
  const title = document.getElementById('v-where-title');
  const note = document.getElementById('v-where-note');
  const shade = (n) => `color-mix(in srgb, var(--text-dim) ${n}%, var(--bg-panel))`;
  let parts, centre;
  if (d.device === 'windows') {
    title.textContent = 'Where the time went';
    note.textContent = 'Every millisecond the sampler accounted for. Asleep is the absence of a measurement, so the trend never draws it.';
    const active = d.total;
    parts = [
      ['Active', active, 'var(--accent)'],
      ['Locked', active * 0.54, 'color-mix(in srgb, var(--accent) 34%, var(--bg-panel))'],
      ['Unattributed', active * 0.004, shade(55)],
      ['Asleep', d.days.length * 24 * 60 * MIN - active * 1.544, shade(28)],
    ];
    centre = [active, 'active'];
  } else {
    title.textContent = 'Attributed vs unaccounted';
    note.textContent = 'Screen-on time, and how much of it any app accounts for. The lock screen, the launcher between apps and system screens hold the rest, so the headline comes from screen events, never from adding up the apps.';
    parts = [
      ['In an app', d.appsTotal, 'var(--accent)'],
      ['Unaccounted', d.total - d.appsTotal, shade(40)],
    ];
    centre = [d.total, 'screen on'];
  }
  // A donut, as the app draws both: clockwise from twelve o'clock, a small gap
  // between slices, the headline in the centre.
  const all = parts.reduce((s, p) => s + p[1], 0);
  const R = 82, C = 2 * Math.PI * R, gap = (1.5 / 360) * C;
  let at = 0;
  const arcs = parts.map(([n, v, c]) => {
    const len = (v / all) * C;
    const s = `<circle cx="100" cy="100" r="${R}" fill="none" stroke="${c}" stroke-width="30"
      stroke-dasharray="${Math.max(0.5, len - gap)} ${C}" stroke-dashoffset="${-(at + gap / 2)}" class="fade"
      data-tip="${esc(`<b>${n}</b>${dur(v)}, ${pct(v / all)}`)}"/>`;
    at += len;
    return s;
  }).join('');
  document.getElementById('v-where').innerHTML =
    `<div class="kind-split">
      <div class="kind-donut">
        <svg viewBox="0 0 200 200" role="img" aria-label="${parts.map((p) => `${p[0]} ${pct(p[1] / all)}`).join(', ')}"><g transform="rotate(-90 100 100)">${arcs}</g></svg>
        <div class="kind-donut-centre"><b>${dur(centre[0])}</b><span>${centre[1]}</span></div>
      </div>
      <div class="kind-rows">${parts.map(([n, v, c]) =>
        `<div class="kind-row"><i style="background:${c}"></i><span class="kind-name">${n}</span><b>${dur(v)}</b><span class="kind-share">${pct(v / all)}</span></div>`).join('')}</div>
    </div>`;
}

function drawTop(d) {
  const m = measure.top;
  const W = widthOf('v-top'), L = 170, R = 26, rowH = 42, T = 4;
  const apps = ranked(d, m).top;
  const val = (a) => (m === 'time' ? a.total : a.opensTotal);
  const H = T + apps.length * rowH + 32;
  const axis = m === 'time' ? timeAxis(val(apps[0])) : countAxis(val(apps[0]));
  const x = (v) => L + ((W - L - R) * v) / axis.max;
  let s = '';
  for (let i = 0; i <= axis.ticks; i++) {
    const gx = L + ((W - L - R) * i) / axis.ticks;
    s += `<line x1="${gx}" x2="${gx}" y1="${T}" y2="${H - 28}" stroke="var(--grid)"/>`;
    s += `<text x="${gx}" y="${H - 6}" text-anchor="middle">${esc(axis.label(i))}</text>`;
  }
  const sum = d.apps.reduce((t, a) => t + val(a), 0);
  apps.forEach((a, i) => {
    const by = T + i * rowH + 8, bh = rowH - 16;
    const tip = `<b>${esc(a.name)}</b>${dur(a.total)}, ${pct(a.total / d.appsTotal)}<br>${count(a.opensTotal)} opens`;
    s += `<text x="${L - 8}" y="${by + bh / 2 + 5}" text-anchor="end">${esc(a.name)}</text>`;
    s += `<rect class="draw-x" style="animation-delay:${i * 40}ms" x="${L}" y="${by}" width="${Math.max(2, x(val(a)) - L)}" height="${bh}" rx="3" fill="${ink(a.color)}" data-tip="${esc(tip)}"/>`;
  });
  document.getElementById('v-top-title').textContent = m === 'time' ? 'Top apps' : 'Most opened';
  document.getElementById('v-top').innerHTML =
    `<svg viewBox="0 0 ${W} ${H}" role="img" aria-label="${m === 'time' ? 'Apps ranked by time' : 'Apps ranked by opens'}, ${pct(val(apps[0]) / sum)} for the first">${s}</svg>`;
}

function drawApp(d) {
  const m = measure.app;
  const app = d.apps.find((a) => a.name === d.cfg.detail);
  const span = rangeDays('r-app', d);
  const days = d.days.slice(-span);
  const vals = (m === 'time' ? app.time : app.opens).slice(-span);
  const peakI = vals.reduce((b, v, i) => ((v ?? 0) > (vals[b] ?? 0) ? i : b), 0);
  const fmtV = m === 'time' ? dur : (v) => `${count(v)} opens`;
  const visit = app.total / Math.max(1, app.opensTotal);
  document.getElementById('v-app-title').textContent = `One app, day by day: ${app.name}`;
  document.getElementById('v-app-stats').className = 'stats';
  document.getElementById('v-app-stats').innerHTML =
    statCard('Total', app.total, `across ${app.days} days`, true)
    + statCard('Opens', app.opensTotal, 'times brought to the foreground')
    + statCard('Typical session', visit * 0.86, 'median, not mean', true)
    + statCard('Longest', visit * 3.8, 'single unbroken session', true);
  document.getElementById('v-app').innerHTML =
    callout(m === 'time' ? 'Heaviest day' : 'Most opens', fmtDay(days[peakI].date), fmtV(vals[peakI])) +
    bars(vals, days.map((x) => fmtDay(x.date)), {
      axis: m === 'time' ? timeAxis(vals[peakI]) : countAxis(vals[peakI]),
      W: widthOf('v-app'), fmtV, every: Math.max(1, Math.round(span / 10)), tipLabel: (i) => fmtDayLong(days[i].date),
      aria: `${app.name}, ${m === 'time' ? 'time' : 'opens'} per day over ${span} days`,
    });
}

let showAll = false;
let tableView = 'table';
function drawTable(d) {
  // AppList.IsListed (ScreenTime.Core/View/Stack.cs): 10 minutes or more, OR 30+ opens across 5+ days.
  const listed = (a) => a.total >= 10 * MIN || (a.opensTotal >= 30 && a.days >= 5);
  const all = d.apps.filter((a) => a.total > 0);
  const main = all.filter(listed);
  const folded = all.filter((a) => !listed(a));
  const initial = (a, size = 20) => (a.logo ? logoImg(a.logo, size)
    : `<span class="initial" style="${a.color ? `color:${ink(a.color)}` : ''}">${esc(a.name[0])}</span>`);
  const badge = (a) => (a.kind ? ` <span class="badge">${a.kind}</span>` : '');
  const toggle = `<div class="view-toggle" role="group" aria-label="View">
    <button type="button" data-view="table" aria-pressed="${tableView === 'table'}">Table</button>
    <button type="button" data-view="grid" aria-pressed="${tableView === 'grid'}">Grid</button></div>`;
  const foldTime = folded.reduce((s, a) => s + a.total, 0);
  // The remaining apps open below the button, as in the app (AppsPage.List).
  const fold = folded.length ? `<div class="fold"><button type="button" class="mini-btn" id="fold-btn" aria-expanded="${showAll}">${
    showAll ? 'Show fewer apps' : `Show ${folded.length} remaining ${folded.length === 1 ? 'app' : 'apps'}`}</button>
       <span>${dur(foldTime)} between them</span></div>` : '';
  const tableRows = (apps) => apps.map((a) => `<tr><td><span class="app-cell">${initial(a)}${esc(a.name)}${badge(a)}</span></td>
        <td class="num total">${dur(a.total)}</td><td class="num">${count(a.opensTotal)}</td><td class="num">${a.days}</td></tr>`).join('');
  const cards = (apps) => `<div class="app-grid">${apps.map((a) => `<div class="app-card">${initial(a, 44)}
        <div class="app-card-name">${esc(a.name)}${badge(a)}</div>
        <div class="app-card-total">${dur(a.total)}</div>
        <div class="app-card-io"><span>${count(a.opensTotal)} opens</span></div>
        <div class="app-card-days">${a.days} active days</div></div>`).join('')}</div>`;
  const rest = showAll ? folded : [];
  const body = tableView === 'table'
    ? `<div class="table-wrap"><table><thead><tr><th>App</th><th class="num">Time</th><th class="num">Opens</th><th class="num">Days</th></tr></thead><tbody>${
      tableRows(main)}${fold && `<tr class="fold-row"><td colspan="4">${fold}</td></tr>`}${tableRows(rest)}</tbody></table></div>`
    : `${cards(main)}${fold}${rest.length ? `<div class="fold-rest">${cards(rest)}</div>` : ''}`;
  const el = document.getElementById('v-table');
  el.innerHTML = `<div class="table-bar">${toggle}</div>${body}`;
  const btn = el.querySelector('#fold-btn');
  if (btn) btn.onclick = () => {
    showAll = !showAll;
    drawTable(d);
    el.querySelector('#fold-btn').focus({ preventScroll: true });
  };
  el.querySelectorAll('[data-view]').forEach((b) => b.addEventListener('click', () => {
    tableView = b.dataset.view;
    drawTable(d);
    el.querySelector(`[data-view="${tableView}"]`).focus();
  }));
}

let device = 'windows';
function drawAll() {
  const d = DATA[device];
  ['stack', 'hour', 'top', 'app'].forEach(wireMeasure);
  drawStats(d); drawTrend(d); drawHeat(d, false); drawStack(d); drawHour(d); drawWeek(d); drawMonth(d);
  drawWhere(d); drawTop(d); drawApp(d); drawTable(d);
}

/* ------------------------------------------------------------------ wiring */

function wireTooltip() {
  const tip = document.getElementById('tip');
  const hide = () => { tip.hidden = true; };
  document.addEventListener('pointermove', (e) => {
    const t = e.target.closest && e.target.closest('[data-tip]');
    if (!t) return hide();
    tip.innerHTML = t.getAttribute('data-tip');
    tip.hidden = false;
    const r = tip.getBoundingClientRect();
    let left = e.clientX + 14, top = e.clientY + 14;
    if (left + r.width > window.innerWidth - 8) left = e.clientX - r.width - 14;
    if (top + r.height > window.innerHeight - 8) top = e.clientY - r.height - 14;
    tip.style.left = `${Math.max(8, left)}px`;
    tip.style.top = `${Math.max(8, top)}px`;
  });
  document.addEventListener('scroll', hide, { passive: true });
}

const section = document.getElementById('charts');
const bar = document.getElementById('device-bar');
const stick = () => bar.classList.toggle('stuck', bar.getBoundingClientRect().top <= parseFloat(getComputedStyle(bar).top) + 0.5);
document.addEventListener('scroll', stick, { passive: true });
const pickDevice = (b) => {
  device = b.dataset.device;
  document.querySelectorAll('#device-seg [role="radio"]').forEach((x) => x.setAttribute('aria-checked', String(x === b)));
  // The section, not just the gallery: the switch itself wears the device's accent.
  section.dataset.device = device;
  document.getElementById('gallery').dataset.device = device;
};
document.querySelectorAll('#device-seg [role="radio"]').forEach((b) => b.addEventListener('click', () => {
  // The switch works from anywhere in the gallery, and the charts above can
  // change height, so the card being read is held where it was.
  const under = bar.getBoundingClientRect().bottom;
  const reading = [...document.querySelectorAll('#gallery .viz')].find((v) => v.getBoundingClientRect().bottom > under + 80);
  const before = reading?.getBoundingClientRect().top;
  pickDevice(b);
  drawAll();
  if (reading) window.scrollBy({ top: reading.getBoundingClientRect().top - before, behavior: 'instant' });
}));
// ?device=android opens the gallery on the phone, so either view can be linked.
if (new URLSearchParams(location.search).get('device') === 'android') pickDevice(document.querySelector('#device-seg [data-device="android"]'));
document.getElementById('r-stack').addEventListener('change', () => drawStack(DATA[device]));
document.getElementById('r-week').addEventListener('change', () => drawWeek(DATA[device]));
document.getElementById('r-app').addEventListener('change', () => drawApp(DATA[device]));
// The heat-map ramp is per theme; ThemeToggle.astro says when it changes.
document.addEventListener('themechange', () => drawAll());
window.matchMedia('(prefers-color-scheme: light)').addEventListener('change', () => drawAll());
// Charts are drawn at their real width, so a new width needs new drawings.
let drawnAt = window.innerWidth, resized;
window.addEventListener('resize', () => {
  clearTimeout(resized);
  resized = setTimeout(() => { if (window.innerWidth !== drawnAt) { drawnAt = window.innerWidth; drawAll(); } }, 200);
});
wireTooltip();
drawAll();
stick();
