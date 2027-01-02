/* 鸽子下载 · 移动端 UI */
'use strict';
const $ = s => document.querySelector(s);
const $$ = s => Array.from(document.querySelectorAll(s));
const KINDS = ['夸克网盘', 'UC网盘', '阿里云盘', '迅雷云盘', '百度网盘', '115网盘'];
const ACCT_MARK = ['夸', 'UC', '阿', '迅', '百', '115'];
const icon = name => '<svg class="ic" aria-hidden="true"><use href="#i-' + name + '"></use></svg>';

let share = null;          // {kind,shareId,passcode,rawUrl,startFid}
let entries = [];          // 当前目录
let crumbs = [];           // 路径栈 [{fid,name}]
let selected = new Set();  // 选中的 fid
let parseBusy = false;

async function api(path, opt) {
  const r = await fetch(path, opt);
  const j = await r.json().catch(() => ({}));
  if (j.error) throw new Error(j.error);
  return j;
}
function post(path, body) {
  return api(path, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body || {}) });
}
let toastTimer;
function toast(msg) {
  const t = $('#toast');
  t.textContent = msg;
  t.classList.add('show');
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => t.classList.remove('show'), 2200);
}
function fmtSize(n) {
  if (!n && n !== 0) return '';
  if (n < 1024) return n + ' B';
  const u = ['KB', 'MB', 'GB', 'TB'];
  let i = -1;
  do { n /= 1024; i++; } while (n >= 1024 && i < u.length - 1);
  return n.toFixed(n >= 10 ? 0 : 1) + ' ' + u[i];
}
function esc(s) {
  return String(s == null ? '' : s).replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
}

/* ---------- 莫奈取色：壁纸 (Android 12+) / 图片 → Material You 配色 ---------- */
const COLOR_KEY = 'gezi_color';          // default | wallpaper | image
const SEED_KEY = 'gezi_monet_seed';      // 图片取色得到的种子色 (ARGB 无符号十进制)
const CACHE_KEY = 'gezi_monet_cache';    // 已算好的 CSS 变量缓存 { light, dark }，供首屏脚本防闪
const MONET_VARS = ['--acc', '--acc-ink', '--acc-press', '--acc-soft', '--acc-soft-2', '--acc-ring', '--acc-shadow', '--sel', '--glass-pill-bg'];
let monetVars = null;
try {
  const c = localStorage.getItem(CACHE_KEY);
  if (c) { const j = JSON.parse(c); if (j && j.light && j.dark) monetVars = j; }
} catch (e) { }
let monetPickPending = false;

