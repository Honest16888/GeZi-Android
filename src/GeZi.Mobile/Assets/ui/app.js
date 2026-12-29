/* 鸽子下载 · 移动端 UI */
'use strict';
const $ = s => document.querySelector(s);
const $$ = s => Array.from(document.querySelectorAll(s));
const KINDS = ['夸克网盘', 'UC网盘', '阿里云盘', '迅雷云盘', '百度网盘'];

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

/* ---------- 导航 ---------- */
function moveInd(a) {
  const ind = $('#navInd');
  if (!ind || !a) return;
  ind.style.transform = 'translateX(' + (a.offsetLeft + a.offsetWidth / 2 - 13) + 'px)';
}
function animPage(p) {
  p.classList.remove('hidden');
  p.style.animation = 'none';
  void p.offsetWidth;
  p.style.animation = '';
}
$$('nav a').forEach(a => a.onclick = () => {
  $$('nav a').forEach(x => x.classList.remove('on'));
  a.classList.add('on');
  $$('.page').forEach(p => p.classList.add('hidden'));
  animPage($('#page-' + a.dataset.p));
  moveInd(a);
  if (a.dataset.p === 'tasks') loadTasks();
  if (a.dataset.p === 'acct') loadAccounts();
  if (a.dataset.p === 'set') loadSettings();
  if (a.dataset.p === 'set') loadLog();
});
window.addEventListener('resize', () => moveInd($('nav a.on')));
setTimeout(() => moveInd($('nav a.on')), 60);

/* ---------- 账号条 ---------- */
async function refreshState() {
  try {
    const st = await api('/api/state');
    $('#acctbar').innerHTML = st.accounts.map(a =>
      '<span class="pill ' + (a.loggedIn ? 'on' : '') + '">' + a.name + (a.loggedIn ? ' ✓' : '') + '</span>'
    ).join('');
    window.__state = st;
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
  const has = $('#url').value.trim().length > 0;
  $('#btnClearUrl').classList.toggle('hidden', !has);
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
    const t = prompt('剪贴板不可直接读取,请粘贴分享链接:');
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
  $('#btnParse').textContent = '解析中…';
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
    $('#btnParse').textContent = '解析';
  }
};

function renderList(list) {
  entries = list || [];
  selected.clear();
  $('#listCard').classList.remove('hidden');
  $('#emptyTip').classList.toggle('hidden', entries.length > 0);
  const cur = crumbs.length ? crumbs[crumbs.length - 1].name : '根目录';
  $('#crumb').innerHTML = crumbs.length
    ? '<span class="crumb-link" id="goUp">⬆︎ 上级</span> · ' + esc(cur)
    : '根目录';
  const up = $('#goUp');
  if (up) up.onclick = goUp;

  $('#filelist').innerHTML = entries.map((e, i) => {
    const ico = e.isDir ? '📁' : '📄';
    const sz = e.isDir ? '' : fmtSize(e.size);
    return '<li class="file" data-i="' + i + '">' +
      (e.isDir ? '' : '<input type="checkbox" data-fid="' + esc(e.fid) + '">') +
      '<span class="ico">' + ico + '</span>' +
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
function esc(s) { return String(s == null ? '' : s).replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c])); }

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
  if (!cbs.length) { toast('当前目录只有文件夹,点进文件夹后才能选文件'); return; }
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
  const oldTxt = btn.textContent;
  btn.disabled = true; btn.textContent = '取链中…';
  toast('取链中，请稍候…');
  try {
    const r = await Promise.race([
      post('/api/download', { ...shareObj(), relDir, parentFid, files }),
      new Promise((_, rej) => setTimeout(() => rej(new Error('取链超时，请到设置→日志查看进度')), 75000)),
    ]);
    toast('已加入 ' + r.queued + ' 个下载任务');
    selected.clear();
    $$('#filelist input[type=checkbox]').forEach(cb => cb.checked = false);
    switchTab('tasks');
  } catch (e) { toast('加入失败：' + e.message); }
  finally { btn.disabled = false; btn.textContent = oldTxt; }
};
function switchTab(p) {
  const target = $$('nav a').find(x => x.dataset.p === p);
  $$('nav a').forEach(x => x.classList.toggle('on', x.dataset.p === p));
  $$('.page').forEach(x => x.classList.add('hidden'));
  animPage($('#page-' + p));
  if (target) moveInd(target);
  if (p === 'tasks') loadTasks();
  if (p === 'acct') loadAccounts();
}

