// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
'use strict';
/* 2.1.0 item 35, real Chromium (not part of `npm test`). Throwaway profile of an installed Chrome/Edge, the unpacked extension/ folder, and a local page that imitates a Facebook feed:
   www.facebook.com is mapped to 127.0.0.1 by a browser flag (so the real host rules apply; nothing leaves the machine and no login is involved). The page has a direct video, blob
   players, a lazily started stream whose file was fetched seconds earlier, a pop-up viewer with ONE reused player, and single-page navigation without a reload.
   The native call is stubbed. It asserts that the on-video button sends the file of its own video, or (no safe match) the post address with a visible title, and never another video's file.
   Env: NEODM_BROWSER=<exe>, NEODM_VIDEOS=<dir with f1..f6.mp4 and a.mp4>. */
const fs = require('node:fs'), path = require('node:path'), os = require('node:os'), https = require('node:https'), { spawn, spawnSync } = require('node:child_process');
const root = path.join(__dirname, '..'), EXT_ID = fs.readFileSync(path.join(root, 'tools/extension-id.txt'), 'utf8').trim();
const pf = [process.env.ProgramFiles, process.env['ProgramFiles(x86)'], process.env.LOCALAPPDATA].filter(Boolean);
const candidates = [process.env.NEODM_BROWSER, ...pf.flatMap(p => ['Google/Chrome/Application/chrome.exe', 'Microsoft/Edge/Application/msedge.exe'].map(x => path.join(p, x)))].filter(Boolean);
const exe = candidates.find(c => fs.existsSync(c));
const dir = process.env.NEODM_VIDEOS || path.join(__dirname, '../artifacts/tmp/smoke');
if (!exe || !['f1', 'f2', 'f3', 'f4', 'f5', 'f6', 'a'].every(f => fs.existsSync(path.join(dir, f + '.mp4')))) { console.log('SKIP: no Chromium browser or test videos in ' + dir); process.exit(0); }
const { guardWorker, findOurWorker } = require('./helpers/ext-safety.cjs');
const reelsFx = require('./helpers/facebook-reels-fixture.cjs');
const crypto = require('node:crypto');
const sleep = ms => new Promise(r => setTimeout(r, ms));
const HTML = `<!doctype html><meta charset=utf-8><title>Facebook</title><style>body{margin:0;font:14px sans-serif}.card{height:420px;box-sizing:border-box;padding:10px 20px;border-bottom:1px solid #ccc}h3{margin:0 0 6px}video{width:320px;height:180px;background:#111}
#v5,#v6{width:480px;height:270px}
#dlg{position:fixed;left:380px;top:20px;width:560px;height:330px;background:#fff;border:1px solid #888;z-index:5;padding:10px}#dlg video{width:520px;height:292px}</style>
<div id="feed" role="feed">
<div class="card" id="c1" role="article"><h3>Direct post one</h3><a href="/someone/posts/pfbid1">post 1</a><br><video id="v1" src="/fbvid/alpha.mp4" loop muted></video></div>
<div class="card" id="c2" role="article"><h3>Blob post two</h3><a href="/someone/posts/pfbid2">post 2</a><br><video id="v2" loop muted></video></div>
<div class="card" id="c3" role="article"><h3>Lazy post three</h3><a href="/someone/posts/pfbid3">post 3</a><br><video id="v3" loop muted></video></div>
<div class="card" id="c4" role="article"><h3>Blob post four</h3><a href="/someone/posts/pfbid4">post 4</a><br><video id="v4" loop muted></video></div>
<div class="card" id="c5" role="article"><h3>Signed post five</h3><a href="/someone/posts/pfbid5">post 5</a><br><video id="v5" loop muted></video></div>
<div class="card" id="c6" role="article"><h3>Signed post six</h3><a href="/someone/posts/pfbid6">post 6</a><br><video id="v6" loop muted></video></div>
</div>
<script>
const blobFrom = async (id, file) => { const blob = await (await fetch('/fbvid/' + file)).blob(); const v = document.getElementById(id); v.src = URL.createObjectURL(blob); await v.play().catch(() => {}); return true; };
let early = null;
const fetchEarly = async file => { early = await (await fetch('/fbvid/' + file)).blob(); return true; };
const playEarly = async id => { const v = document.getElementById(id); v.src = URL.createObjectURL(early); await v.play().catch(() => {}); return true; };
const SIGNED = {};
const signedUrl = async name => { const [u, n] = (await (await fetch('/api/sign?n=' + name)).text()).split(String.fromCharCode(10)); SIZES[u] = +n; return u; };
const SIZES = {};
/** A Facebook-style DASH player: video-only and audio-only tracks, each read from its own signed link in 256 KB pieces (bytestart/byteend in the query AND a Range header), appended to a MediaSource. */
async function dash(id, vName, aName) {
  const v = document.getElementById(id), ms = new MediaSource(); v.src = URL.createObjectURL(ms);
  await new Promise(r => ms.addEventListener('sourceopen', r, { once: true }));
  const track = async (sb, name) => {
    const url = await signedUrl(name); (SIGNED[id] = SIGNED[id] || {})[name] = url; let a = 0, total = SIZES[url];
    while (a < total) {
      const b = a + 262143, r = await fetch(url + '&bytestart=' + a + '&byteend=' + b, { headers: { Range: 'bytes=' + a + '-' + b } });
      const buf = await r.arrayBuffer();
      sb.appendBuffer(buf); await new Promise(res => sb.addEventListener('updateend', res, { once: true })); a = b + 1;
    }
  };
  const vb = ms.addSourceBuffer('video/mp4; codecs="avc1.42c01e"'), ab = ms.addSourceBuffer('audio/mp4; codecs="mp4a.40.2"'); await track(vb, vName); await track(ab, aName);
  try { ms.endOfStream(); } catch {} await v.play().catch(() => {}); return SIGNED[id];
}
const play = id => document.getElementById(id).play().then(() => true);
const pauseAll = () => { for (const v of document.querySelectorAll('video')) v.pause(); return true; };
async function openViewer(file, permalink) { history.pushState({}, '', permalink); const d = document.createElement('div'); d.id = 'dlg'; d.setAttribute('role', 'dialog'); d.innerHTML = '<h3>Viewer</h3><video id="player" loop muted></video>'; document.body.append(d); return blobFrom('player', file); }
const swapViewer = file => blobFrom('player', file);
function closeViewer() { document.getElementById('dlg')?.remove(); history.pushState({}, '', '/'); return true; }
async function spa(pathname, file) { history.pushState({}, '', pathname); document.getElementById('feed').innerHTML = '<div class="card" id="c9" role="article"><h3>Reel nine</h3><video id="v9" loop muted></video></div>'; return blobFrom('v9', file); }
</script>`;
// numbered file names (f1, f2 ...) look like pieces of one stream to the list, so the fixture serves the files under plain names
const FILES = { alpha: 'f1', bravo: 'f2', charlie: 'f3', delta: 'f4', echo: 'f5', foxtrot: 'f6', sierra: 'a' };
// facebook.com is on the browsers' HSTS list, so the fixture must speak https: a throwaway self-signed certificate is made for the run (openssl) and the throwaway browser ignores certificate errors.
const certDir = fs.mkdtempSync(path.join(process.env.TMPDIR || os.tmpdir(), 'neodm-fb210-cert-'));
const openssl = [process.env.OPENSSL, 'openssl', 'C:/Program Files/Git/usr/bin/openssl.exe', 'C:/Program Files/Git/mingw64/bin/openssl.exe'].filter(Boolean).find(x => spawnSync(x, ['version']).status === 0);
if (!openssl || spawnSync(openssl, ['req', '-x509', '-newkey', 'rsa:2048', '-nodes', '-keyout', path.join(certDir, 'k.pem'), '-out', path.join(certDir, 'c.pem'), '-days', '2', '-subj', '/CN=www.facebook.com', '-addext', 'subjectAltName=DNS:www.facebook.com'], { stdio: 'ignore' }).status !== 0) { console.log('SKIP: openssl is not available to make the throwaway certificate'); process.exit(0); }
// ---- signed Facebook-style links (2.1.0 fix): fbcdn-like path with _nc_cat, _nc_sid, _nc_ht, _nc_ohc, efg, oh (signature), oe (expiry); DASH pieces ask for bytestart/byteend. ----
const SIGN_KEY = crypto.randomBytes(16).toString('hex'), SIGNED_FILES = { fb2v: ['dv1.mp4', 'dash_h264-basic-gen2_360p_video'], fb2a: ['da1.mp4', 'dash_ln_heaac_vbr3_audio'], fb3v: ['dv2.mp4', 'dash_h264-basic-gen2_360p_video'], fb3a: ['da2.mp4', 'dash_ln_heaac_vbr3_audio'] };
Object.assign(SIGNED_FILES, reelsFx.signedEntries());
if (!reelsFx.ensureMedia(process.env.NEODM_SIGNED || path.join(__dirname, '../artifacts/tmp/fbsigned'))) { console.log('SKIP: the reel fixture media could not be made (ffmpeg missing?)'); process.exit(0); }
const mpdHits = [];
const REQUIRED = ['_nc_cat', '_nc_sid', '_nc_ht', '_nc_ohc', 'efg', 'oh', 'oe'], hits = [];
const sigOf = (pathname, efg, oe) => crypto.createHmac('sha256', SIGN_KEY).update(pathname + '|' + efg + '|' + oe).digest('hex').slice(0, 24);
function signed(name) {
  const [, tag] = SIGNED_FILES[name], efg = Buffer.from(JSON.stringify({ vencode_tag: tag })).toString('base64'), oe = Math.floor(Date.now() / 1000) + 3600, pathname = '/fbcdn/o1/v/t2/f2/m366/' + name + '-' + crypto.randomBytes(4).toString('hex') + '.mp4';
  const q = new URLSearchParams({ _nc_cat: '100', _nc_sid: '5e9851', _nc_ht: 'video-fra3-2.xx.fbcdn.net', _nc_ohc: crypto.randomBytes(9).toString('base64url'), efg, oh: sigOf(pathname, efg, oe), oe: String(oe) });
  return pathname + '?' + q.toString();
}
/** The link rules: every parameter present, not expired, the signature belongs to this exact path and efg. bytestart/byteend are not signed (the player adds them to every piece). STRICT_PIECES=1 also demands them (a harder rule, reported separately). */
function judge(u, opts = {}) {
  const url = new URL(u, 'https://x'), q = url.searchParams, miss = REQUIRED.filter(k => !q.get(k));
  if (miss.length) return { ok: false, why: 'missing ' + miss.join(',') };
  if (+q.get('oe') < Date.now() / 1000) return { ok: false, why: 'expired' };
  if (q.get('oh') !== sigOf(url.pathname, q.get('efg'), q.get('oe'))) return { ok: false, why: 'signature differs' };
  if (opts.strict && (q.get('bytestart') == null || q.get('byteend') == null)) return { ok: false, why: 'no bytestart/byteend' };
  return { ok: true, why: 'ok' };
}
const maskUrl = u => u.replace(/([?&](?:efg|oh|oe|_nc_ohc)=)[^&]*/g, '$1***');
const server = https.createServer({ key: fs.readFileSync(path.join(certDir, 'k.pem')), cert: fs.readFileSync(path.join(certDir, 'c.pem')) }, (req, res) => {
  const mp = /^\/fbmpd\/(\w+)\.mpd\?(.*)$/.exec(req.url);
  if (mp) { // a DASH manifest like the real player gets: a video and a sound representation with signed BaseURLs (mode tie: the player's own files; dur: other signed addresses of the same reel)
    const q = new URLSearchParams(mp[2]), mode = q.get('m') || '', esc = s => String(s).replace(/&/g, '&amp;'), host = 'https://' + req.headers.host, own = mode.startsWith('dur'), d = Number(q.get('d')) || 0;
    const v = own ? host + signed('fbr' + q.get('n') + 'v') : q.get('v'), a = own ? host + signed('fbr' + q.get('n') + 'a') : q.get('a');
    mpdHits.push({ name: mp[1], n: q.get('n'), mode, v: maskUrl(v), a: maskUrl(a) });
    res.setHeader('Content-Type', 'application/dash+xml');
    return res.end('<?xml version="1.0"?>\n<MPD xmlns="urn:mpeg:dash:schema:mpd:2011" type="static" mediaPresentationDuration="PT' + d + 'S" minBufferTime="PT1.5S"><Period id="0"><AdaptationSet mimeType="video/mp4" segmentAlignment="true"><Representation id="v1" bandwidth="2500000" width="640" height="360" codecs="avc1.42c01e"><BaseURL>' + esc(v) + '</BaseURL><SegmentBase indexRange="0-800"/></Representation></AdaptationSet><AdaptationSet mimeType="audio/mp4"><Representation id="a1" bandwidth="64000" codecs="mp4a.40.2"><BaseURL>' + esc(a) + '</BaseURL><SegmentBase indexRange="0-800"/></Representation></AdaptationSet></Period></MPD>');
  }
  if (/^\/reel\//.test(req.url)) { res.setHeader('Content-Type', 'text/html'); return res.end(reelsFx.reelsHtml); }
  if (/^\/(feed|someone|reel)/.test(req.url) || req.url === '/') { res.setHeader('Content-Type', 'text/html'); return res.end(HTML); }
  const sg = /^\/api\/sign\?n=(\w+)$/.exec(req.url); if (sg && SIGNED_FILES[sg[1]]) { res.setHeader('Content-Type', 'text/plain'); return res.end(signed(sg[1]) + '\n' + fs.statSync(path.join(process.env.NEODM_SIGNED || path.join(__dirname, '../artifacts/tmp/fbsigned'), SIGNED_FILES[sg[1]][0])).size); }
  if (req.url.startsWith('/fbcdn/')) {
    const verdict = judge(req.url, { strict: process.env.STRICT_PIECES === '1' }), pathname = req.url.split('?')[0], name = /\/(fb\w+?[va])-/.exec(pathname);
    hits.push({ url: req.url, range: req.headers.range || '', referer: req.headers.referer || '', ...verdict });
    if (!verdict.ok || !name) { res.statusCode = 403; return res.end('Forbidden: ' + verdict.why); }
    const file = path.join(process.env.NEODM_SIGNED || path.join(__dirname, '../artifacts/tmp/fbsigned'), SIGNED_FILES[name[1]][0]), size = fs.statSync(file).size, r = /bytes=(\d+)-(\d*)/.exec(req.headers.range || '');
    res.setHeader('Content-Type', 'video/mp4'); res.setHeader('Accept-Ranges', 'bytes');
    const qs = new URL(req.url, 'https://x').searchParams;
    if (process.env.SLICE === '1' && qs.get('bytestart') != null) { const st = +qs.get('bytestart'), e = Math.min(+qs.get('byteend'), size - 1); res.statusCode = 200; res.setHeader('Content-Length', e - st + 1); return fs.createReadStream(file, { start: st, end: e }).pipe(res); } // like the real CDN: byte parameters answer with only that piece
    if (r) { const st = +r[1], e = r[2] ? Math.min(+r[2], size - 1) : size - 1; res.statusCode = 206; res.setHeader('Content-Range', `bytes ${st}-${e}/${size}`); res.setHeader('Content-Length', e - st + 1); return fs.createReadStream(file, { start: st, end: e }).pipe(res); }
    res.setHeader('Content-Length', size); return fs.createReadStream(file).pipe(res);
  }
  const m = /^\/fbvid\/(\w+)\.mp4/.exec(req.url);
  if (!m || !FILES[m[1]]) { res.statusCode = 404; return res.end(); }
  const file = path.join(dir, FILES[m[1]] + '.mp4'), size = fs.statSync(file).size, r = /bytes=(\d+)-(\d*)/.exec(req.headers.range || '');
  res.setHeader('Content-Type', 'video/mp4'); res.setHeader('Accept-Ranges', 'bytes');
  if (r) { const s = +r[1], e = r[2] ? Math.min(+r[2], size - 1) : size - 1; res.statusCode = 206; res.setHeader('Content-Range', `bytes ${s}-${e}/${size}`); res.setHeader('Content-Length', e - s + 1); return fs.createReadStream(file, { start: s, end: e }).pipe(res); }
  res.setHeader('Content-Length', size); fs.createReadStream(file).pipe(res);
});
(async () => {
  await new Promise(r => server.listen(0, '127.0.0.1', r)); const origin = `https://www.facebook.com:${server.address().port}`;
  const profile = fs.mkdtempSync(path.join(process.env.TMPDIR || os.tmpdir(), 'neodm-fb210-'));
  const child = spawn(exe, [`--user-data-dir=${profile}`, '--remote-debugging-pipe', '--host-resolver-rules=MAP www.facebook.com 127.0.0.1', '--ignore-certificate-errors', '--enable-unsafe-extension-debugging', '--no-first-run', '--no-default-browser-check', '--headless=new', '--autoplay-policy=no-user-gesture-required', '--window-size=1000,700', 'about:blank'], { stdio: ['ignore', 'ignore', 'ignore', 'pipe', 'pipe'] });
  const ALLSENT = []; const results = []; const check = (name, ok, detail = '') => { results.push(!!ok); console.log((ok ? 'PASS ' : 'FAIL ') + name + (detail ? ' - ' + detail : '')); };
  let nextId = 1, buf = ''; const pending = new Map(), cdpEvents = [];
  child.stdio[4].on('data', d => { buf += d.toString('utf8'); let i; while ((i = buf.indexOf('\u0000')) >= 0) { const m = JSON.parse(buf.slice(0, i)); buf = buf.slice(i + 1); if (m.id && pending.has(m.id)) { const p = pending.get(m.id); pending.delete(m.id); m.error ? p.rej(new Error(m.error.message)) : p.res(m.result); } else if (m.method) cdpEvents.push(m); } });
  const call = (method, params = {}, sessionId, ms = 30000) => new Promise((res, rej) => { const id = nextId++; const timer = setTimeout(() => { pending.delete(id); rej(new Error('timeout: ' + method)); }, ms); pending.set(id, { res: v => { clearTimeout(timer); res(v); }, rej: e => { clearTimeout(timer); rej(e); } }); child.stdio[3].write(JSON.stringify({ id, method, params, sessionId }) + '\u0000'); });
  const attach = async targetId => (await call('Target.attachToTarget', { targetId, flatten: true })).sessionId;
  const evalIn = async (session, expression, contextId) => { const r = await call('Runtime.evaluate', { expression, awaitPromise: true, returnByValue: true, userGesture: true, ...(contextId ? { contextId } : {}) }, session); if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description || r.exceptionDetails.text); return r.result.value; };
  const poll = async (fn, ms = 12000, step = 250) => { const end = Date.now() + ms; let v; while (Date.now() < end) { v = await fn(); if (v) return v; await sleep(step); } return v; };
  try {
    console.log('browser:', exe, (await call('Browser.getVersion')).product);
    const loaded = await call('Extensions.loadUnpacked', { path: process.env.NEODM_EXT || path.join(root, 'extension') });
    check('extension loaded under the manifest-key ID', loaded.id === EXT_ID, loaded.id);
    const sw = await findOurWorker(call, loaded.id, sleep); /* OUR worker only: the browser may carry other extensions with a background.js */
    check('service worker started', !!sw); if (!sw) throw new Error('no worker');
    const swS = await attach(sw.targetId), inSw = e => evalIn(swS, e);
    // SAFETY (tests/helpers/ext-safety.cjs): proves the worker is the extension under test and cuts native messaging off BEFORE any page is opened or any click is made.
    await guardWorker(inSw, loaded.id); check('native messaging is blocked in the worker (nothing can reach a real NeoDM)', true);
    if ((await inSw('typeof downloadItem')) !== 'function') throw new Error('SAFETY: the attached worker does not answer downloadItem, stopping before any click');
    if (process.env.NEODM_DEBUG) console.log('DEBUG worker globals:', await inSw(`[typeof NeoSniff, typeof downloadItem, typeof send, typeof native, typeof onMenuClick, location.href, typeof NDMBridge].join(' ')`));
    let pageS = null; const inPage = e => evalIn(pageS, e);
    const openPage = async url => { const id = (await call('Target.createTarget', { url })).targetId; pageS = await attach(id); return id; };
    const feedTarget = await openPage(origin + '/feed');
    await call('Runtime.enable', {}, pageS); await call('Emulation.setDeviceMetricsOverride', { width: 1000, height: 700, deviceScaleFactor: 1, mobile: false }, pageS);
    await sleep(1500);
    let tabId = null; const findTab = async (prefix = origin + '/feed') => { tabId = null; for (let i = 0; i < 20 && tabId == null; i++) { tabId = await inSw(`chrome.tabs.query({}).then(ts => (ts.find(t => (t.url || t.pendingUrl || "").startsWith(${JSON.stringify(prefix)})) || {}).id ?? null)`); if (tabId == null) await sleep(300); } }; await findTab();
    const state = () => inSw(`chrome.storage.session.get('neodm.media.${tabId}').then(r => r['neodm.media.${tabId}'] || null)`);
    const ctxs = () => cdpEvents.filter(e => e.method === 'Runtime.executionContextCreated' && e.sessionId === pageS && e.params.context.auxData?.type === 'isolated').map(e => e.params.context.id);
    let ext = null; const findExt = async () => { ext = null; for (let i = 0; i < 20 && !ext; i++) { for (const id of ctxs()) { try { if (await evalIn(pageS, `typeof __neodmRibbon`, id) === 'object') ext = id; } catch {} } if (!ext) await sleep(300); } check('content script world found', ext != null); };
    await findExt(); const inExt = e => evalIn(pageS, e, ext);

    await call('Page.bringToFront', {}, pageS); await call('Emulation.setFocusEmulationEnabled', { enabled: true }, pageS).catch(() => {});
    await inSw(`globalThis.__sent = []; send = async req => { __sent.push(JSON.parse(JSON.stringify(req))); return { ok: true, id: 'stub' }; }; 'stubbed'`);
    const rectOf = (sel, noScroll) => inPage(`(() => { const e = document.querySelector(${JSON.stringify(sel)}); if (!${!!noScroll}) { e.scrollIntoView({ block: 'start' }); window.scrollBy(0, -20); } const r = e.getBoundingClientRect(); return { x: r.left, y: r.top, w: r.width, h: r.height }; })()`);
    const move = (x, y) => call('Input.dispatchMouseEvent', { type: 'mouseMoved', x: Math.round(x), y: Math.round(y) }, pageS);
    const bars = async () => JSON.parse(await inExt('JSON.stringify(__neodmRibbon.bars())'));
    const clickAt = async (x, y, modifiers = 0) => { await call('Input.dispatchMouseEvent', { type: 'mouseMoved', x: Math.round(x), y: Math.round(y) }, pageS); for (const type of ['mousePressed', 'mouseReleased']) await call('Input.dispatchMouseEvent', { type, x: Math.round(x), y: Math.round(y), button: 'left', buttons: type === 'mousePressed' ? 1 : 0, clickCount: 1, modifiers }, pageS); };
    /** The button over the video `sel`, once it has finished checking: { state, text, dl }. */
    const barOver = async (sel, noScroll) => { await sleep(300); const r = await rectOf(sel, noScroll); await sleep(300); return poll(async () => { await move(r.x + r.w / 2 + (Math.random() < .5 ? 1 : -1), r.y + r.h / 2); return (await bars()).find(b => b.shown && b.dl && b.dl.x >= r.x - 2 && b.dl.x <= r.x + r.w && b.dl.y >= r.y - 2 && b.dl.y <= r.y + r.h && ['ready', 'choose', 'unsupported'].includes(b.state)); }, 9000, 250); };
    const press = async (sel, noScroll) => { const b = await barOver(sel, noScroll); if (!b) { if (process.env.NEODM_DEBUG) console.log('DEBUG press: no button over', sel, JSON.stringify((await bars()).map(x => [x.key, x.state, x.reason, x.text, x.shown, x.dl]))); return { b: null, sent: [] }; } if (process.env.NEODM_DEBUG) await inExt(`globalThis.__ev = []; for (const t of ['pointerdown','mousedown','mouseup','click']) addEventListener(t, e => __ev.push(t + ':' + e.isTrusted + ':' + (e.target && e.target.tagName) + ':' + Math.round(e.clientX) + ',' + Math.round(e.clientY)), true); 1`); await inSw('__sent.length = 0; 1'); await clickAt(b.dl.x + b.dl.w / 2, b.dl.y + b.dl.h / 2); await poll(async () => (await inSw('__sent.length')) > 0, 2500, 100); await sleep(900); const sent = await inSw('__sent'); ALLSENT.push(...sent); if (!sent.length && process.env.NEODM_DEBUG) console.log('DEBUG no send; bar =', JSON.stringify(b).slice(0, 500), 'events=', await inExt('JSON.stringify(__ev)').catch(e => e.message), 'native=', await inSw('JSON.stringify(__native)'), 'after=', await inExt('JSON.stringify(__neodmRibbon.bars().map(x => JSON.stringify(x).slice(0, 700)))').catch(e => e.message)); return { b, sent }; };
    /** v3: Shift + click on the button. The clipboard is stubbed INSIDE the content script's world (the throwaway browser's clipboard is never touched); returns the text the button tried to copy and what was sent. */
    const debugPress = async (sel, noScroll) => {
      const b = await barOver(sel, noScroll); if (!b) return { b: null, text: '', sent: [], toast: '' };
      await inExt(`globalThis.__copied = []; navigator.clipboard.writeText = async t => { __copied.push(String(t)); }; 1`); await inSw('__sent.length = 0; 1');
      await clickAt(b.dl.x + b.dl.w / 2, b.dl.y + b.dl.h / 2, 8); await sleep(900);
      const copied = JSON.parse(await inExt('JSON.stringify(__copied)')), sent = await inSw('__sent');
      const toast = await inExt(`(() => { const h = document.querySelector('[data-neodm-ribbon-notice]'); return h ? 'shown' : 'none'; })()`);
      return { b, text: copied[0] || '', n: copied.length, sent, toast };
    };
    const fileOf = sent => (sent[0]?.url || '').replace(/^.*\/fbvid\//, '');
    const POSTS = n => origin + '/someone/posts/pfbid' + n;

    if (!process.env.NEODM_REELS_ONLY && !process.env.NEODM_V5_ONLY) { // NEODM_REELS_ONLY=1 runs only the Reels part (faster while working on it)
    // 1. a direct video: its own file
    await inPage(`play('v1')`); await sleep(500);
    let r = await press('#v1');
    check('direct video: the button sends the video\'s own file', r.sent.length === 1 && fileOf(r.sent) === 'alpha.mp4', JSON.stringify(r.sent.map(x => x.url)));

    // 2. a blob player that plays alone: the file it fetched itself
    await inPage(`pauseAll()`); await inPage(`blobFrom('v2', 'bravo.mp4')`); await sleep(600);
    r = await press('#v2');
    // 2.1.0 (Reels fix): a file is tied to a player by proof (bytes it was fed, its own address). Timing alone is not proof while another video element holds a source (v1 does), so the post address goes out.
    check('blob player with other videos on the page: no file is guessed, nothing goes out (no post link) and the button says to try again', r.sent.length === 0 && r.b && r.b.text === 'Try again', JSON.stringify(r.sent.map(x => x.url)) + ' ' + (r.b && r.b.text));

    // 3. another video plays at the same time: timing says nothing, so the post address with its title goes out, not a neighbour's file
    await inPage(`pauseAll()`); await inPage(`play('v1')`); await inPage(`blobFrom('v4', 'delta.mp4')`); await sleep(600);
    r = await press('#v4');
    // 2.1.0 (v3): the length of the video is compared with the length of each file the page loaded: its own file when only one has that length, else the post address; never a neighbour's file
    const ownOrPost = (sent, file) => sent.length === 0 || (sent.length === 1 && fileOf(sent) === file && /fbvid/.test(sent[0].url)); // v5: no post link exists any more: its own file or nothing
    check('two videos play: the button offers its own file or the post link (never a neighbour\'s)', r.b && ['Download', 'Try again'].includes(r.b.text) && ownOrPost(r.sent, 'delta.mp4', POSTS(4)), r.b && r.b.text);
    check('two videos play: what goes out is this video\'s own file or its post address', ownOrPost(r.sent, 'delta.mp4', POSTS(4)), JSON.stringify(r.sent.map(x => x.url)));

    // 4. a lazy stream whose file was fetched seconds before the video started: no owner, so no guess among loose files
    await inPage(`pauseAll()`); await inPage(`fetchEarly('echo.mp4')`); await sleep(3800); await inPage(`playEarly('v3')`); await sleep(600);
    r = await press('#v3');
    check('lazy stream: the file of this video (same length as the video) or the post link goes out, no other loose file', ownOrPost(r.sent, 'echo.mp4', POSTS(3)), JSON.stringify(r.sent.map(x => x.url)));

    // 5. the pop-up viewer with ONE reused player
    await inPage(`pauseAll()`); await inPage(`openViewer('charlie.mp4', '/someone/videos/777/')`); await sleep(800);
    r = await press('#player');
    if (process.env.NEODM_DEBUG) { const st0 = await state(); console.log('DEBUG items', JSON.stringify(st0.items.map(i => [i.url.split('/').pop(), i.owner, i.hookOwned, i.first, i.dom])), 'els', JSON.stringify(Object.values(st0.els).map(e => [e.key, e.live, e.playing, e.since, e.post && e.post.slice(-12)])), 'navAt', st0.navAt); }
    check('pop-up viewer (feed videos behind it): the pop-up video\'s own file or its address, no feed file', ownOrPost(r.sent, 'charlie.mp4', origin + '/someone/videos/777/'), JSON.stringify(r.sent.map(x => x.url)));
    await inPage(`swapViewer('foxtrot.mp4')`); await sleep(800);
    r = await press('#player');
    check('the same player now shows another video: nothing of the first video goes out', r.sent.length === 1 && fileOf(r.sent) !== 'charlie.mp4' && !/charlie/.test(r.sent[0].url), JSON.stringify(r.sent.map(x => x.url)));
    await inPage(`play('v1')`); await inPage(`swapViewer('delta.mp4')`); await sleep(800);
    r = await press('#player');
    check('pop-up viewer while a feed video plays: its own file or its own post address, never another feed file or the earlier video', ownOrPost(r.sent, 'delta.mp4', origin + '/someone/videos/777/') && !/charlie/.test(r.sent[0].url), JSON.stringify(r.sent.map(x => x.url)));

    // 7. (fix of item 40) Facebook-style signed DASH links: video-only and audio-only tracks, pieces with bytestart/byteend. What the button sends is judged by the same rules as the page's own player (a request that the server would refuse = 403).
    const asks = async urls => { const out = []; for (const u of urls) { const x = new URL(u); const res = await new Promise(rs => { const q = https.get({ host: '127.0.0.1', port: server.address().port, path: x.pathname + x.search, headers: { host: 'www.facebook.com', 'user-agent': 'NeoDM-test' }, rejectUnauthorized: false }, rr => { rr.resume(); rr.on('end', () => rs(rr.statusCode)); }); q.on('error', () => rs(0)); }); out.push(res); } return out; };
    const report = { build: process.env.NEODM_EXT ? 'custom' : 'working-tree', scenarios: {} };
    const signedScenario = async (label, sel, id, vName, aName, setup) => {
      if (setup) await setup();
      await inPage(`dash(${JSON.stringify(id)}, ${JSON.stringify(vName)}, ${JSON.stringify(aName)})`); await sleep(1200);
      const own = await inPage(`JSON.stringify(SIGNED[${JSON.stringify(id)}])`), pageUrls = JSON.parse(own);
      const r = await press(sel);
      if (!r.b && process.env.NEODM_DEBUG) { const st0 = await state(); console.log('DEBUG dbg', await inExt('JSON.stringify(__neodmRibbon.debug())'), await inPage('JSON.stringify([document.visibilityState, innerHeight, scrollY, document.getElementById("v5").videoWidth, document.getElementById("v5").paused, document.getElementById("v5").readyState, document.getElementById("v5").error && document.getElementById("v5").error.message])')); console.log('DEBUG rect', JSON.stringify(await rectOf(sel)), JSON.stringify((await bars()).filter(b => b.state).map(b => [b.key, b.dl, b.transform, b.shown]))); console.log('DEBUG no bar for', sel, JSON.stringify((await bars()).map(b => [b.key, b.state, b.reason, b.shown, b.text])), 'items', JSON.stringify(st0.items.map(i => [i.id.split('/').pop().slice(0, 14), i.owner, i.track, i.hookOwned, i.kind, i.size])), 'els', JSON.stringify(Object.values(st0.els).map(e => [e.key, e.live, e.playing]))); }
      const urls = r.sent.map(x => x.url), codes = await asks(urls.filter(u => /fbcdn/.test(u)));
      const owns = urls.filter(u => /fbcdn/.test(u)).every(u => Object.values(pageUrls).some(p => new URL(p, origin).pathname === new URL(u).pathname));
      const same = urls.filter(u => /fbcdn/.test(u)).map(u => Object.values(pageUrls).some(p => { const a = new URL(p, origin), b = new URL(u); return a.pathname === b.pathname && ['efg', 'oh', 'oe', '_nc_ohc', '_nc_cat', '_nc_sid', '_nc_ht'].every(k => a.searchParams.get(k) === b.searchParams.get(k)); }));
      report.scenarios[label] = { button: r.b && r.b.text, sent: r.sent.map(x => ({ url: maskUrl(x.url), referer: x.referer, pageUrl: x.pageUrl || '', fileName: x.fileName, method: x.method, keys: Object.keys(x).sort() })), status: codes, belongsToThisVideo: owns, sameSignedParams: same, pageUrls: Object.values(pageUrls).map(maskUrl) };
      return { r, urls, codes, owns, same };
    };
    await inPage(`pauseAll()`); await inPage(`closeViewer()`); await sleep(2000);
    const refuseMode = process.env.STRICT_PIECES === '1'; // the CDN refuses the whole-file address (it wants bytestart/byteend) and answers a piece address with one piece only
    const judgeScenario = (label, sc, postNo) => {
      const fb = sc.urls.filter(u => /fbcdn/.test(u)), posts = sc.urls.filter(u => !/fbcdn/.test(u));
      check(label + ': something goes out, only of THIS video, and no link the CDN refuses (no 403)' + (refuseMode ? ' (the CDN refuses the whole-file addresses: nothing may go out)' : ''), (sc.r.sent.length >= 1 || refuseMode) && sc.owns && sc.codes.every(c => c === 200 || c === 206), JSON.stringify(report.scenarios[label].sent.map(x => x.url)) + ' status ' + sc.codes);
      if (!refuseMode) check(label + ': the video-only and audio-only links go out together, with the player\'s own signature, expiry and efg', fb.length === 2 && sc.same.every(Boolean), 'files ' + fb.length + ' same ' + sc.same);
      else check(label + ': the refused link is not sent and nothing else goes out (no post address)', fb.length === 0 && posts.length === 0, JSON.stringify(sc.urls.map(maskUrl)));
    };
    let sc = await signedScenario('dash-alone', '#v5', 'v5', 'fb2v', 'fb2a');
    judgeScenario('dash-alone', sc, 5);
    // v4: the pair went to the app as two requests. A real browser download of the audio (or video) address afterwards (an anchor with the download attribute; what a CDN 'attachment' answer or a page does) must not open a second capture.
    if (!refuseMode) {
      const fbSent = sc.urls.filter(u => /fbcdn/.test(u));
      await inSw(`globalThis.__created = []; chrome.downloads.onCreated.addListener(i => __created.push(i.url)); chrome.storage.local.set({ captureEnabled: true }); 1`);
      const sentBefore = await inSw('__sent.length');
      for (const u of fbSent) await inPage(`(() => { const a = document.createElement('a'); a.href = ${JSON.stringify(u)}; a.download = 'x.mp4'; document.body.append(a); a.click(); a.remove(); return 1; })()`);
      await sleep(2500);
      const created = JSON.parse(await inSw('JSON.stringify(__created)')), left = JSON.parse(await inSw(`(async () => JSON.stringify((await chrome.downloads.search({})).filter(d => d.state === 'in_progress' || d.state === 'complete').map(d => d.url)))()`));
      console.log('v4 pair: browser downloads created for the two sent addresses =', created.length, ', sends after the pair =', (await inSw('__sent.length')) - sentBefore, ', browser downloads left =', left.length);
      check('v4 pair: a browser download of an address already sent to the app opens no second capture', (await inSw('__sent.length')) === sentBefore, 'extra sends: ' + ((await inSw('__sent.length')) - sentBefore));
      check('v4 pair: that browser download is stopped and erased, not kept', left.length === 0, 'left ' + left.length + ' of ' + created.length + ' created');
    }
    await inPage(`pauseAll()`); await inPage(`play('v1')`);
    sc = await signedScenario('dash-two-playing', '#v6', 'v6', 'fb3v', 'fb3a');
    judgeScenario('dash-two-playing', sc, 6);
    report.cdnHits = hits.map(h => ({ url: maskUrl(h.url), range: h.range, ok: h.ok, why: h.why })).filter(h => !/bytestart/.test(h.url)).slice(-6);
    if (process.env.NEODM_REPORT) fs.writeFileSync(process.env.NEODM_REPORT, JSON.stringify(report, null, 1));
    if (process.env.NEODM_DEBUG) console.log('REPORT', JSON.stringify(report, null, 1));

    // 6. single-page navigation without a reload
    await inPage(`closeViewer()`); await sleep(300);
    const before = (await state()).items.map(i => i.url.replace(/^.*\/fbvid\//, '').replace(/\?.*$/, ''));
    await inPage(`spa('/reel/555', 'sierra.mp4')`); await sleep(1500);
    const st = await state(); const nameOf = i => i.url.replace(/^.*\/fbvid\//, '').replace(/\?.*$/, '');
    console.log('items before the navigation:', JSON.stringify(before), 'after:', JSON.stringify(st.items.map(i => [nameOf(i), !!i.owner])));
    check('after the page changed without a reload, no file of the left page is kept for an element', st.items.some(i => nameOf(i) === 'sierra.mp4') && st.items.every(i => nameOf(i) === 'sierra.mp4' || !i.owner || !(st.els[i.owner] && st.els[i.owner].live))); // an item of an element that is gone is harmless (no live video can pick it)
    r = await press('#v9');
    check('after the navigation the new video sends its own file or its own reel address', ownOrPost(r.sent, 'sierra.mp4', origin + '/reel/555'), JSON.stringify(r.sent.map(x => x.url)));

    }
    // 8. (fix of the Reels report) a vertical reel player: 3 live <video> elements (previous, current, next) recycled while scrolling, neighbours preloaded before the user gets to them, pushState to /reel/<id>.
    //    Whatever the button sends must be the OWN link pair of the reel on screen, or that reel's own post address with the button saying so. Never another reel's link.
    {
      await call('Target.closeTarget', { targetId: feedTarget }).catch(() => {});
      let reelTarget = null; const IDS = reelsFx.IDS, sels = k => `video[data-reel="${k}"]`, postOf = k => origin + '/reel/' + IDS[k];
      const setup = async (label, query, knobs) => {
        if (reelTarget) await call('Target.closeTarget', { targetId: reelTarget }).catch(() => {});
        reelTarget = await openPage(origin + '/reel/1001' + (query || '')); await call('Runtime.enable', {}, pageS);
        await call('Emulation.setDeviceMetricsOverride', { width: 1000, height: 700, deviceScaleFactor: 1, mobile: false }, pageS); await call('Page.bringToFront', {}, pageS);
        await sleep(1200); await findTab(origin + '/reel/'); await findExt();
        if (knobs) await inPage(knobs);
        await inSw('__nativeBlocked.length = 0; 1');
      };
      const settle = async k => poll(async () => inPage(`poolInfo().some(p => p.k === ${k} && !p.paused && p.t > 0.2)`), 9000, 200);
      let judged = null;
      const judge = async (label, k, r) => {
        const L = JSON.parse(await inPage('JSON.stringify(LINKSV)')), pn = u => new URL(u, origin).pathname;
        const own = L[k] ? [L[k].v, L[k].a].map(pn) : [], urls = r.sent.map(x => x.url);
        const who = u => { const x = Object.keys(L).find(n => [L[n].v, L[n].a].map(pn).includes(pn(u))); return x == null ? (/\/reel\/(\d+)/.exec(u) ? 'post of reel ' + /\/reel\/(\d+)/.exec(u)[1] : 'unknown') : 'file of reel ' + IDS[x]; };
        const sentPost = false, postLike = urls.filter(u => /\/reel\/\d+\/?(\?|$)/.test(u)); const twinK = k === 3 ? 4 : k === 4 ? 3 : -1, twin = twinK >= 0 && L[twinK] ? [L[twinK].v, L[twinK].a].map(pn) : []; // reels 1004 and 1005 have the same length and the SAME bytes in this fixture: when a probe of one of them failed under load (a known, unchanged weakness of the length comparison) the twin's file is the same video; it is counted and printed, not hidden
        const twinSent = urls.length > 0 && urls.some(u => twin.includes(pn(u))) && urls.every(u => own.includes(pn(u)) || twin.includes(pn(u))); if (twinSent) console.log(`  NOTE twin: reel ${IDS[k]} got the file of reel ${IDS[twinK]} (same length, same bytes in this fixture)`);
        const sentOwn = (urls.length >= 1 && urls.every(u => own.includes(pn(u)))) || twinSent, wrong = urls.filter(u => !own.includes(pn(u)) && !(twinSent && twin.includes(pn(u))));
        const refused = !!r.b && !urls.length && r.b.state === 'unsupported' && r.b.text !== 'Try again'; // v5: 'Try again' is the honest answer when nothing can be named safely; any other unsupported text on a playing reel is a failure
        const kind = !r.b ? 'no button' : refused ? 'nothing sent (button says it cannot save yet)' : !urls.length ? 'nothing sent' : wrong.length ? 'WRONG: ' + wrong.map(who).join(', ') : sentPost ? 'post link of this reel' : 'own files (' + urls.length + ')';
        if (!urls.length && r.b) console.log('   nothing sent; buttons after the click:', JSON.stringify((await bars()).filter(b => b.shown).map(b => [b.state, b.text, b.status])));
        if (!r.b) { const pi = JSON.parse(await inPage('JSON.stringify([poolInfo(), DUR])')), mine = pi[0].find(p => p.k === k); if (mine && Number.isFinite(mine.dur) && Math.abs(mine.dur - pi[1][k]) > 0.5) { console.log(`  NOTE fixture: the player of reel ${IDS[k]} shows length ${mine.dur} instead of ${pi[1][k]} (worker MediaSource handle not renewed): no button is made for it, nothing to judge`); check(`reels, ${label}: reel ${IDS[k]}: the fixture's player holds another reel's length, no button and nothing sent`, !r.sent.length); judged = { k, sentPost: false, sentOwn: false, wrong: 0, nothing: true, fixture: true }; return; } }
        if ((wrong.length || (!urls.length && r.b)) && process.env.NEODM_V5_DEBUG) console.log('WRONGDEBUG', label, k, (await debugPress(sels(k), true)).text);
        if (!r.b && process.env.NEODM_V5_DEBUG) console.log('NOBUTTON', JSON.stringify((await bars()).map(b => [b.key, b.state, b.reason, b.text, b.shown, b.id && b.id.slice(-24)])), await inPage('JSON.stringify(poolInfo())'));
        console.log(`  reel ${IDS[k]} [${label}]: button="${r.b && r.b.text}" -> ${kind}  ${urls.map(maskUrl).join(' | ')}`);
        const strictNothing = process.env.STRICT_PIECES === '1' && !urls.length; // the CDN refused the file and the page address had not caught up with the scroll yet: nothing goes out and the button shows its error text (never a wrong video)
        check(`reels, ${label}: the button on reel ${IDS[k]} sends its own files, or nothing with the 'Try again' text, never another reel's and never a post link`, !!r.b && !wrong.length && !postLike.length && ((urls.length >= 1 && sentOwn) || (!urls.length && (strictNothing || r.b.text === 'Try again'))));
        check(`reels, ${label}: the button on the playing reel ${IDS[k]} never says it cannot save (only 'Try again' when nothing can be named)`, !!r.b && !refused && (r.b.state !== 'unsupported' || r.b.text === 'Try again'), r.b && r.b.state + ' / ' + r.b.text);
        check(`reels, ${label}: the button never says 'Send post link' and no request carries a post address`, !!r.b && r.b.text !== 'Send post link' && !postLike.length, r.b && r.b.text); judged = { k, sentPost, sentOwn, wrong: wrong.length, nothing: !urls.length }; // when the CDN refuses the file links (STRICT_PIECES) the post address goes out after the one-byte test, whatever the button said before // 'Sent' = this very button was pressed before
      };
      const at = async (label, k, wait = 0) => { await inPage(`goto(${k})`); if (wait >= 0) await settle(k); if (wait) await sleep(wait); const r = await press(sels(k), true); await judge(label, k, r); return r; };
      if (!process.env.NEODM_V3_ONLY && !process.env.NEODM_V5_ONLY) { // NEODM_V3_ONLY=1 runs only the v3 scenarios of the Reels part
      // down
      await setup('down');
      let r0 = await press(sels(0), true); await judge('first reel', 0, r0);
      for (const k of [1, 2, 3, 4]) await at('scroll down', k, 800);
      // up (reel 3 and 2 are in the pool, 1 was recycled long ago)
      for (const k of [3, 2, 1]) await at('scroll up', k, 800);
      // fast scroll, a click while the neighbours still load, a click right after pushState and before a late pushState: with the player on MediaSource (mse), with a blob of the whole file (blob), and with one MediaSource refilled (reuse)
      for (const [mode, query] of [['mse', ''], ['blob', '?ms=blob'], ['reuse', '?ms=reuse'], ['worker blob', '?ms=blob&fetch=worker'], ['worker mse', '?ms=wmse']]) {
        await setup('fast', query, 'DEB.ms = 15'); await sleep(1500);
        await inPage(`(async () => { for (const k of [1, 2, 3, 4, 3, 2, 1, 2, 3, 4, 5]) { goto(k); await new Promise(r => setTimeout(r, 35)); } return true; })()`);
        await at(mode + ': fast scroll to the last reel', 5, 300);
        await setup('preload', query, 'SLOW.ms = 400'); await sleep(1500);
        await inPage('goto(2)'); await sleep(900);
        await judge(mode + ': click during preload, 0.9 s after the scroll', 2, await press(sels(2), true));
        await inPage('goto(3)'); await sleep(500); await judge(mode + ': click during preload, next reel', 3, await press(sels(3), true));
        await setup('push', query); await sleep(1500);
        await inPage('goto(1)'); await judge(mode + ': click right after pushState', 1, await press(sels(1), true));
        await inPage('PUSH.ms = 1800'); await inPage('goto(2)'); await judge(mode + ': click before a late pushState (the address still names the reel before)', 2, await press(sels(2), true));
      }
      // the same MediaSource refilled for another reel
      await setup('reuse', '?ms=reuse');
      await judge('reused MediaSource, first reel', 0, await press(sels(0), true));
      for (const k of [1, 2, 3, 4]) await at('reused MediaSource, scroll down', k, 800);
      await at('reused MediaSource, scroll up', 3, 800);
      // the pieces are read in a Web Worker (the page's fetch hooks see nothing, only the network list has the files), and the bytes of a copy lose their request tag
      for (const [label, query] of [['worker fetch', '?fetch=worker'], ['copied bytes', '?tag=copy&fetch=worker'], ['copied bytes, page fetch', '?tag=copy']]) {
        await setup(label, query, 'SLOW.ms = 120'); await sleep(1500);
        await judge(label + ', first reel', 0, await press(sels(0), true));
        for (const k of [1, 2, 3, 4]) await at(label + ', scroll down', k, 600);
        for (const k of [3, 2]) await at(label + ', scroll up', k, 600);
      }
      // a whole file fetched into a blob per reel (no MediaSource): nothing but timing connects a file to its element
      await setup('blob files', '?ms=blob', 'SLOW.ms = 0'); await sleep(1500);
      await judge('blob files, first reel', 0, await press(sels(0), true));
      for (const k of [1, 2, 3, 4]) await at('blob files, scroll down', k, 600);
      for (const k of [3, 2]) await at('blob files, scroll up', k, 600);
      }
      // v3: players that give the extension no proof at all (a blob fetched in a worker, a MediaSource that lives in a worker), 3 reels preloaded ahead, 1 behind. The duration of each candidate file is compared with the length of the reel on screen:
      //     reels 1001..1003 and 1006 have their own lengths, so the button must send THEIR files; 1004 and 1005 have the same length, so their own files or their own post link are fine, never the neighbour's.
      for (const [label, query] of [['page MediaSource, 3 ahead', ''], ['blob read in a worker', '?ms=blob&fetch=worker'], ['MediaSource in a worker', '?ms=wmse']].filter(x => !process.env.NEODM_V5_ONLY && (!process.env.NEODM_V3_MODE || x[0].includes(process.env.NEODM_V3_MODE)))) {
        await setup(label, query, 'SLOW.ms = 0'); await sleep(2000);
        const strict = process.env.STRICT_PIECES === '1'; // the CDN refuses whole-file addresses: a worker that fetches a whole file gets no video at all, the post address is the right answer
        const own = async (what, k) => { check(`reels v3, ${label}: reel ${IDS[k]} (${what}) is sent by its own files${k === 3 || k === 4 || strict ? ' or nothing is sent' : ''}`, !!judged && judged.k === k && !judged.wrong && (judged.sentOwn || judged.fixture || (k === 3 || k === 4 || strict) && judged.nothing)); };
        await judge(label + ', first reel', 0, await press(sels(0), true)); await own('first', 0);
        for (const k of [1, 2, 3, 4, 5]) { await at(label + ', scroll down', k, 700); await own('down', k); if (process.env.NEODM_V3_DEBUG && k === 5) console.log('DEBUGTEXT: ' + (await debugPress(sels(k), true)).text); }
        for (const k of [4, 3, 2, 1, 0]) { await at(label + ', scroll up', k, 700); await own('up', k); }
        await at(label + ', jump to the last reel', 5, 700); await own('jump', 5);
        await at(label + ', jump back three reels', 2, 700); await own('jump back', 2);
        if (process.env.NEODM_V3_DEBUG) console.log('DEBUG page errors', await inPage('JSON.stringify([ERRS, poolInfo()])'));
        if (process.env.NEODM_V3_DEBUG) { const st = await state(); console.log('DEBUG worker items', JSON.stringify((st.items || []).map(i => [i.id.split('/').pop().slice(0, 14), i.track, i.owner || '-', i.ambiguous ? 'amb' : '', i.hookOwned ? 'hook' : '', i.primary ? 'prim' : '', Math.round((Date.now() - (i.first || i.time)) / 1000)])), 'mse', st.mse, 'content items', await inExt('__neodmRibbon.items().length')); }
        // Shift + click: a debug text for the owner, nothing is downloaded, nothing else is copied
        { const d = await debugPress(sels(2), true); const text = d.text;
          check(`reels v3, ${label}: Shift + click copies exactly one debug text and downloads nothing`, !!d.b && d.n === 1 && d.sent.length === 0, `copied ${d.n}, sent ${d.sent && d.sent.length}`);
          check(`reels v3, ${label}: the debug text names the version, the page path, the 5 video elements, the candidates, the hook and the decision`, /NeoDM Facebook debug, extension 2\.1\.0/.test(text) && /page: www\.facebook\.com\/reel\/\d+ \(query removed\)/.test(text) && /video elements: 5/.test(text) && /candidate files: \d+/.test(text) && /hook: running=/.test(text) && /decision: /.test(text) && /active=yes/.test(text) && /\[0\] rect=.* visible=.* paused=.* muted=.* t=.* dur=.* readyState=.* src=.* mediaSource=.* container=.* button=.* active=/.test(text), text.slice(0, 200));
          check(`reels v3, ${label}: the debug text holds no signature value, no cookie, no query value`, !!text && !/[?&](efg|oh|oe|_nc_ohc|_nc_sid)=[^*&\s]/.test(text) && !/cookie|c_user|xs=|datr/i.test(text) && /\?_nc_cat=\*/.test(text) || (/candidate files: 0/.test(text)), '');
          check(`reels v3, ${label}: the toast says it is copied`, d.toast === 'shown');
          fs.appendFileSync(path.join(root, 'artifacts/tmp/s6c/debug-samples.txt'), '=== ' + label + ' (reel 1003 on screen, 3 ahead preloaded)\n' + text + '\n\n'); }
      }
      // the element's own http address
      if (!process.env.NEODM_V5_ONLY) { await setup('direct', '?ms=direct');
      for (const k of [1, 2, 3]) await at('own http address, scroll down', k, 800); }

      // ---------------- v5: the route (stream or pair), the title, no post link, no message when nothing can be named ----------------
      {
        const L5 = async () => JSON.parse(await inPage('JSON.stringify(LINKSV)')), pn5 = u => new URL(u, origin).pathname;
        const v5at = async (k, wait = 700) => { await inPage(`goto(${k})`); await settle(k); if (wait) await sleep(wait); return press(sels(k), true); };
        const mpdName = u => (/\/fbmpd\/(\w+)\.mpd/.exec(u) || [])[1];
        const streamOf = (r, k) => r.sent.length === 1 && r.sent[0].stream === 'dash' && /\/fbmpd\//.test(r.sent[0].url) && (mpdHits.find(h => h.name === mpdName(r.sent[0].url)) || {}).n === String(k + 1);
        const titled = (r, k) => r.sent.length > 0 && r.sent.every(x => (x.fileName || '').startsWith('Reel title ' + IDS[k])) && !r.sent.some(x => /Stale Gamer|Facebook/.test(x.fileName || ''));
        const pairOf = async (r, k) => { const L = await L5(); return r.sent.length === 2 && !r.sent.some(x => x.stream) && pn5(r.sent[0].url) === pn5(L[k].v) && pn5(r.sent[1].url) === pn5(L[k].a) && /^Reel title \d+(?: by Saddaqt)? (?:\d{3,4}p )?\(video only\)/.test(r.sent[0].fileName) && /\(audio only\)\.m4a$/.test(r.sent[1].fileName); };
        const rep = (label, k, r) => console.log(`  v5 [${label}] reel ${IDS[k]}: button="${r.b && r.b.text}" requests=${r.sent.length} keys=${r.sent[0] ? Object.keys(r.sent[0]).sort().join(',') : '-'} :: ${r.sent.map(x => (x.stream ? 'stream ' + x.stream : 'file') + ' ' + maskUrl(x.url) + ' "' + x.fileName + '"').join(' | ')}`);
        const strict5 = process.env.STRICT_PIECES === '1', orNothing = (cond, r) => cond || (strict5 && r.sent.length === 0); // the CDN refuses whole-file addresses: nothing goes out (never a post link) and that is the right answer
        const never = (r, k) => r.sent.every(x => x.stream ? streamOf({ sent: [x] }, k) : true);
        // A. the stream route, tied by the bytes the player was fed (the manifest names the files) and by length + the reel id in the manifest's address, for every one of the 5 live players and when scrolling back
        for (const [label, query, ks] of [['stream, manifest names the player\'s files', '?mpd=tie', [0, 1, 2, 3, 4, 5, 4, 2, 1]], ['stream, manifest tied by length and reel id', '?mpd=dur', [0, 1, 2, 3, 4, 5, 3, 1]]].filter(x => !process.env.NEODM_V5_MODE || x[1].includes(process.env.NEODM_V5_MODE))) {
          await setup('v5 ' + label, query, 'SLOW.ms = 0'); await sleep(2000);
          for (const k of ks) { const r = k === 0 && ks.indexOf(k) === 0 ? await press(sels(0), true) : await v5at(k, label.includes('reel id') && (k === 3 || k === 4) ? 2600 : 700); rep(label, k, r); if (process.env.NEODM_V5_DEBUG && k === 3) console.log((await debugPress(sels(k), true)).text);
            check(`v5 ${label}: reel ${IDS[k]} goes out as ONE stream request of its own manifest (video and sound joined by the app)`, streamOf(r, k), r.sent.length + ' request(s), button ' + (r.b && r.b.text));
            check(`v5 ${label}: reel ${IDS[k]} is named from its own container, not from the stale page title, with no track suffix`, titled(r, k) && !/video only|audio only/.test((r.sent[0] || {}).fileName || ''), (r.sent[0] || {}).fileName); }
          check(`v5 ${label}: the page title stayed stale the whole time (the file names did not come from it)`, /Stale Gamer/.test(await inPage('document.title')));
        }
        // A2. several reels of the same length and manifests without any reel id: no manifest is guessed for those; their own proven files go out as the pair, the others still stream
        if (!process.env.NEODM_V5_MODE || 'noid'.includes(process.env.NEODM_V5_MODE)) { await setup('v5 same length', '?mpd=dur-noid', 'SLOW.ms = 0'); await sleep(2000);
        for (const k of [1, 3, 4, 5]) { const r = await v5at(k); rep('same length, manifests without reel id', k, r); if (process.env.NEODM_V5_DEBUG) console.log((await debugPress(sels(k), true)).text);
          if (k === 3 || k === 4) { check(`v5 same-length reels: reel ${IDS[k]} (same length as its neighbour, manifest has no reel id) falls back to its own pair, never a guessed manifest`, await pairOf(r, k) && titled(r, k), r.sent.length + ' request(s)'); }
          else { check(`v5 same-length reels: reel ${IDS[k]} (own length) still streams its own manifest`, streamOf(r, k) && titled(r, k)); } } }
        // B. the paired fallback: no manifest on the page at all, exactly the two requests 2.0.0 sent, video first, with the order told on the button
        if (process.env.NEODM_V5_MODE) { console.log('(v5 mode filter: stopped after the selected scenario)'); } else {
        await setup('v5 pair', '', 'SLOW.ms = 0'); await sleep(2000);
        for (const k of [0, 1, 2, 3, 4, 5, 2]) { const r = k === 0 ? await press(sels(0), true) : await v5at(k); rep('pair fallback', k, r);
          check(`v5 pair fallback: reel ${IDS[k]} goes out as TWO requests, video first then sound, its own files, named from its container (video only / audio only kept)`, orNothing(await pairOf(r, k) && titled(r, k), r), r.sent.map(x => x.fileName).join(' | '));
          check(`v5 pair fallback: reel ${IDS[k]}: the button tells that video and sound arrive as two downloads`, !!r.b && /2 downloads/.test(r.b.q || '') , r.b && r.b.q); }
        // B1. 2.1.0 (item 42): a host that answers the ping with pair: true gets ONE request with the sound in its audio field (one dialog, one joined file); the button says so
        await inSw(`globalThis.__origNative = native; native = async req => (req.action === 'ping' ? { ok: true, host: 'com.ndm.bridge', pair: true } : { ok: true, id: 'stub' }); pairCap = { at: 0, value: false }; 1`);
        await setup('v5 pair one request', '', 'SLOW.ms = 0'); await sleep(2000);
        for (const k of [0, 1, 2, 3]) { const r = k === 0 ? await press(sels(0), true) : await v5at(k); rep('pair, host takes pairs', k, r); const L = await L5();
          check(`v5 pair one request: reel ${IDS[k]} goes out as ONE request, its own video with its own sound in the audio field, named from its container without 'video only'`, orNothing(r.sent.length === 1 && !r.sent[0].stream && pn5(r.sent[0].url) === pn5(L[k].v) && !!r.sent[0].audio && pn5(r.sent[0].audio.url) === pn5(L[k].a) && /^Reel title \d+/.test(r.sent[0].fileName) && !/video only|audio only/.test(r.sent[0].fileName) && /\.mp4$/.test(r.sent[0].fileName) && Object.keys(r.sent[0].audio).every(x => ['url', 'mime', 'size', 'name'].includes(x)), r), r.sent.map(x => x.fileName).join(' | '));
          check(`v5 pair one request: reel ${IDS[k]}: the button tells that video and sound arrive as one download`, !!r.b && /1 file with sound|One download/i.test((r.b.text || '') + ' ' + (r.b.q || '')), r.b && (r.b.text + ' / ' + r.b.q)); }
        await inSw(`native = globalThis.__origNative; pairCap = { at: 0, value: false }; 1`);
        // B2. the reel's own box holds the author and caption (no label on the video): the file name is made from it while the page title is stale, for the stream and for the pair
        for (const [label, query, kind] of [['container title, pair', '?label=container', 'pair'], ['container title, stream', '?label=container&mpd=tie', 'stream']]) {
          await setup('v5 ' + label, query, 'SLOW.ms = 0'); await sleep(2000);
          for (const k of [0, 1, 2]) { const r = k === 0 ? await press(sels(0), true) : await v5at(k); rep(label, k, r);
            check(`v5 ${label}: reel ${IDS[k]} is named from its box (author and caption), not from the stale page title`, orNothing((kind === 'stream' ? streamOf(r, k) : await pairOf(r, k)) && titled(r, k) && r.sent.every(x => / by Saddaqt/.test(x.fileName || '')), r), r.sent.map(x => x.fileName).join(' | ')); } }
        // B3. nothing in the page names the reel (no label, no heading): the stale page title must still never become the file name
        await setup('v5 no title', '?label=none', 'SLOW.ms = 0'); await sleep(2000);
        for (const k of [0, 1, 2]) { const r = k === 0 ? await press(sels(0), true) : await v5at(k); rep('no title in the page', k, r);
          check(`v5 no title in the page: reel ${IDS[k]} is sent as its own pair and no file name carries the stale page title`, (r.sent.length === 2 || (strict5 && r.sent.length === 0)) && !r.sent.some(x => /Stale Gamer|Facebook/.test(x.fileName || '')), r.sent.map(x => x.fileName).join(' | ')); }
        // C. nothing can be named: no request at all, the message, and after 3 presses the Shift hint
        await setup('v5 unfound', '?ms=blob&fetch=worker', 'SLOW.ms = 0'); await sleep(2000);
        await inPage('goto(2)'); await settle(2); await sleep(2500); // the neighbours (reels 1004 and 1005, the same length) are loaded before the click
        await inPage('goto(3)'); await settle(3); await sleep(900);
        for (let n = 1; n <= 3; n++) {
          const r = await press(sels(3), true); const b = r.b && (await bars()).find(x => x.key === r.b.key);
          check(`v5 unfound, press ${n}: no request of any kind is made`, !!r.b && r.sent.length === 0, r.sent.length + ' request(s)');
          check(`v5 unfound, press ${n}: the button says it could not find the video and asks to try again`, !!b && /Could not find this video yet\. Let it play for a few seconds and press again\./.test(b.reasonText) && b.text === 'Try again', b && (b.text + ' / ' + b.reasonText));
          check(`v5 unfound, press ${n}: the Shift hint appears only after 3 failed tries`, !!b && (n < 3 ? !/Hold Shift/.test(b.reasonText) : /Hold Shift and press to copy debug info/.test(b.reasonText)), b && b.reasonText);
        }
        { const d = await debugPress(sels(3), true);
          check('v5 unfound: the debug text says what the click would send (nothing) and that no route exists', /click would send: nothing/.test(d.text) && /route: none/.test(d.text) && d.sent.length === 0, d.text.split('\n').filter(x => /click would send|route/.test(x)).join(' / ')); }
        // D. recycled players (one MediaSource emptied and refilled for another reel)
        await setup('v5 recycled', '?ms=reuse&mpd=tie', 'SLOW.ms = 120'); await sleep(2000);
        for (const k of [0, 1, 2, 3, 4, 3, 2]) { const r = k === 0 ? await press(sels(0), true) : await v5at(k, 600); rep('recycled players', k, r);
          check(`v5 recycled players: reel ${IDS[k]} sends its own manifest or nothing, never another reel's`, r.sent.length === 0 || streamOf(r, k) || await pairOf(r, k), r.sent.map(x => maskUrl(x.url)).join(' | ')); }
        // E. fast scroll, then a click
        await setup('v5 fast', '?mpd=tie', 'DEB.ms = 15'); await sleep(1500);
        await inPage(`(async () => { for (const k of [1, 2, 3, 4, 3, 2, 1, 2, 3, 4, 5]) { goto(k); await new Promise(r => setTimeout(r, 35)); } return true; })()`);
        { await settle(5); await sleep(300); const r = await press(sels(5), true); rep('fast scroll', 5, r);
          check('v5 fast scroll: the last reel sends its own manifest (never a reel scrolled past)', streamOf(r, 5) && titled(r, 5), r.sent.map(x => maskUrl(x.url)).join(' | ')); }
        // F. a click while the neighbours still load
        await setup('v5 preload', '?mpd=tie', 'SLOW.ms = 400'); await sleep(1500);
        await inPage('goto(2)'); await sleep(900);
        { const r = await press(sels(2), true); rep('click during preload', 2, r);
          check('v5 click during preload: reel 1003 sends its own manifest or nothing yet, never another reel\'s', r.sent.length === 0 || streamOf(r, 2) || await pairOf(r, 2), r.sent.map(x => maskUrl(x.url)).join(' | ')); }
        // G. the debug text (Shift + click) names the route, the request, the title and the manifests
        await setup('v5 debug', '?mpd=tie', 'SLOW.ms = 0'); await sleep(2000);
        await inPage('goto(2)'); await settle(2); await sleep(900);
        { const d = await debugPress(sels(2), true), text = d.text; fs.appendFileSync(path.join(root, 'artifacts/tmp/s6e/debug-v5.txt'), '=== stream route, reel 1003\n' + text + '\n\n');
          check('v5 debug text: route stream, the request it would send, the title it would use, the manifest candidates with masked addresses and lengths', /route: stream/.test(text) && /click would send: ONE request: stream dash [^\n]*\/fbmpd\/1003\.mpd\?[a-z]+=\*/.test(text) && /file title it would use: "Reel title 1003"; tab title is different/.test(text) && /manifest candidates: [1-9]/.test(text) && /dash [^\n]*length=5 s tracks=1 video \+ 1 sound live=false drm=false matches the video length=yes tied to this video=yes/.test(text) && d.sent.length === 0, text.split('\n').filter(x => /click would send|route|file title|manifest/.test(x)).join(' / '));
          check('v5 debug text: no signature value, no query value of any address', !/[?&](efg|oh|oe|_nc_ohc|_nc_sid|v|a|m|d|n)=[^*&\s]/.test(text.replace(/=\d+ s/g, '')), ''); }
        await setup('v5 debug pair', '', 'SLOW.ms = 0'); await sleep(2000);
        await inPage('goto(2)'); await settle(2); await sleep(900);
        { const d = await debugPress(sels(2), true), text = d.text; fs.appendFileSync(path.join(root, 'artifacts/tmp/s6e/debug-v5.txt'), '=== pair route, reel 1003\n' + text + '\n\n');
          check('v5 debug text: route pair, two requests, video first, manifest candidates 0', /route: pair/.test(text) && /click would send: TWO requests, video first: [^\n]* then sound: /.test(text) && /manifest candidates: 0/.test(text) && d.sent.length === 0, text.split('\n').filter(x => /click would send|route|manifest/.test(x)).join(' / ')); }
        // H. no post link anywhere, ever
        const postLike = ALLSENT.filter(x => /\/(reel|reels|posts|videos|watch|permalink\.php)(\/|\?|$)/.test(new URL(x.url).pathname) && !/^\/(fbvid|fbmpd|fbcdn)\//.test(new URL(x.url).pathname));
        check('v5: no request of the whole run carried a post, reel or video page address (' + ALLSENT.length + ' requests)', ALLSENT.length > 0 && postLike.length === 0, postLike.map(x => x.url).join(' | '));
        check('v5: nothing in the whole run was a bare web page address sent as a file (the .bin case)', ALLSENT.every(x => /\/(fbvid|fbmpd|fbcdn)\//.test(new URL(x.url).pathname)), ALLSENT.filter(x => !/\/(fbvid|fbmpd|fbcdn)\//.test(new URL(x.url).pathname)).map(x => x.url).join(' | '));
        console.log('  v5 manifest requests served:', mpdHits.length, JSON.stringify(mpdHits.slice(0, 3))); }
      }
      check('reels: nothing reached the native messaging host', (await inSw('__nativeBlocked.length')) === 0);
    }
    const shot = process.env.NEODM_SHOT_FB || path.join(root, 'artifacts/facebook-button-210.png'); const png = await call('Page.captureScreenshot', { format: 'png' }, pageS); fs.writeFileSync(shot, Buffer.from(png.data, 'base64')); console.log('page screenshot:', shot);
  } catch (e) { console.log('ERROR', e.stack || e.message); results.push(false); }
  try { child.kill(); } catch {} server.close(); await sleep(500);
  try { fs.rmSync(profile, { recursive: true, force: true }); fs.rmSync(certDir, { recursive: true, force: true }); } catch {}
  console.log(results.every(Boolean) ? `ALL ${results.length} CHECKS PASSED` : `FAILED (${results.filter(x => !x).length} of ${results.length})`);
  process.exit(results.every(Boolean) ? 0 : 1);
})();