function colorMode() {
  try { const v = localStorage.getItem(COLOR_KEY); return (v === 'wallpaper' || v === 'image') ? v : 'default'; }
  catch (e) { return 'default'; }
}
function supportsWallpaper() {
  try {
    if (!(window.GeZiTheme && window.GeZiTheme.apiLevel && window.GeZiTheme.wallpaperSeed)) return false;
    return parseInt(window.GeZiTheme.apiLevel(), 10) >= 31;
  } catch (e) { return false; }
}
function supportsNativePick() {
  try { return !!(window.GeZiTheme && window.GeZiTheme.pickImage); } catch (e) { return false; }
}
function effectiveColorMode() {
  const m = colorMode();
  return (m === 'wallpaper' && !supportsWallpaper()) ? 'default' : m;
}
function monetRgba(hex, a) {
  const n = parseInt(String(hex).slice(1), 16);
  return 'rgba(' + ((n >> 16) & 255) + ',' + ((n >> 8) & 255) + ',' + (n & 255) + ',' + a + ')';
}
function buildMonetVars(seed) {
  if (!window.GeZiMonet || !seed) return null;
  try {
    const G = window.GeZiMonet;
    const th = G.themeFromSourceColor(seed >>> 0);
    function one(scheme, dark) {
      const acc = G.hexFromArgb(scheme.primary);
      return {
        '--acc': acc,
        '--acc-ink': G.hexFromArgb(scheme.onPrimary),
        '--acc-press': G.hexFromArgb(th.palettes.primary.tone(dark ? 90 : 30)),
        '--acc-soft': monetRgba(acc, dark ? 0.14 : 0.10),
        '--acc-soft-2': monetRgba(acc, dark ? 0.12 : 0.10),
        '--acc-ring': monetRgba(acc, 0.18),
        '--acc-shadow': monetRgba(acc, dark ? 0.22 : 0.18),
        '--sel': monetRgba(acc, dark ? 0.35 : 0.22),
        // 底栏选中胶囊：M3 导航栏用 secondaryContainer 作指示器底色，比单纯换掉蓝色更有层次
        '--glass-pill-bg': dark ? monetRgba(G.hexFromArgb(scheme.secondaryContainer), 0.62) : G.hexFromArgb(scheme.secondaryContainer)
      };
    }
    return { light: one(th.schemes.light, false), dark: one(th.schemes.dark, true) };
  } catch (e) { return null; }
}
function applyMonetVars() {
  const root = document.documentElement;
  const vars = (effectiveColorMode() !== 'default' && monetVars) ? monetVars[resolvedTheme()] : null;
  for (let i = 0; i < MONET_VARS.length; i++) {
    const k = MONET_VARS[i];
    if (vars && vars[k]) root.style.setProperty(k, vars[k]);
    else root.style.removeProperty(k);
  }
}
function saveMonetVars(vars) {
  monetVars = vars;
  try {
    if (vars) localStorage.setItem(CACHE_KEY, JSON.stringify(vars));
    else localStorage.removeItem(CACHE_KEY);
  } catch (e) { }
  applyMonetVars();
}
function updateColorUi() {
  const mode = effectiveColorMode();
  $$('#colorSeg .seg-btn').forEach(b => {
    const on = b.dataset.colorMode === mode;
    b.setAttribute('aria-checked', on ? 'true' : 'false');
    b.setAttribute('tabindex', on ? '0' : '-1');
  });
  const wb = document.querySelector('#colorSeg .seg-btn[data-color-mode="wallpaper"]');
  if (wb) wb.classList.toggle('hidden', !supportsWallpaper());
  const hint = document.getElementById('colorHint');
  if (hint) {
    if (mode === 'wallpaper') hint.textContent = '已启用莫奈取色：跟随壁纸（Android 12+），换壁纸后自动更新';
    else if (mode === 'image') hint.textContent = '已启用莫奈取色：使用所选图片的颜色';
    else hint.textContent = '主题色：默认蓝色；莫奈取色会从壁纸（Android 12+）或图片生成整套强调色';
  }
}
function setColorMode(mode) {
  if (mode !== 'wallpaper' && mode !== 'image') mode = 'default';
  try { localStorage.setItem(COLOR_KEY, mode); } catch (e) { }
  if (mode === 'default') saveMonetVars(null);
  else applyMonetVars();
  updateColorUi();
}
function applyWallpaperMonet(showError) {
  if (!supportsWallpaper()) { if (showError) toast('当前系统不支持壁纸取色，请改用「图片取色」'); return false; }
  let seedStr = '';
  try { seedStr = window.GeZiTheme.wallpaperSeed() || ''; } catch (e) { seedStr = ''; }
  const seed = parseInt(seedStr, 10) >>> 0;
  const vars = seed ? buildMonetVars(seed) : null;
  if (!vars) { if (showError) toast('读不到壁纸颜色，请改用「图片取色」'); return false; }
  saveMonetVars(vars);
  return true;
}
function applyMonetPixels(pixels) {
  if (!window.GeZiMonet || !pixels || !pixels.length) { toast('图片取色失败'); return; }
  let seed = 0;
  try {
    const G = window.GeZiMonet;
    const q = G.QuantizerCelebi.quantize(pixels, 128);
    const top = G.Score.score(q, { desired: 1 });
    seed = top && top.length ? (top[0] >>> 0) : 0;
  } catch (e) { seed = 0; }
  const vars = seed ? buildMonetVars(seed) : null;
  if (!vars) { toast('图片取色失败'); return; }
  try { localStorage.setItem(SEED_KEY, String(seed)); } catch (e) { }
  try { localStorage.setItem(COLOR_KEY, 'image'); } catch (e) { }
  saveMonetVars(vars);
  updateColorUi();
  toast('已从图片取色');
}
window.__onMonetPixels = function (pixels) { monetPickPending = false; applyMonetPixels(pixels); };
window.__onMonetPickCancel = function () { monetPickPending = false; updateColorUi(); };
window.__refreshMonet = function () {
  const m = effectiveColorMode();
  if (m === 'wallpaper') { if (applyWallpaperMonet(false)) applyMonetVars(); }
  else if (m === 'image' && !monetVars) {
    const seed = parseInt(localStorage.getItem(SEED_KEY) || '0', 10) >>> 0;
    const vars = seed ? buildMonetVars(seed) : null;
    if (vars) saveMonetVars(vars);
  }
  updateColorUi();
};
function pickMonetImage() {
  if (monetPickPending) return;
  if (supportsNativePick()) {
    monetPickPending = true;
    try { window.GeZiTheme.pickImage(); } catch (e) { monetPickPending = false; toast('打开图片选择器失败'); }
    return;
  }
  const fi = document.getElementById('monetFile');
  if (fi) { fi.value = ''; fi.click(); }
  else toast('当前环境不支持选择图片');
}
function onColorModeClick(mode) {
  if (mode === 'default') { setColorMode('default'); return; }
  if (mode === 'wallpaper') {
    if (!applyWallpaperMonet(true)) { updateColorUi(); return; }
    setColorMode('wallpaper');
    toast('已启用壁纸莫奈取色');
    return;
  }
  if (mode === 'image') pickMonetImage();
}
function initMonet() {
  const m = effectiveColorMode();
  if (m !== colorMode()) setColorMode('default');
  if (m === 'image') {
    const seed = parseInt(localStorage.getItem(SEED_KEY) || '0', 10) >>> 0;
    const vars = seed ? buildMonetVars(seed) : null;
    if (vars) saveMonetVars(vars); else setColorMode('default');
  } else if (m === 'wallpaper' && supportsWallpaper()) {
    // 先用缓存里的调色板顶首屏，再异步刷新一次壁纸种子（壁纸可能已更换）
    setTimeout(function () { if (effectiveColorMode() === 'wallpaper') { if (applyWallpaperMonet(false)) applyMonetVars(); updateColorUi(); } }, 0);
  }
  $$('#colorSeg .seg-btn').forEach(b => {
    b.onclick = () => onColorModeClick(b.dataset.colorMode);
    b.onkeydown = ev => {
      if (ev.key === 'Enter' || ev.key === ' ') { ev.preventDefault(); onColorModeClick(b.dataset.colorMode); }
    };
  });
  const fi = document.getElementById('monetFile');
  if (fi) {
    fi.onchange = function () {
      const f = fi.files && fi.files[0];
      fi.value = '';
      if (!f) return;
      const url = URL.createObjectURL(f);
      const img = new Image();
      img.onload = function () {
        try {
          const iw = img.naturalWidth || img.width, ih = img.naturalHeight || img.height;
          const sc = Math.min(1, 96 / Math.max(iw, ih));
          const w = Math.max(1, Math.round(iw * sc)), h = Math.max(1, Math.round(ih * sc));
          const cv = document.createElement('canvas'); cv.width = w; cv.height = h;
          const ctx = cv.getContext('2d');
          ctx.drawImage(img, 0, 0, w, h);
          const d = ctx.getImageData(0, 0, w, h).data;
          const px = new Array(w * h);
          for (let i = 0, j = 0; i < d.length; i += 4, j++) px[j] = ((255 << 24) | (d[i] << 16) | (d[i + 1] << 8) | d[i + 2]) >>> 0;
          applyMonetPixels(px);
        } catch (e) { toast('图片取色失败'); }
        URL.revokeObjectURL(url);
      };
      img.onerror = function () { URL.revokeObjectURL(url); toast('图片读取失败'); };
      img.src = url;
    };
  }
  updateColorUi();
  applyMonetVars();
}