/* ---------- 任务 ---------- */
let taskTimer;
async function loadTasks() {
  try {
    const r = await api('/api/tasks');
    const list = r.tasks || [];
    window.__tasks = list;
    $('#taskEmpty').classList.toggle('hidden', list.length > 0);
    $('#tasklist').innerHTML = list.map(t => {
      const pct = t.total > 0 ? Math.min(100, Math.round(t.done * 100 / t.total)) : 0;
      const canPause = t.state === 'Downloading' || t.state === 'Queued';
      const canResume = t.state === 'Paused';
      const canCancel = canPause || canResume;
      const canRemove = ['Completed', 'Failed', 'Cancelled', 'Cancelling'].includes(t.state);
      const vext = ['mp4','m4v','webm','mkv','flv','mov','ts','avi'];
      const isVideo = vext.includes((t.name.split('.').pop() || '').toLowerCase());
      const canPlay = isVideo && ['Downloading','Paused','Completed'].includes(t.state) && t.dest;
      const speed = t.state === 'Downloading' ? fmtSize(t.speed) + '/s' : '';
      const meta = t.total > 0 ? fmtSize(t.done) + ' / ' + fmtSize(t.total) + (speed ? ' · ' + speed : '') : (speed || '');
      return '<div class="task" data-id="' + t.id + '">' +
        '<div class="top"><span class="nm">' + esc(t.name) + '</span>' +
        '<span class="badge ' + t.state + '">' + stateName(t.state) + '</span></div>' +
        '<div class="bar"><i style="width:' + pct + '%"></i></div>' +
        '<div class="meta"><span>' + meta + '</span><span>' + pct + '%</span></div>' +
        (t.dest ? '<div class="dest" title="' + esc(t.dest) + '">📁 ' + esc(t.dest) + '</div>' : '') +
        (t.error ? '<div class="err">' + esc(t.error) + '</div>' : '') +
        '<div class="btns">' +
        (canPause ? '<button class="small" data-a="pause">暂停</button>' : '') +
        (canResume ? '<button class="small" data-a="resume">继续</button>' : '') +
        (canCancel ? '<button class="small" data-a="cancel">取消</button>' : '') +
        (canRemove ? '<button class="small" data-a="remove">移除</button>' : '') +
        (canPlay ? '<button class="small play" data-a="play">▶ 播放</button>' : '') +
        '</div></div>';
    }).join('');
    $$('#tasklist button[data-a]').forEach(b => b.onclick = async () => {
      const id = b.closest('.task').dataset.id;
      if (b.dataset.a === 'play') { openPlayer(id); return; }
      try { await post('/api/task', { id, action: b.dataset.a }); setTimeout(loadTasks, 400); }
      catch (e) { toast(e.message); }
    });
    const busy = list.some(t => ['Downloading', 'Queued', 'Paused', 'Cancelling'].includes(t.state));
    clearTimeout(taskTimer);
    if (busy && !$('#page-tasks').classList.contains('hidden')) taskTimer = setTimeout(loadTasks, 1500);
  } catch (e) { }
}
function stateName(s) {
  return { Queued: '排队中', Downloading: '下载中', Paused: '已暂停', Completed: '完成', Failed: '失败', Cancelled: '已取消', Cancelling: '取消中' }[s] || s;
}
$('#btnRefresh').onclick = loadTasks;

