// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
'use strict';
/* Facebook Reels imitation for the 2.1.0 smoke test (tests/extension-v210-facebook-smoke.cjs). One page, served for /reel/<id>:
   - a vertical scroll-snap container with 6 reels, a pool of 5 live <video> elements (1 behind, the current one, 3 AHEAD) that are recycled while scrolling; every reel has its own length (DUR), reels 1004 and 1005 the same one;
   - every reel has its own signed fbcdn-style links (video-only and audio-only track), played through MediaSource in 256 KB pieces (bytestart/byteend + Range);
   - the neighbours (3 ahead, 1 behind) are requested BEFORE the user scrolls to them (paused, buffered); when a neighbour becomes the current reel it keeps its element and loads the rest;
   - history.pushState to /reel/<id> on every settled scroll (the delay can be set); a UI layer with the title and the reel's own link sits over every reel;
   - ?fetch=worker reads the pieces in a Web Worker (the page's fetch hooks see nothing); ?tag=copy appends a copy of every piece (the bytes lose their request tag);
   - modes (query ?ms=): new (a new MediaSource per reel, default), reuse (the same MediaSource and SourceBuffers are emptied and refilled for another reel), direct (the element gets the signed link as its own http address), blob (the whole file is fetched, the element plays a blob of it; no MediaSource; with &fetch=worker the file is fetched inside a Web Worker), wmse (the MediaSource lives in a Web Worker and the element gets its handle as srcObject: nothing of it is visible to the page's hooks, the element has no src).
   Page knobs for the test: window.SLOW.ms (delay before each piece), window.DEB.ms (scroll settle), window.PUSH.ms (delay of pushState), window.LINKSV (the signed links per reel index), window.poolInfo(). */