/* ---------- 外观主题：跟随系统（默认）/ 浅色 / 深色 ---------- */
const THEME_KEY = 'gezi_theme';
const THEME_PREFS = ['system', 'light', 'dark'];
let sysIsLight = false;
function themePref() {
  try {
    const v = localStorage.getItem(THEME_KEY);
    return (v === 'light' || v === 'dark' || v === 'system') ? v : 'system';
  } catch (e) { return 'system'; }
}
function readSystemLight() {
  try {
    // Android 宿主注入了主题桥：prefers-color-scheme 在 WebView 里跟随的是应用主题(恒 dark)，只有宿主知道系统真实深浅色
    if (window.GeZiTheme && window.GeZiTheme.systemDark) {
      const v = window.GeZiTheme.systemDark();
      return !(v === '1' || v === true || v === 1);
    }
  } catch (e) { }
  try { return !!(window.matchMedia && window.matchMedia('(prefers-color-scheme: light)').matches); }
  catch (e) { return false; }
}
function resolvedTheme() {
  const p = themePref();
  if (p === 'light' || p === 'dark') return p;
  return sysIsLight ? 'light' : 'dark';
}
let lastThemePosted = '';
function applyTheme() {
  const pref = themePref();
  const theme = resolvedTheme();
  const root = document.documentElement;
  root.dataset.themePref = pref;
  root.dataset.theme = theme;
  applyMonetVars();
  const meta = document.querySelector('meta[name="theme-color"]');
  if (meta) meta.setAttribute('content', theme === 'light' ? '#FFFFFF' : '#000000');
  $$('#themeSeg .seg-btn').forEach(b => {
    const on = b.dataset.themePref === pref;
    b.setAttribute('aria-checked', on ? 'true' : 'false');
    b.setAttribute('tabindex', on ? '0' : '-1');
  });
  const hint = document.getElementById('themeHint');
  if (hint) {
    hint.textContent = pref === 'system'
      ? ('正在跟随系统外观（当前' + (theme === 'light' ? '浅色' : '深色') + '），切换系统深色模式时自动变化')
      : ('已手动设为' + (theme === 'light' ? '浅色' : '深色') + '主题，点「跟随系统」可恢复自动切换');
  }
  const dark = theme !== 'light';
  if (lastThemePosted !== String(dark)) {
    lastThemePosted = String(dark);
    post('/api/ui/theme', { dark: dark }).catch(function () { });
  }
}
function setThemePref(pref) {
  if (THEME_PREFS.indexOf(pref) < 0) pref = 'system';
  try { localStorage.setItem(THEME_KEY, pref); } catch (e) { }
  applyTheme();
}
window.__setSystemDark = function (dark) {
  sysIsLight = !dark;
  if (themePref() === 'system') applyTheme();
};
window.__refreshTheme = function () {
  sysIsLight = readSystemLight();
  applyTheme();
};
(function initTheme() {
  sysIsLight = readSystemLight();
  applyTheme();
  try {
    const mq = window.matchMedia('(prefers-color-scheme: light)');
    const onChange = function (ev) { sysIsLight = !!ev.matches; if (themePref() === 'system') applyTheme(); };
    if (mq.addEventListener) mq.addEventListener('change', onChange);
    else if (mq.addListener) mq.addListener(onChange);
  } catch (e) { }
  $$('#themeSeg .seg-btn').forEach(b => {
    b.onclick = () => setThemePref(b.dataset.themePref);
    b.onkeydown = ev => {
      if (ev.key === 'Enter' || ev.key === ' ') { ev.preventDefault(); setThemePref(b.dataset.themePref); }
    };
  });
})();
initMonet();

/* ---------- 导航（玻璃胶囊底栏） ---------- */
function moveInd(a) {
  const ind = $('#navInd');
  const nav = $('.dock');
  if (!ind || !a || !nav) return;
  const r = a.getBoundingClientRect();
  const nr = nav.getBoundingClientRect();
  const x = r.left - nr.left - nav.clientLeft;
  ind.style.width = r.width + 'px';
  ind.style.transform = 'translateX(' + x + 'px)';
}
function animPage(p) {
  p.classList.remove('hidden');
  p.style.animation = 'none';
  void p.offsetWidth;
  p.style.animation = '';
}
function selectTab(p) {
  const target = $$('nav a').find(x => x.dataset.p === p);
  $$('nav a').forEach(x => {
    const on = x.dataset.p === p;
    x.classList.toggle('on', on);
    x.setAttribute('aria-selected', on ? 'true' : 'false');
    if (on) x.setAttribute('aria-current', 'page'); else x.removeAttribute('aria-current');
  });
  $$('.page').forEach(x => x.classList.add('hidden'));
  animPage($('#page-' + p));
  if (target) moveInd(target);
  if (p === 'tasks') loadTasks();
  if (p === 'acct') loadAccounts();
  if (p === 'set') { loadSettings(); loadLog(); }
}
function switchTab(p) { selectTab(p); }
$$('nav a').forEach(a => {
  a.onclick = () => selectTab(a.dataset.p);
  a.onkeydown = ev => {
    if (ev.key === 'Enter' || ev.key === ' ') { ev.preventDefault(); selectTab(a.dataset.p); }
  };
});
window.addEventListener('resize', () => moveInd($('nav a.on')));
window.addEventListener('load', () => moveInd($('nav a.on')));
requestAnimationFrame(() => moveInd($('nav a.on')));

/* ---------- 账号条 ---------- */
async function refreshState() {
  try {
    const st = await api('/api/state');
    $('#acctbar').innerHTML = st.accounts.map(a =>
      '<span class="pill' + (a.loggedIn ? ' on' : '') + '"><i class="dot" aria-hidden="true"></i>' + esc(a.name) + '</span>'
    ).join('');
    window.__state = st;
    try { if (st.version) $('#pillVer').textContent = 'v' + st.version; if (st.versionCode) $('#pillCode').textContent = 'versionCode ' + st.versionCode; } catch (e) { }
    var hd = document.getElementById('homeDir');
    if (hd) hd.textContent = st.outDir || '公共下载/GeZi';
    var ac = document.getElementById('acctCard');
    var ap = ac && ac.closest('.page');
    if (ap && !ap.classList.contains('hidden')) loadAccounts(st);
  } catch (e) { }
}
window.__refreshState = refreshState;