/* ---------- 账号 ---------- */
async function loadAccounts(st) {
  try {
    st = st || await api('/api/state');
    $('#acctCard').innerHTML = st.accounts.map(a =>
      '<div class="acct" data-k="' + a.kind + '">' +
      '<span class="ico">' + ['🕊️', '🦅', '☁️', '⚡', '🐾'][a.kind] + '</span>' +
      '<div class="mid"><b>' + a.name + '</b>' +
      '<span class="' + (a.loggedIn ? 'on' : '') + '">' +
      (a.loggedIn ? ('已登录' + (a.account ? ' · ' + esc(a.account) : '')) : '未登录') + '</span>' +
      '<span class="spd" id="spd' + a.kind + '"></span></div>' +
      '<button class="small" data-act="speed">测速</button>' +
      (st.platform === 'android'
        ? '<button class="small primary" data-act="login">登录</button>'
        : '<button class="small primary" data-act="import">导Cookie</button>') +
      (a.loggedIn ? '<button class="small" data-act="logout">退出</button>' : '') +
      '</div>'
    ).join('');
    $$('#acctCard button').forEach(b => b.onclick = async () => {
      const k = +b.closest('.acct').dataset.k;
      if (b.dataset.act === 'import') {
        const t = prompt('粘贴该网盘的 Cookie(浏览器登录后复制):');
        if (!t || !t.trim()) return;
        b.classList.add('busy');
        api('/api/account', {
          method: 'POST', headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ kind: k, cookie: t.trim() }),
        }).then(r => {
          toast(r.ok ? ('导入成功' + (r.nick ? ' · ' + r.nick : '')) : ('导入失败:' + (r.error || '校验不通过')));
          loadAccounts(); refreshState();
        }).catch(e => toast(e.message))
          .finally(() => b.classList.remove('busy'));
        return;
      }
      if (b.dataset.act === 'speed') {
        if (b.classList.contains('busy')) return;
        const el = document.getElementById('spd' + k);
        b.classList.add('busy'); b.textContent = '测速中…';
        if (el) { el.textContent = ''; el.className = 'spd'; }
        api('/api/speedtest', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ kind: k }) })
          .then(r => {
            if (!el) return;
            if (r.ok) { el.textContent = '⏱ ' + r.latencyMs + 'ms · ' + (r.kbps >= 1024 ? (r.kbps / 1024).toFixed(1) + ' MB/s' : Math.round(r.kbps) + ' KB/s'); el.className = 'spd ok'; }
            else { el.textContent = '✖ ' + (r.error || '测速失败'); el.className = 'spd err'; }
          })
          .catch(e => { if (el) { el.textContent = '✖ ' + e.message; el.className = 'spd err'; } })
          .finally(() => { b.classList.remove('busy'); b.textContent = '测速'; });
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
  if (!t || !t.dest) { toast('任务还没落盘,稍等再播'); return; }
  plId = id;
  $('#plName').textContent = t.name;
  $('#plNote').textContent = '边下边播:进度条可拖,未下到的位置会自动等待';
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
      $('#plNote').textContent = '该格式内置播放器可能不支持,可点「外部播放」';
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
$('#btnUpdateCheck').onclick = async () => {
  const b = $('#btnUpdateCheck'), msg = $('#updateMsg');
  const old = b.textContent;
  b.disabled = true; b.textContent = '检查中…';
  try {
    const r = await api('/api/update/check');
    if (!r.ok) throw new Error(r.error || '检查失败');
    if (!r.hasUpdate) { msg.className = 'info ok'; msg.textContent = '已是最新（v' + r.current + '）'; toast('已是最新版本'); return; }
    _updUrl = r.apkUrl || '';
    msg.className = 'info ok';
    msg.textContent = '发现新版本 ' + r.latest + '（当前 v' + r.current + '），点「下载更新」';
    if (!document.getElementById('btnUpdDl')) {
      const dl = document.createElement('button');
      dl.id = 'btnUpdDl'; dl.className = 'primary'; dl.textContent = '下载更新';
      msg.after(dl);
      dl.onclick = doUpdateDownload;
    }
  } catch (e) { msg.className = 'info err'; msg.textContent = '检查失败：' + e.message; }
  finally { b.disabled = false; b.textContent = old; }
};
async function doUpdateDownload() {
  let dl = document.getElementById('btnUpdDl');
  const msg = $('#updateMsg');
  const bar = document.getElementById('updBar');
  if (!dl) {
    dl = document.createElement('button');
    dl.id = 'btnUpdDl'; dl.className = 'primary'; dl.textContent = '下载更新';
    if (msg) msg.after(dl);
    dl.onclick = doUpdateDownload;
  }
  dl.disabled = true; dl.textContent = '下载中…';
  if (bar) bar.classList.remove('hidden');
  toast('开始下载，约30MB');
  const fmt = n => (n / 1048576).toFixed(1) + 'MB';
  const timer = setInterval(async () => {
    try {
      const p = await api('/api/update/progress');
      if (!p.active || !bar) return;
      bar.classList.remove('hidden');
      const pct = p.total > 0 ? Math.min(100, Math.floor(p.downloaded * 100 / p.total)) : 0;
      bar.firstElementChild.style.width = (p.total > 0 ? pct : 100) + '%';
      msg.className = 'info ok';
      msg.textContent = p.total > 0
        ? '下载中 ' + pct + '%（' + fmt(p.downloaded) + ' / ' + fmt(p.total) + '）· ' + (p.mirror || '')
        : '下载中 ' + fmt(p.downloaded) + ' · ' + (p.mirror || '');
    } catch (e) { }
  }, 800);
  try {
    const r = await Promise.race([
      post('/api/update/download', { url: _updUrl }),
      new Promise((_, rej) => setTimeout(() => rej(new Error('下载超时(近5分钟)，可查看设置→运行日志进度或稍后重试')), 290000)),
    ]);
    if (!r.ok) throw new Error(r.error || '下载失败');
    msg.className = 'info ok';
    msg.textContent = (r.usedMirror ? '下载完成（经反代）' : '下载完成（GitHub 直连）') + '，正在唤起安装…';
    const ir = await post('/api/update/install', { path: r.apkPath });
    if (!ir.ok) { msg.className = 'info err'; msg.textContent = ir.error || '安装失败'; toast(ir.error || '安装失败'); }
    else { msg.textContent = '已唤起系统安装界面，请按提示完成更新'; toast('请按系统提示完成安装'); }
  } catch (e) { msg.className = 'info err'; msg.textContent = '更新失败：' + e.message; toast('更新失败：' + e.message); }
  finally {
    clearInterval(timer);
    if (bar) bar.classList.add('hidden');
    dl.disabled = false; dl.textContent = '下载更新';
  }
}
$('#btnChlog').onclick = () => {
  const hidden = $('#chlog').classList.toggle('hidden');
  $('#btnChlog').textContent = hidden ? '展开' : '收起';
};
document.querySelectorAll('#page-set .card').forEach(card => {
  const h = card.querySelector('h3');
  if (!h || card.querySelector('#chlog')) return;
  const kids = Array.from(card.children).filter(el => el !== h);
  if (!kids.length) return;
  const body = document.createElement('div');
  body.className = 'card-body hidden';
  kids.forEach(k => body.appendChild(k));
  card.appendChild(body);
  const btn = document.createElement('button');
  btn.className = 'small'; btn.textContent = '展开';
  h.appendChild(btn);
  btn.onclick = () => { btn.textContent = body.classList.toggle('hidden') ? '展开' : '收起'; };
});
setTimeout(async () => {
  try {
    const chk = await api('/api/update/check');
    if (!chk.ok || !chk.hasUpdate) return;
    if (localStorage.getItem('gezi_skip_upd_' + chk.latest) === '1') return;
    const m = $('#updModalMsg');
    if (m) m.textContent = '发现新版本 ' + chk.latest + '（当前 v' + chk.current + '）' + (chk.notes ? ' · ' + chk.notes.slice(0, 120) : '');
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
  if (e.target && e.target.id === 'btnCopyDir') return;
  var st = window.__state;
  if (st && st.outDir) copyText(st.outDir);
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