const IDS = ['1001', '1002', '1003', '1004', '1005', '1006'];
// the files behind the signed names: reel k plays rv<k+1>.mp4 and ra<k+1>.mp4 (made by ensureMedia below with ffmpeg, in artifacts/tmp/fbsigned). Every reel has its own length; reels 1004 and 1005 have the SAME length (the ambiguity case).
const DURS = [3, 4, 5, 6, 6, 7];
const VIDEO_FILES = DURS.map((_, k) => 'rv' + (k + 1) + '.mp4'), AUDIO_FILES = DURS.map((_, k) => 'ra' + (k + 1) + '.mp4');
function ensureMedia(dir) { // makes the fragmented MP4 tracks that are missing (needs ffmpeg on the PATH or FFMPEG)
  const fs = require('fs'), path = require('path'), { spawnSync } = require('child_process'); fs.mkdirSync(dir, { recursive: true });
  const ff = process.env.FFMPEG || 'ffmpeg', fl = 'frag_keyframe+empty_moov+default_base_moof+global_sidx';
  DURS.forEach((d, k) => {
    const v = path.join(dir, VIDEO_FILES[k]), a = path.join(dir, AUDIO_FILES[k]);
    if (!fs.existsSync(v)) spawnSync(ff, ['-v', 'error', '-y', '-f', 'lavfi', '-i', 'testsrc2=size=640x360:rate=24:duration=' + d, '-c:v', 'libx264', '-profile:v', 'baseline', '-level', '3.0', '-pix_fmt', 'yuv420p', '-b:v', '2500k', '-g', '24', '-movflags', fl, '-f', 'mp4', v], { stdio: 'ignore' });
    if (!fs.existsSync(a)) spawnSync(ff, ['-v', 'error', '-y', '-f', 'lavfi', '-i', 'sine=frequency=' + (300 + k * 90) + ':duration=' + d, '-c:a', 'aac', '-b:a', '64k', '-movflags', fl, '-f', 'mp4', a], { stdio: 'ignore' });
  });
  // two longer tracks for the feed fixture's DASH scenarios (the audio is bigger than one 256 KB piece, so a piece address is never a whole file)
  for (const [n, d] of [[1, 12], [2, 16]]) {
    const v = path.join(dir, 'dv' + n + '.mp4'), a = path.join(dir, 'da' + n + '.mp4');
    if (!fs.existsSync(v)) spawnSync(ff, ['-v', 'error', '-y', '-f', 'lavfi', '-i', 'testsrc2=size=640x360:rate=24:duration=' + d, '-c:v', 'libx264', '-profile:v', 'baseline', '-level', '3.0', '-pix_fmt', 'yuv420p', '-b:v', '2500k', '-g', '24', '-movflags', fl, '-f', 'mp4', v], { stdio: 'ignore' });
    if (!fs.existsSync(a)) spawnSync(ff, ['-v', 'error', '-y', '-f', 'lavfi', '-i', 'sine=frequency=' + (500 + n * 100) + ':duration=' + d, '-c:a', 'aac', '-b:a', '320k', '-movflags', fl, '-f', 'mp4', a], { stdio: 'ignore' });
  }
  return ['dv1', 'da1', 'dv2', 'da2'].every(n => fs.existsSync(path.join(dir, n + '.mp4'))) && DURS.every((_, k) => fs.existsSync(path.join(dir, VIDEO_FILES[k])) && fs.existsSync(path.join(dir, AUDIO_FILES[k])));
}
const signedEntries = () => { const out = {}; IDS.forEach((_, k) => { out['fbr' + (k + 1) + 'v'] = [VIDEO_FILES[k], 'dash_h264-basic-gen2_360p_video']; out['fbr' + (k + 1) + 'a'] = [AUDIO_FILES[k], 'dash_ln_heaac_vbr3_audio']; }); return out; };
const reelsHtml = String.raw`<!doctype html><meta charset=utf-8><title>Stale Gamer Title | Facebook</title><style>
html,body{margin:0;height:100%;overflow:hidden;font:14px sans-serif;background:#000}
#rc{position:fixed;left:0;top:0;right:0;bottom:0;overflow-y:scroll;scroll-snap-type:y mandatory}
#track{position:relative;width:100%}
.reel{position:relative;width:100%;scroll-snap-align:start;scroll-snap-stop:always}
video{position:absolute;left:300px;width:400px;height:640px;background:#111;object-fit:cover}
.vw{position:absolute;left:0;width:100%;height:640px}.vw video{top:0}.vw h2{position:absolute;left:310px;top:8px;margin:0;font-size:13px;color:#fff;z-index:2;pointer-events:none}
.ui{position:absolute;left:300px;top:20px;width:400px;height:640px;pointer-events:none;color:#fff}
.ui h3{position:absolute;left:12px;bottom:56px;margin:0;font-size:15px;text-shadow:0 0 4px #000}
.ui a,.ui button{pointer-events:auto;position:absolute;left:12px;bottom:20px;color:#9cf}
.ui button{left:auto;right:12px}
</style>
<div id="rc"><div id="track"></div></div>
<script>
const IDS = ${JSON.stringify(IDS)}, DUR = ${JSON.stringify(DURS)}, H = innerHeight, N = IDS.length, Q = new URLSearchParams(location.search), MODE = Q.get('ms') || 'new', FETCH = Q.get('fetch') || 'page', TAGCOPY = Q.get('tag') === 'copy', MPDM = Q.get('mpd') || '', WRAP = Q.get('label') === 'container'; // label=container: no aria-label on the video; every video sits in its own box with the reel's author and caption as a heading (like a reel container)
const ERRS = []; addEventListener('unhandledrejection', e => ERRS.push(String(e.reason && e.reason.stack || e.reason)));
const SLOW = { ms: 0 }, DEB = { ms: 60 }, PUSH = { ms: 0 }, SIZES = {}, LINKS = {}, LINKSV = {}, sleep = ms => new Promise(r => setTimeout(r, ms));
const track = document.getElementById('track'), rc = document.getElementById('rc'); track.style.height = (N * H) + 'px';
IDS.forEach((id, k) => { const s = document.createElement('section'); s.className = 'reel'; s.style.height = H + 'px'; s.dataset.k = k; s.innerHTML = '<div class="ui"><h3>Reel title ' + id + '</h3><a href="/reel/' + id + '/">reel ' + id + '</a><button type="button">Like</button></div>'; track.append(s); });
async function sign(name) { const [u, n] = (await (await fetch('/api/sign?n=' + name)).text()).split(String.fromCharCode(10)); SIZES[u] = +n; return u; }
const MPDLOG = [];
function linksOf(k) { return LINKS[k] || (LINKS[k] = (async () => { const o = { v: await sign('fbr' + (k + 1) + 'v'), a: await sign('fbr' + (k + 1) + 'a') }; LINKSV[k] = o;
  if (MPDM) { /* what real Facebook also gives the player: a DASH manifest (video and sound representation, signed BaseURLs). mpd=tie: its BaseURLs are the files the player reads; mpd=dur: other signed addresses (only its length and the reel id in its address tie it to the reel); mpd=dur-noid: no reel id in the address either. */
    const q = new URLSearchParams({ m: MPDM, d: String(DUR[k]), n: String(k + 1), v: new URL(o.v, location.href).href, a: new URL(o.a, location.href).href }), name = MPDM.endsWith('noid') ? 'm' + Math.random().toString(36).slice(2, 8) : IDS[k];
    try { await (await fetch('/fbmpd/' + name + '.mpd?' + q)).text(); MPDLOG.push(name); } catch (e) { ERRS.push('mpd ' + e); } }
  return o; })()); }
let worker = null; const wait = new Map(); let wseq = 0;
function wfetch(url, a, b) { // the pieces are read inside a Web Worker and handed over without a copy: the page's own fetch hooks never see these requests or bytes
  if (!worker) { const src = 'self.onmessage = async e => { const d = e.data; const r = await fetch(d.url + "&bytestart=" + d.a + "&byteend=" + d.b, { headers: { Range: "bytes=" + d.a + "-" + d.b } }); const buf = await r.arrayBuffer(); self.postMessage({ id: d.id, buf }, [buf]); };'; worker = new Worker(URL.createObjectURL(new Blob([src], { type: 'text/javascript' }))); worker.onmessage = e => { const f = wait.get(e.data.id); wait.delete(e.data.id); f(e.data.buf); }; }
  return new Promise(res => { const id = ++wseq; wait.set(id, res); worker.postMessage({ id, url: new URL(url, location.href).href, a, b }); });
}
function wblob(url) { // the whole file is read inside a Web Worker (page hooks see nothing) and handed over as a blob
  const src = 'self.onmessage = async e => { const r = await fetch(e.data.url); self.postMessage({ blob: await r.blob() }); };';
  return new Promise(res => { const w = new Worker(URL.createObjectURL(new Blob([src], { type: 'text/javascript' }))); w.onmessage = e => { res(e.data.blob); w.terminate(); }; w.postMessage({ url: new URL(url, location.href).href }); });
}
const WSRC = '(' + (function () {
  let ms = null, sbV = null, sbA = null; const got = { v: 0, a: 0 };
  const once = (t, n) => new Promise(r => t.addEventListener(n, r, { once: true }));
  self.onmessage = async e => { const d = e.data;
    if (d.cmd === 'init') { ms = new MediaSource(); self.postMessage({ handle: ms.handle }, [ms.handle]); await once(ms, 'sourceopen'); ms.duration = d.dur; sbV = ms.addSourceBuffer('video/mp4; codecs="avc1.42c01e"'); sbA = ms.addSourceBuffer('audio/mp4; codecs="mp4a.40.2"'); self.postMessage({ ready: 1 }); }
    if (d.cmd === 'feed') {
      for (const [t, sb] of [['v', sbV], ['a', sbA]]) { const total = d.sizes[t], limit = d.full ? total : Math.min(total, t === 'v' ? 524288 : 262144);
        while (got[t] < limit) { const a = got[t], b = a + 262143; const buf = await (await fetch(d.urls[t] + '&bytestart=' + a + '&byteend=' + b, { headers: { Range: 'bytes=' + a + '-' + b } })).arrayBuffer(); if (sb.updating) await once(sb, 'updateend'); sb.appendBuffer(buf); await once(sb, 'updateend'); got[t] = b + 1; } }
      if (d.full) { try { ms.endOfStream(); } catch (x) {} } self.postMessage({ done: d.id });
    }
  };
}).toString() + ')()';
const wms = new Map(); let wmsSeq = 0;
function wmseStart(p, k, tok) { // a Web Worker owns the MediaSource; the page only holds the handle
  if (p.w) { p.w.terminate(); p.w = null; }
  const w = p.w = new Worker(URL.createObjectURL(new Blob([WSRC], { type: 'text/javascript' }))); const pend = new Map();
  const ready = new Promise(res => { w.onmessage = e => { if (e.data.handle) { p.v.srcObject = e.data.handle; } else if (e.data.ready) res(); else if (e.data.done) { const f = pend.get(e.data.done); if (f) f(); } }; });
  w.postMessage({ cmd: 'init', dur: DUR[k] });
  p.wfeed = async full => { const L = await linksOf(k); await ready; if (p.tok !== tok) return; await new Promise(res => { const id = ++wmsSeq; pend.set(id, res); w.postMessage({ cmd: 'feed', id, full, urls: { v: new URL(L.v, location.href).href, a: new URL(L.a, location.href).href }, sizes: { v: SIZES[L.v], a: SIZES[L.a] } }); }); };
  return p.wfeed(false);
}
const once = (t, n) => new Promise(r => t.addEventListener(n, r, { once: true }));
const pool = [0, 1, 2, 3, 4].map(i => { const v = document.createElement('video'); v.id = 'pv' + i; v.muted = true; v.loop = true; v.setAttribute('playsinline', ''); v.style.top = '-2000px'; let w = null; if (WRAP) { w = document.createElement('div'); w.className = 'vw'; w.style.top = '-2000px'; v.style.top = '0'; const h = document.createElement('h2'); w.append(h, v); track.append(w); } else track.append(v); return { w, v, k: -1, tok: 0, got: { v: 0, a: 0 }, chain: Promise.resolve(), ms: null, sbV: null, sbA: null, url: '', ended: false }; });
async function feed(p, k, tok, upto) {
  const L = await linksOf(k); if (p.tok !== tok) return;
  for (const [t, sb] of [['v', p.sbV], ['a', p.sbA]]) {
    const url = L[t], total = SIZES[url], limit = upto === 'preload' ? (t === 'v' ? 524288 : 262144) : total;
    while (p.got[t] < Math.min(limit, total)) {
      if (p.tok !== tok) return;
      const a = p.got[t], b = a + 262143; if (SLOW.ms) await sleep(SLOW.ms);
      let buf = FETCH === 'worker' ? await wfetch(url, a, b) : await (await fetch(url + '&bytestart=' + a + '&byteend=' + b, { headers: { Range: 'bytes=' + a + '-' + b } })).arrayBuffer();
      if (p.tok !== tok) return; if (TAGCOPY) buf = buf.slice(0); if (sb.updating) await once(sb, 'updateend');
      sb.appendBuffer(buf); await once(sb, 'updateend'); p.got[t] = b + 1;
    }
  }
  if (upto !== 'preload' && !p.ended && p.tok === tok && p.ms) { try { p.ms.endOfStream(); } catch (e) {} p.ended = true; }
}
async function emptyBuffers(p) { for (const sb of [p.sbV, p.sbA]) { try { if (p.ms.readyState === 'ended') {} sb.abort(); } catch (e) {} if (sb.updating) await once(sb, 'updateend'); try { sb.remove(0, 1e9); await once(sb, 'updateend'); } catch (e) {} try { sb.timestampOffset = 0; } catch (e) {} } }
function assign(p, k) {
  p.tok++; const tok = p.tok; p.k = k; p.v.dataset.reel = String(k); if (p.w) { p.w.querySelector('h2').textContent = 'Reel title ' + IDS[k] + ' by Saddaqt'; p.w.style.top = (k * H + 20) + 'px'; } else { if (Q.get('label') !== 'none') p.v.setAttribute('aria-label', 'Reel title ' + IDS[k]); p.v.style.top = (k * H + 20) + 'px'; } p.got = { v: 0, a: 0 }; p.ended = false; p.v.pause();
  p.chain = (async () => {
    if (MODE === 'blob') { const L = await linksOf(k); const blob = FETCH === 'worker' ? await wblob(L.v) : await (await fetch(L.v)).blob(); if (p.tok !== tok) return; if (p.url) URL.revokeObjectURL(p.url); p.url = URL.createObjectURL(blob); p.v.src = p.url; p.v.load(); return; }
    if (MODE === 'direct') { const L = await linksOf(k); if (p.tok !== tok) return; p.v.src = L.v; p.v.load(); return; }
    if (MODE === 'wmse') { if (p.url) { URL.revokeObjectURL(p.url); p.url = ''; } return wmseStart(p, k, tok); }
    if (MODE === 'reuse' && p.ms) { await emptyBuffers(p); if (p.tok !== tok) return; try { p.v.currentTime = 0; } catch (e) {} }
    else {
      if (p.url) URL.revokeObjectURL(p.url);
      p.ms = new MediaSource(); p.url = URL.createObjectURL(p.ms); p.v.src = p.url; await once(p.ms, 'sourceopen'); if (p.tok !== tok) return;
      p.ms.duration = DUR[k]; p.sbV = p.ms.addSourceBuffer('video/mp4; codecs="avc1.42c01e"'); p.sbA = p.ms.addSourceBuffer('audio/mp4; codecs="mp4a.40.2"');
    }
    await feed(p, k, tok, 'preload');
  })();
}
let cur = -1;
function activate(n) {
  if (n === cur || n < 0 || n >= N) return; cur = n;
  const need = [n - 1, n, n + 1, n + 2, n + 3].filter(k => k >= 0 && k < N);
  for (const k of need) if (!pool.some(p => p.k === k)) assign(pool.find(p => !need.includes(p.k)), k);
  for (const p of pool) {
    if (p.k === n) { p.chain = p.chain.then(() => MODE === 'wmse' ? p.wfeed(true) : feed(p, n, p.tok, 'full')); p.v.dataset.active = '1'; p.v.play().catch(() => {}); }
    else { p.v.pause(); p.v.dataset.active = ''; }
  }
  setTimeout(() => { if (cur === n && location.pathname !== '/reel/' + IDS[n]) history.pushState({ k: n }, '', '/reel/' + IDS[n]); }, PUSH.ms);
}
let deb = 0; rc.addEventListener('scroll', () => { clearTimeout(deb); deb = setTimeout(() => activate(Math.round(rc.scrollTop / H)), DEB.ms); });
function goto(k) { rc.scrollTo({ top: k * H, behavior: 'instant' }); return true; }
function poolInfo() { return pool.map(p => ({ id: p.v.id, k: p.k, paused: p.v.paused, t: Math.round(p.v.currentTime * 10) / 10, rs: p.v.readyState, dur: Math.round(p.v.duration * 100) / 100, got: p.got, src: p.v.currentSrc.slice(0, 12) })); }
history.replaceState({ k: 0 }, '', '/reel/' + IDS[0]); activate(0);
</script>`;
module.exports = { IDS, DURS, reelsHtml, signedEntries, ensureMedia };