/* ---------- 解析 ---------- */
/* ---- 链接框:快捷粘贴 / 快捷清除(长按粘贴不稳的兜底) ---- */
function refreshUrlBtns() {
  const input = $('#url');
  const has = input.value.trim().length > 0;
  $('#btnClearUrl').classList.toggle('hidden', !has);
  input.classList.toggle('has-clear', has);
}
$('#url').addEventListener('input', refreshUrlBtns);
refreshUrlBtns();
$('#btnClearUrl').onclick = function () {
  $('#url').value = '';
  refreshUrlBtns();
  $('#url').focus();
};
$('#btnPasteUrl').onclick = async function () {
  let text = '';
  let unsupported = false;
  try {
    const r = await api('/api/clip');
    text = (r && r.text) || '';
    unsupported = !!(r && r.unsupported);
  } catch (e) { }
  if (!text && navigator.clipboard && navigator.clipboard.readText) {
    try { text = await navigator.clipboard.readText(); } catch (e) { }
  }
  text = (text || '').trim();
  if (!text && unsupported) {
    // Docker/NAS: 服务端与浏览器都读不到剪贴板 → 手动粘贴兜底
    const t = prompt('剪贴板不可直接读取，请粘贴分享链接：');
    if (t) text = t.trim();
  }
  if (!text) { toast('剪贴板是空的'); return; }
  $('#url').value = text;
  refreshUrlBtns();
  toast('已粘贴');
};

$('#btnParse').onclick = async () => {
  if (parseBusy) return;
  const url = $('#url').value.trim();
  if (!url) { toast('请粘贴分享链接'); return; }
  parseBusy = true;
  if (document.activeElement && document.activeElement.blur) document.activeElement.blur();
  const parseLbl = $('#btnParse .lbl');
  const parseBtn = $('#btnParse');
  parseBtn.classList.add('is-busy');
  parseLbl.textContent = '解析中…';
  $('#parseInfo').className = 'info';
  $('#parseInfo').textContent = '正在探测分享…';
  try {
    const r = await post('/api/parse', { url, passcode: $('#pwd').value.trim() });
    if (r.status !== 'Alive') {
      $('#parseInfo').className = 'info err';
      $('#parseInfo').textContent = '链接状态：' + r.status + (r.reason ? ' — ' + r.reason : '');
      $('#listCard').classList.add('hidden');
      return;
    }
    share = r.share;
    crumbs = [];
    selected.clear();
    $('#parseInfo').className = 'info ok';
    $('#parseInfo').textContent = '解析成功（' + KINDS[share.kind] + '），共 ' + r.entries.length + ' 项';
    renderList(r.entries);
  } catch (e) {
    $('#parseInfo').className = 'info err';
    $('#parseInfo').textContent = '解析失败：' + e.message;
    $('#listCard').classList.add('hidden');
  } finally {
    parseBusy = false;
    parseBtn.classList.remove('is-busy');
    parseLbl.textContent = '解析';
  }
};

function renderList(list) {
  entries = list || [];
  selected.clear();
  $('#listCard').classList.remove('hidden');
  $('#emptyTip').classList.toggle('hidden', entries.length > 0);
  const cur = crumbs.length ? crumbs[crumbs.length - 1].name : '根目录';
  const crumb = $('#crumb');
  if (crumbs.length) {
    crumb.innerHTML = '<button class="crumb-up" id="goUp" type="button">' + icon('caret-left') + '上级</button>' +
      '<span class="crumb-sep info-sep">/</span><span class="crumb-cur">' + esc(cur) + '</span>';
    const up = $('#goUp');
    if (up) up.onclick = goUp;
  } else {
    crumb.innerHTML = '<span class="crumb-cur">根目录</span>';
  }

  $('#filelist').innerHTML = entries.map((e, i) => {
    const ico = e.isDir ? 'folder' : 'file';
    const sz = e.isDir ? '' : fmtSize(e.size);
    return '<li class="file" data-i="' + i + '">' +
      (e.isDir ? '' : '<input type="checkbox" class="cb" data-fid="' + esc(e.fid) + '" aria-label="选择 ' + esc(e.name) + '">') +
      '<span class="file-ico" aria-hidden="true">' + icon(ico) + '</span>' +
      '<span class="nm">' + esc(e.name) + '</span>' +
      '<span class="sz">' + sz + '</span></li>';
  }).join('');

  $$('#filelist li.file').forEach(li => {
    const e = entries[+li.dataset.i];
    li.onclick = ev => {
      if (e.isDir) { openDir(e); return; }
      const cb = li.querySelector('input');
      if (ev.target !== cb) cb.checked = !cb.checked;
      if (cb.checked) selected.add(e.fid); else selected.delete(e.fid);
    };
  });
}

async function openDir(e) {
  try {
    const r = await post('/api/list', { ...shareObj(), parentFid: e.fid });
    crumbs.push({ fid: e.fid, name: e.name });
    renderList(r.entries);
  } catch (err) { toast('打开失败：' + err.message); }
}
async function goUp() {
  crumbs.pop();
  const parent = crumbs.length ? crumbs[crumbs.length - 1].fid : null;
  try {
    const r = await post('/api/list', { ...shareObj(), parentFid: parent });
    renderList(r.entries);
  } catch (err) { toast('返回失败：' + err.message); }
}
function shareObj() {
  return { kind: share.kind, shareId: share.shareId, passcode: share.passcode, rawUrl: share.rawUrl, startFid: share.startFid };
}

$('#btnAll').onclick = () => {
  const cbs = $$('#filelist input[type=checkbox]');
  if (!cbs.length) { toast('当前目录只有文件夹，点进文件夹后才能选文件'); return; }
  cbs.forEach(cb => { cb.checked = true; selected.add(cb.dataset.fid); });
  toast('已选中 ' + selected.size + ' 个文件');
};
$('#btnNone').onclick = () => {
  const cbs = $$('#filelist input[type=checkbox]');
  const had = cbs.some(cb => cb.checked) || selected.size > 0;
  cbs.forEach(cb => cb.checked = false);
  selected.clear();
  toast(had ? '已清空选择' : '当前没有选中的文件');
};

$('#btnDownload').onclick = async () => {
  if (!share) { toast('先解析链接'); return; }
  const files = entries.filter(e => !e.isDir && selected.has(e.fid))
    .map(e => ({ fid: e.fid, name: e.name, size: e.size, md5: e.md5, sha1: e.sha1, sha256: e.sha256, token: e.token }));
  if (!files.length) { toast('请勾选文件'); return; }
  const relDir = crumbs.map(c => c.name).join('/');
  const parentFid = crumbs.length ? crumbs[crumbs.length - 1].fid : '';
  const btn = $('#btnDownload');
  const lbl = btn.querySelector('.lbl');
  const oldTxt = lbl.textContent;
  btn.disabled = true;
  lbl.textContent = '取链中…';
  toast('取链中，请稍候…');
  try {
    const r = await Promise.race([
      post('/api/download', { ...shareObj(), relDir, parentFid, files }),
      new Promise((_, rej) => setTimeout(() => rej(new Error('取链超时，请到设置 → 日志查看进度')), 75000)),
    ]);
    toast('已加入 ' + r.queued + ' 个下载任务');
    selected.clear();
    $$('#filelist input[type=checkbox]').forEach(cb => cb.checked = false);
    switchTab('tasks');
  } catch (e) { toast('加入失败：' + e.message); }
  finally { btn.disabled = false; lbl.textContent = oldTxt; }
};

/* ---------- 任务 ---------- */
let taskTimer;
let taskActionPending = 0;

function stateName(s) {
  return { Queued: '排队中', Downloading: '下载中', Paused: '已暂停', Completed: '完成', Failed: '失败', Cancelled: '已取消', Cancelling: '取消中' }[s] || s;
}

function taskHtml(t) {
  const pct = t.total > 0 ? Math.min(100, Math.round(t.done * 100 / t.total)) : 0;
  const canPause = t.state === 'Downloading' || t.state === 'Queued';
  const canResume = t.state === 'Paused';
  const canCancel = canPause || canResume;
  const canRemove = ['Completed', 'Failed', 'Cancelled', 'Cancelling'].includes(t.state);
  const vext = ['mp4', 'm4v', 'webm', 'mkv', 'flv', 'mov', 'ts', 'avi'];
  const isVideo = vext.includes((t.name.split('.').pop() || '').toLowerCase());
  const canPlay = isVideo && ['Downloading', 'Paused', 'Completed'].includes(t.state) && t.dest;
  const speed = t.state === 'Downloading' ? fmtSize(t.speed) + '/s' : '';
  const meta = t.total > 0 ? fmtSize(t.done) + ' / ' + fmtSize(t.total) + (speed ? ' · ' + speed : '') : (speed || '');
  return '<li class="task" data-id="' + esc(t.id) + '" data-state="' + esc(t.state) + '">' +
    '<div class="task-head"><span class="task-name">' + esc(t.name) + '</span>' +
    '<span class="badge ' + esc(t.state) + '">' + stateName(t.state) + '</span></div>' +
    '<div class="bar" role="progressbar" aria-valuemin="0" aria-valuemax="100" aria-valuenow="' + pct + '"><i style="transform:scaleX(' + (pct / 100) + ')"></i></div>' +
    '<div class="task-meta"><span>' + meta + '</span><span class="pct">' + pct + '%</span></div>' +
    (t.dest ? '<div class="dest" title="' + esc(t.dest) + '">' + icon('folder-open') + '<span>' + esc(t.dest) + '</span></div>' : '') +
    (t.error ? '<div class="err">' + icon('warning-circle') + '<span>' + esc(t.error) + '</span></div>' : '') +
    '<div class="task-actions">' +
    (canPause ? '<button class="btn btn-sm btn-primary" type="button" data-a="pause">' + icon('pause') + '暂停</button>' : '') +
    (canResume ? '<button class="btn btn-sm btn-primary" type="button" data-a="resume">' + icon('play') + '继续</button>' : '') +
    (canCancel ? '<button class="btn btn-sm btn-ghost" type="button" data-a="cancel">' + icon('x') + '取消</button>' : '') +
    (canRemove ? '<button class="btn btn-sm btn-ghost btn-danger" type="button" data-a="remove">' + icon('trash') + '移除</button>' : '') +
    (canPlay ? '<button class="btn btn-sm btn-ghost" type="button" data-a="play">' + icon('play-circle') + '播放</button>' : '') +
    '</div></li>';
}

async function loadTasks() {
  clearTimeout(taskTimer);
  try {
    const r = await api('/api/tasks');
    const list = r.tasks || [];
    window.__tasks = list;
    $('#taskEmpty').classList.toggle('hidden', list.length > 0);
    $('#tasklist').innerHTML = list.map(taskHtml).join('');
    $$('#tasklist button[data-a]').forEach(b => b.onclick = () => onTaskButton(b));
    const busy = list.some(t => ['Downloading', 'Queued', 'Paused', 'Cancelling'].includes(t.state));
    if (busy && taskActionPending === 0 && !$('#page-tasks').classList.contains('hidden')) taskTimer = setTimeout(loadTasks, 1500);
  } catch (e) {
    if (!$('#page-tasks').classList.contains('hidden')) taskTimer = setTimeout(loadTasks, 2500);
  }
}

/* 暂停/继续的目标态立即反映到按钮：后端同一请求内已落库，失败时用 loadTasks() 回滚成真实状态 */
function optimisticTaskToggle(btn, target) {
  const card = btn.closest('.task');
  if (!card) return;
  const badge = card.querySelector('.badge');
  if (target === 'Paused') {
    card.dataset.state = 'Paused';
    if (badge) { badge.className = 'badge Paused'; badge.textContent = '已暂停'; }
    btn.dataset.a = 'resume';
    btn.innerHTML = icon('play') + '继续';
  } else {
    card.dataset.state = 'Downloading';
    if (badge) { badge.className = 'badge Downloading'; badge.textContent = '下载中'; }
    btn.dataset.a = 'pause';
    btn.innerHTML = icon('pause') + '暂停';
  }
}

async function onTaskButton(btn) {
  const card = btn.closest('.task');
  if (!card) return;
  const id = card.dataset.id;
  const act = btn.dataset.a;
  if (act === 'play') { openPlayer(id); return; }
  if (btn.dataset.busy === '1') return;
  btn.dataset.busy = '1';
  btn.classList.add('is-busy');
  taskActionPending++;
  clearTimeout(taskTimer);
  if (act === 'pause') optimisticTaskToggle(btn, 'Paused');
  if (act === 'resume') optimisticTaskToggle(btn, 'Downloading');
  try {
    await post('/api/task', { id, action: act });
  } catch (e) {
    toast(e.message);
  } finally {
    taskActionPending--;
    await loadTasks();
    // 列表刷新失败时按钮仍是旧节点：解除 busy，避免永久点不动
    if (btn.isConnected) { btn.classList.remove('is-busy'); delete btn.dataset.busy; }
  }
}

$('#btnRefresh').onclick = () => loadTasks();

/* ---------- 账号 ---------- */
async function loadAccounts(st) {
  try {
    st = st || await api('/api/state');
    $('#acctCard').innerHTML = st.accounts.map(a =>
      '<div class="acct" data-k="' + a.kind + '">' +
      '<div class="acct-top">' +
      '<span class="acct-ico" aria-hidden="true">' + (ACCT_MARK[a.kind] || '') + '</span>' +
      '<div class="mid"><b class="acct-name">' + esc(a.name) + '</b>' +
      '<span class="status' + (a.loggedIn ? ' on' : '') + '">' +
      (a.loggedIn ? ('已登录' + (a.account ? ' · ' + esc(a.account) : '')) : '未登录') + '</span>' +
      '<span class="spd" id="spd' + a.kind + '"></span></div>' +
      '</div>' +
      '<div class="acct-actions">' +
      '<button class="btn btn-sm btn-ghost" type="button" data-act="speed">' + icon('gauge') + '<span class="lbl">测速</span></button>' +
      (st.platform === 'android' || st.platform === 'ios'
        ? '<button class="btn btn-sm btn-primary" type="button" data-act="login">' + icon('sign-in') + '<span class="lbl">登录</span></button>'
        : '<button class="btn btn-sm btn-primary" type="button" data-act="import">' + icon('cookie') + '<span class="lbl">导Cookie</span></button>') +
      (a.loggedIn ? '<button class="btn btn-sm btn-ghost btn-danger" type="button" data-act="logout">' + icon('sign-out') + '<span class="lbl">退出</span></button>' : '') +
      '</div></div>'
    ).join('');
    $$('#acctCard button').forEach(b => b.onclick = async () => {
      const k = +b.closest('.acct').dataset.k;
      if (b.dataset.act === 'import') {
        const t = prompt('粘贴该网盘的 Cookie（浏览器登录后复制）：');
        if (!t || !t.trim()) return;
        b.classList.add('is-busy');
        api('/api/account', {
          method: 'POST', headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ kind: k, cookie: t.trim() }),
        }).then(r => {
          toast(r.ok ? ('导入成功' + (r.nick ? ' · ' + r.nick : '')) : ('导入失败：' + (r.error || '校验不通过')));
          loadAccounts(); refreshState();
        }).catch(e => toast(e.message))
          .finally(() => b.classList.remove('is-busy'));
        return;
      }
      if (b.dataset.act === 'speed') {
        if (b.classList.contains('is-busy')) return;
        const el = document.getElementById('spd' + k);
        const lbl = b.querySelector('.lbl');
        b.classList.add('is-busy');
        if (lbl) lbl.textContent = '测速中…';
        if (el) { el.textContent = ''; el.className = 'spd'; }
        api('/api/speedtest', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ kind: k }) })
          .then(r => {
            if (!el) return;
            if (r.ok) {
              el.textContent = '延时 ' + r.latencyMs + 'ms · ' + (r.kbps >= 1024 ? (r.kbps / 1024).toFixed(1) + ' MB/s' : Math.round(r.kbps) + ' KB/s');
              el.className = 'spd ok';
            } else { el.textContent = r.error || '测速失败'; el.className = 'spd err'; }
          })
          .catch(e => { if (el) { el.textContent = e.message; el.className = 'spd err'; } })
          .finally(() => { b.classList.remove('is-busy'); if (lbl) lbl.textContent = '测速'; });
        return;
      }
      try {
        if (b.dataset.act === 'login') { await post('/api/login', { kind: k }); toast('已打开登录页'); }
        else { await api('/api/account', { method: 'DELETE', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ kind: k }) }); toast('已退出'); loadAccounts(); refreshState(); }
      } catch (e) { toast(e.message); }
    });
  } catch (e) { toast('加载失败'); }
}

/* ---------- 边下边播播放器 ---------- */
let plId = null;
function openPlayer(id) {
  const t = (window.__tasks || []).find(x => x.id === id);
  if (!t || !t.dest) { toast('任务还没落盘，稍等再播'); return; }
  plId = id;
  $('#plName').textContent = t.name;
  $('#plNote').textContent = '边下边播：进度条可拖，未下到的位置会自动等待';
  const v = $('#player');
  v.src = '/api/stream/' + id;
  $('#playerOv').classList.remove('hidden');
  const p = v.play();
  if (p && p.catch) p.catch(function () { $('#plNote').textContent = '点播放键开始'; });
}
function closePlayer() {
  const v = $('#player');
  try { v.pause(); v.removeAttribute('src'); v.load(); } catch (e) {}
  $('#playerOv').classList.add('hidden');
  if (plId) post('/api/priority', { id: plId, off: -1 }).catch(function () {});
  plId = null;
}
function seekPriority() {
  if (!plId) return;
  const v = $('#player');
  const t = (window.__tasks || []).find(x => x.id === plId);
  if (!t || !t.total || !v.duration) return;
  const off = Math.floor(v.currentTime / v.duration * t.total);
  post('/api/priority', { id: plId, off }).catch(function () {});
}
document.getElementById('plClose').onclick = closePlayer;
document.getElementById('plExt').onclick = function () {
  if (!plId) return;
  post('/api/open', { id: plId }).then(function (r) {
    if (r && r.error) { toast(r.error); return; }
    if (r && r.url) window.open(r.url, '_blank');   // headless: 浏览器新标签播放
  }).catch(function (e) { toast(e.message); });
};
(function () {
  const v = document.getElementById('player');
  let lastSeek = 0;
  v.addEventListener('seeked', function () {
    const now = Date.now();
    if (now - lastSeek > 800) { lastSeek = now; seekPriority(); }
  });
  v.addEventListener('timeupdate', function () {
    const now = Date.now();
    if (now - lastSeek > 5000) { lastSeek = now; seekPriority(); }
  });
  v.addEventListener('error', function () {
    if (!$('#playerOv').classList.contains('hidden'))
      $('#plNote').textContent = '该格式内置播放器可能不支持，可点「外部播放」';
  });
})();

/* ---------- 设置 ---------- */
async function loadSettings() {
  try {
    const s = await api('/api/settings');
    $('#setOutDir').value = s.outDir || '';
    $('#setConc').value = s.concurrentTasks || 2;
    $('#setQ').value = s.threadsQuark || 64;
    $('#setU').value = s.threadsUc || 64;
    $('#setA').value = s.threadsAliyun || 32;
    $('#setX').value = s.threadsXunlei || 16;
    $('#setB').value = s.threadsBaidu || 16;
    $('#set115').value = s.threads115 || 32;
    $('#setStrict').checked = !!s.strictVerify;
    $('#setMirror').value = s.updateMirror || '';
  } catch (e) { }
}
$('#btnSaveSet').onclick = async () => {
  try {
    await post('/api/settings', {
      outDir: $('#setOutDir').value.trim(),
      concurrentTasks: +$('#setConc').value || 2,
      threadsQuark: +$('#setQ').value || 64,
      threadsUc: +$('#setU').value || 64,
      threadsAliyun: +$('#setA').value || 32,
      threadsXunlei: +$('#setX').value || 16,
      threadsBaidu: +$('#setB').value || 16,
      threads115: +$('#set115').value || 32,
      strictVerify: $('#setStrict').checked,
      updateMirror: $('#setMirror').value.trim(),
    });
    $('#setMsg').className = 'info ok';
    $('#setMsg').textContent = '已保存（新任务生效）';
    toast('设置已保存');
  } catch (e) {
    $('#setMsg').className = 'info err';
    $('#setMsg').textContent = e.message;
  }
};
let _updUrl = '';
function makeUpdateBtn() {
  const dl = document.createElement('button');
  dl.id = 'btnUpdDl';
  dl.type = 'button';
  dl.className = 'btn btn-primary btn-block';
  dl.innerHTML = icon('cloud-arrow-down') + '<span class="lbl">下载更新</span>';
  dl.onclick = doUpdateDownload;
  return dl;
}
$('#btnUpdateCheck').onclick = async () => {
  const b = $('#btnUpdateCheck'), lbl = b.querySelector('.lbl'), msg = $('#updateMsg');
  const old = lbl.textContent;
  b.disabled = true; lbl.textContent = '检查中…';
  try {
    const r = await api('/api/update/check');
    if (!r.ok) throw new Error(r.error || '检查失败');
    if (!r.hasUpdate) { msg.className = 'info ok'; msg.textContent = '已是最新（v' + r.current + '）'; toast('已是最新版本'); return; }
    _updUrl = r.apkUrl || '';
    msg.className = 'info ok';
    msg.textContent = '发现新版本 ' + r.latest + '（当前 v' + r.current + '），点「下载更新」';
    if (!document.getElementById('btnUpdDl')) msg.after(makeUpdateBtn());
  } catch (e) { msg.className = 'info err'; msg.textContent = '检查失败：' + e.message; }
  finally { b.disabled = false; lbl.textContent = old; }
};
async function doUpdateDownload() {
  let dl = document.getElementById('btnUpdDl');
  const msg = $('#updateMsg');
  const bar = document.getElementById('updBar');
  if (!dl) { dl = makeUpdateBtn(); if (msg) msg.after(dl); }
  const lbl = dl.querySelector('.lbl');
  dl.disabled = true; lbl.textContent = '下载中…';
  if (bar) bar.classList.remove('hidden');
  toast('开始下载，约30MB');
  const fmt = n => (n / 1048576).toFixed(1) + 'MB';
  const timer = setInterval(async () => {
    try {
      const p = await api('/api/update/progress');
      if (!p.active || !bar) return;
      bar.classList.remove('hidden');
      const pct = p.total > 0 ? Math.min(100, Math.floor(p.downloaded * 100 / p.total)) : 0;
      bar.firstElementChild.style.transform = 'scaleX(' + (p.total > 0 ? pct / 100 : 1) + ')';
      msg.className = 'info ok';
      msg.textContent = p.total > 0
        ? '下载中 ' + pct + '%（' + fmt(p.downloaded) + ' / ' + fmt(p.total) + '）· ' + (p.mirror || '')
        : '下载中 ' + fmt(p.downloaded) + ' · ' + (p.mirror || '');
    } catch (e) { }
  }, 800);
  try {
    const r = await Promise.race([
      post('/api/update/download', { url: _updUrl }),
      new Promise((_, rej) => setTimeout(() => rej(new Error('下载超时(近5分钟)，可查看设置 → 运行日志进度或稍后重试')), 290000)),
    ]);
    if (!r.ok) throw new Error(r.error || '下载失败');
    msg.className = 'info ok';
    msg.textContent = (r.usedMirror && r.usedMirror.indexOf('https://github.com/') !== 0 ? '下载完成（经反代）' : '下载完成（GitHub 直连）') + '，正在唤起安装…';
    const ir = await post('/api/update/install', { path: r.apkPath });
    if (!ir.ok) { msg.className = 'info err'; msg.textContent = ir.error || '安装失败'; toast(ir.error || '安装失败'); }
    else { msg.textContent = '已唤起系统安装界面，请按提示完成更新'; toast('请按系统提示完成安装'); }
  } catch (e) { msg.className = 'info err'; msg.textContent = '更新失败：' + e.message; toast('更新失败：' + e.message); }
  finally {
    clearInterval(timer);
    if (bar) bar.classList.add('hidden');
    dl.disabled = false; lbl.textContent = '下载更新';
  }
}
$('#btnChlog').onclick = () => {
  const hidden = $('#chlog').classList.toggle('hidden');
  const b = $('#btnChlog');
  b.setAttribute('aria-expanded', String(!hidden));
  const lbl = b.querySelector('.lbl');
  if (lbl) lbl.textContent = hidden ? '展开' : '收起';
};
/* 设置卡片折叠：保留既有「全卡片折叠」，换成带旋转箭头的折叠按钮 */
document.querySelectorAll('#page-set .card').forEach(card => {
  const h = card.querySelector('h3');
  if (!h || card.querySelector('#chlog') || card.hasAttribute('data-static')) return;
  const kids = Array.from(card.children).filter(el => el !== h);
  if (!kids.length) return;
  const body = document.createElement('div');
  body.className = 'card-body hidden';
  kids.forEach(k => body.appendChild(k));
  card.appendChild(body);
  const btn = document.createElement('button');
  btn.type = 'button'; btn.className = 'acc-btn';
  btn.setAttribute('aria-expanded', 'false');
  btn.innerHTML = icon('caret-down') + '<span class="lbl">展开</span>';
  h.appendChild(btn);
  btn.onclick = () => {
    const hidden = body.classList.toggle('hidden');
    btn.setAttribute('aria-expanded', String(!hidden));
    btn.querySelector('.lbl').textContent = hidden ? '展开' : '收起';
    if (!hidden && card.id === 'logCard') loadLog();
  };
});
setTimeout(async () => {
  try {
    const chk = await api('/api/update/check');
    if (!chk.ok || !chk.hasUpdate) return;
    if (localStorage.getItem('gezi_skip_upd_' + chk.latest) === '1') return;
    const m = $('#updModalMsg');
    if (m) { const clean = String(chk.notes || '').replace(/[#*\x60>_]+/g, '').replace(/^\s*[-•]\s*/gm, ' ').replace(/\s+/g, ' ').trim(); m.textContent = '发现新版本 ' + chk.latest + '（当前 v' + chk.current + '）' + (clean ? ' · ' + clean.slice(0, 160) : ''); }
    $('#updModal').classList.remove('hidden');
    $('#btnUpdGo').onclick = () => {
      $('#updModal').classList.add('hidden');
      _updUrl = chk.apkUrl || '';
      switchTab('set');
      setTimeout(() => { doUpdateDownload(); }, 400);
    };
    $('#btnUpdLater').onclick = () => {
      $('#updModal').classList.add('hidden');
      try { localStorage.setItem('gezi_skip_upd_' + chk.latest, '1'); } catch (e) { }
    };
  } catch (e) { }
}, 4000);
async function loadLog() {
  try {
    const r = await api('/api/log');
    $('#logview').textContent = (r.lines || []).join('\n') || '（空）';
  } catch (e) { }
}
document.getElementById('btnCopyLog').onclick = async () => {
  const t = $('#logview').textContent || '';
  try {
    await navigator.clipboard.writeText(t);
    toast('日志已复制');
  } catch (e) {
    const ta = document.createElement('textarea');
    ta.value = t; document.body.appendChild(ta); ta.select();
    try { document.execCommand('copy'); toast('日志已复制'); } catch (x) { toast('复制失败'); }
    ta.remove();
  }
};

/* ---------- 首次启动：须知弹窗 ---------- */
function checkFirstLaunch() {
  // 本地缓存先判(快);后端 settings.json 为准 —— localStorage 丢失时也能恢复
  var cached = false;
  try { cached = !!localStorage.getItem('gezi_agreed'); } catch (e) {}
  if (cached) return;
  api('/api/settings').then(function (s) {
    if (s && s.agreed) {
      try { localStorage.setItem('gezi_agreed', '1'); } catch (e) {}
      return;
    }
    document.getElementById('firstLaunch').classList.remove('hidden');
  }).catch(function () {
    document.getElementById('firstLaunch').classList.remove('hidden');
  });
}
document.getElementById('btnAgree').onclick = function () {
  try { localStorage.setItem('gezi_agreed', '1'); } catch (e) {}
  api('/api/agree', { method: 'POST' }).catch(function () {});
  document.getElementById('firstLaunch').classList.add('hidden');
};

/* ---------- 复制路径 ---------- */
function copyText(t) {
  if (!t) return;
  function done() { toast('已复制: ' + t); }
  if (navigator.clipboard && navigator.clipboard.writeText) {
    navigator.clipboard.writeText(t).then(done).catch(function () { legacyCopy(t, done); });
  } else legacyCopy(t, done);
}
function legacyCopy(t, done) {
  var ta = document.createElement('textarea');
  ta.value = t; ta.style.position = 'fixed'; ta.style.opacity = '0';
  document.body.appendChild(ta); ta.select();
  try { document.execCommand('copy'); done(); } catch (e) { toast('复制失败'); }
  document.body.removeChild(ta);
}
document.getElementById('dirBar').onclick = function (e) {
  if (e.target && e.target.closest && e.target.closest('#btnCopyDir')) return;
  var st = window.__state;
  if (st && st.outDir) copyText(st.outDir);
};
document.getElementById('dirBar').onkeydown = function (e) {
  if (e.target && e.target.closest && e.target.closest('#btnCopyDir')) return;
  if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); this.click(); }
};
document.getElementById('btnCopyDir').onclick = function (e) {
  e.stopPropagation();
  var st = window.__state;
  if (st && st.outDir) copyText(st.outDir);
};

/* ---------- 隐私政策全屏页 ---------- */
function openPrivacy() {
  const v = document.getElementById('privacyView');
  v.classList.remove('hidden');
  v.scrollTop = 0;
}
function closePrivacy() {
  document.getElementById('privacyView').classList.add('hidden');
}
var _p1 = document.getElementById('btnPrivacy1');
if (_p1) _p1.onclick = function (e) { e.preventDefault(); openPrivacy(); };
var _p2 = document.getElementById('btnPrivacy2');
if (_p2) _p2.onclick = function (e) { e.preventDefault(); openPrivacy(); };
document.getElementById('btnPrivacyBack').onclick = closePrivacy;

/* ---------- 初始化 ---------- */
checkFirstLaunch();
refreshState();
setInterval(refreshState, 15000);
