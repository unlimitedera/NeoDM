// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
'use strict';
// 2.1.0 item 36, real Chromium (not part of `npm test`). Throwaway profile, the unpacked extension/ folder, a page that imitates a YouTube video page (intercepted, nothing leaves the machine),
// the native port is a stub in the worker. Native messaging is cut off through tests/helpers/ext-safety.cjs BEFORE any page is opened or clicked.
// Env: NEODM_BROWSER=<exe>, NEODM_SHOT_DIR=<dir>, NEODM_LOOK=light|dark, NEODM_LANG=en|ar|..., NEODM_EXT=<extension folder> (default extension/; the Firefox build folder works as well).
const fs = require('node:fs'), path = require('node:path'), assert = require('node:assert/strict'), { spawn } = require('node:child_process');
const root = path.resolve(__dirname, '..');
const exe = process.env.NEODM_BROWSER || 'C:/Program Files/Google/Chrome/Application/chrome.exe';
const look = process.env.NEODM_LOOK === 'dark' ? 'dark' : 'light', lang = process.env.NEODM_LANG || 'en';
const shots = process.env.NEODM_SHOT_DIR || path.join(root, 'artifacts/s4b-2100-shots');
const scratchRoot = process.env.NEODM_TEST_SCRATCH || path.join(process.env.LOCALAPPDATA, 'hermes', 'cache', 'scratch'); fs.mkdirSync(scratchRoot, { recursive: true }); fs.mkdirSync(shots, { recursive: true });
const scratch = fs.mkdtempSync(path.join(scratchRoot, 'neodm-subs210-'));
const child = spawn(exe, [`--user-data-dir=${scratch}`, '--remote-debugging-pipe', '--enable-unsafe-extension-debugging', '--headless=new', '--no-first-run', '--no-default-browser-check', '--disable-background-networking', '--disable-component-update', `--lang=${lang}`, '--window-size=1000,640', '--host-resolver-rules=MAP * ~NOTFOUND', 'about:blank'], { stdio: ['ignore', 'ignore', 'ignore', 'pipe', 'pipe'] });
let next = 1, buffer = '', checks = 0; const pending = new Map(), events = [];
child.stdio[4].on('data', data => { buffer += data.toString(); let end; while ((end = buffer.indexOf('\0')) >= 0) { const m = JSON.parse(buffer.slice(0, end)); buffer = buffer.slice(end + 1); if (m.id && pending.has(m.id)) { const p = pending.get(m.id); pending.delete(m.id); clearTimeout(p.timer); m.error ? p.reject(new Error(m.error.message)) : p.resolve(m.result); } else for (const h of events) h(m); } });
const call = (method, params = {}, sessionId) => new Promise((resolve, reject) => { const id = next++, timer = setTimeout(() => { pending.delete(id); reject(new Error('CDP timeout: ' + method)); }, 20000); pending.set(id, { resolve, reject, timer }); child.stdio[3].write(JSON.stringify({ id, method, params, ...(sessionId ? { sessionId } : {}) }) + '\0'); });
const sleep = ms => new Promise(r => setTimeout(r, ms));
const attach = async id => (await call('Target.attachToTarget', { targetId: id, flatten: true })).sessionId;
async function evaluate(session, expression) { const r = await call('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true, userGesture: true }, session); if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description || r.exceptionDetails.text); return r.result.value; }
async function wait(fn, n = 100) { for (let i = 0; i < n; i++) { const x = await fn(); if (x) return x; await sleep(100); } throw new Error('condition timed out'); }
function check(name, ok) { assert.ok(ok, name); checks++; console.log('PASS ' + name); }
const PAGE = 'https://www.youtube.com/watch?v=aqz-KE-bpKQ';
const TRACKS = [{ code: 'en', name: 'English', auto: false, orig: false }, { code: 'fr', name: 'French', auto: false, orig: false }, { code: 'ar', name: 'Arabic', auto: false, orig: false }, { code: 'en-orig', name: 'English (Original)', auto: true, orig: true }, { code: 'de', name: 'German', auto: true, orig: false }];
(async () => {
  try {
    console.log('BROWSER=' + (await call('Browser.getVersion')).product + ' look=' + look + ' lang=' + lang);
    const id = (await call('Extensions.loadUnpacked', { path: process.env.NEODM_EXT || path.join(root, 'extension') })).id;
    const sw = await wait(async () => (await call('Target.getTargets')).targetInfos.find(t => t.type === 'service_worker' && t.url === `chrome-extension://${id}/background.js`));
    const worker = await attach(sw.targetId);
    await require('./helpers/ext-safety.cjs').guardWorker(e => evaluate(worker, e), id); // SAFETY: before any page exists
    await evaluate(worker, `(() => {
      globalThis.__native = []; globalThis.__mode = 'ok';
      chrome.cookies.getAll = async () => { throw Error('no cookies in the subtitle lookup'); };
      chrome.runtime.connectNative = () => {
        const listeners = []; let disconnect;
        return { onMessage: { addListener: f => listeners.push(f) }, onDisconnect: { addListener: f => { disconnect = f; } }, disconnect: () => {}, postMessage: req => {
          __native.push(JSON.parse(JSON.stringify(req))); const emit = r => listeners.forEach(f => f(r));
          if (req.action === 'ping') queueMicrotask(() => emit({ ok: true, youtube: true, browser: true, playlist: true, subs: true }));
          else if (req.action === 'browser-sites') queueMicrotask(() => emit({ ok: true, sites: [] }));
          else if (req.action === 'subtitle-tracks') queueMicrotask(() => emit(__mode === 'noapp' ? { ok: false, error: 'no_app' } : { ok: true, tracks: ${JSON.stringify(TRACKS)} }));
          else queueMicrotask(() => emit({ ok: true, id: 'stub' }));
        } };
      }; return true; })()`);
    const page = (await call('Target.createTarget', { url: 'about:blank' })).targetId, ps = await attach(page);
    await call('Page.enable', {}, ps);
    const bg = look === 'dark' ? '#0f0f0f' : '#ffffff', fg = look === 'dark' ? '#f1f1f1' : '#0f0f0f';
    events.push(m => { if (m.method === 'Fetch.requestPaused' && m.sessionId === ps) call('Fetch.fulfillRequest', { requestId: m.params.requestId, responseCode: 200, responseHeaders: [{ name: 'Content-Type', value: 'text/html; charset=utf-8' }], body: Buffer.from(`<!doctype html><meta charset=utf-8><title>A video - YouTube</title><body style="margin:0;background:${bg};color:${fg};font:16px sans-serif"><h2 style="margin:12px 24px">A watch page</h2><video controls style="display:block;margin:0 24px;width:640px;height:360px;background:#222"></video><p style="margin:12px 24px">Description of the video.</p>`).toString('base64') }, ps).catch(() => {}); });
    await call('Fetch.enable', { patterns: [{ urlPattern: '*' }] }, ps);
    await call('Page.navigate', { url: PAGE }, ps); await call('Target.activateTarget', { targetId: page }); await call('DOM.enable', {}, ps); await sleep(1200);
    const nodesOf = async () => (await call('DOM.getFlattenedDocument', { depth: -1, pierce: true }, ps)).nodes;
    const centre = async n => { const b = await call('DOM.getBoxModel', { backendNodeId: n.backendNodeId }, ps).catch(() => null); return b && { x: (b.model.content[0] + b.model.content[4]) / 2, y: (b.model.content[1] + b.model.content[5]) / 2 }; };
    const press = async p => { await call('Input.dispatchMouseEvent', { type: 'mouseMoved', x: p.x, y: p.y }, ps); for (const type of ['mousePressed', 'mouseReleased']) await call('Input.dispatchMouseEvent', { type, x: p.x, y: p.y, button: 'left', buttons: type === 'mousePressed' ? 1 : 0, clickCount: 1 }, ps); };
    const find = async pred => { await call('Input.dispatchMouseEvent', { type: 'mouseMoved', x: 300, y: 200 }, ps); const n = (await nodesOf()).find(pred); return n ? { n, p: await centre(n) } : null; };
    const attr = (n, key) => { const a = n.attributes || []; const i = a.indexOf(key); return i >= 0 ? a[i + 1] : undefined; };
    const caret = await wait(() => find(n => n.nodeName === 'BUTTON' && (n.attributes || []).includes('aria-haspopup') && /\bc\b/.test(attr(n, 'class') || '')).then(r => r && r.p ? r : null));
    check('a vector options button sits beside the send button on a YouTube video', !!caret);
    await call('Input.dispatchMouseEvent', { type: 'mouseMoved', x: 300, y: 200 }, ps);
    await press(caret.p); await sleep(500);
    const tabs = await wait(async () => { const t = (await nodesOf()).filter(n => n.nodeName === 'BUTTON' && attr(n, 'role') === 'tab'); return t.length === 3 ? t : null; });
    check('three tabs: Whole video, With subtitles, Subtitles only', tabs.length === 3);
    check('the tabs carry vector icons, not emoji', (await nodesOf()).filter(n => n.nodeName === 'svg' || n.nodeName === 'path').length >= 4);
    check('opening the options asks for no languages until a subtitle tab is chosen', (await evaluate(worker, '__native.filter(r => r.action === "subtitle-tracks").length')) === 0);
    const tabPos = async which => { const t = (await nodesOf()).filter(n => n.nodeName === 'BUTTON' && attr(n, 'role') === 'tab'); return centre(t[which]); };
    await call('Page.captureScreenshot', { format: 'png' }, ps).then(r => fs.writeFileSync(path.join(shots, `ribbon-whole-${lang}-${look}.png`), Buffer.from(r.data, 'base64')));
    await press(await tabPos(1)); await sleep(900);
    const asked = await evaluate(worker, '__native.filter(r => r.action === "subtitle-tracks")');
    check('the With subtitles tab asks the app once, with the page address and the browser language only', asked.length === 1 && asked[0].url === PAGE && Object.keys(asked[0]).every(k => ['action', 'url', 'lang'].includes(k)));
    const select = await wait(async () => (await nodesOf()).find(n => n.nodeName === 'SELECT'));
    const options = (await nodesOf()).filter(n => n.nodeName === 'OPTION').length;
    check('the language list has every track the app gave', options === TRACKS.length);
    const picked = await call('Runtime.callFunctionOn', { objectId: (await call('DOM.resolveNode', { backendNodeId: select.backendNodeId }, ps)).object.objectId, functionDeclaration: 'function(){ return this.options[this.selectedIndex].textContent; }', returnByValue: true }, ps);
    check('the default language is chosen by the rule (browser language, written first)', /\((en|ar)\)/.test(picked.result.value));
    check('automatic tracks are marked', (await call('Runtime.callFunctionOn', { objectId: (await call('DOM.resolveNode', { backendNodeId: select.backendNodeId }, ps)).object.objectId, functionDeclaration: 'function(){ return [...this.options].filter(o => o.textContent.includes("\\u00b7")).length; }', returnByValue: true }, ps)).result.value === 2);
    await call('Page.captureScreenshot', { format: 'png' }, ps).then(r => fs.writeFileSync(path.join(shots, `ribbon-with-${lang}-${look}.png`), Buffer.from(r.data, 'base64')));
    await press(await tabPos(2)); await sleep(400);
    await call('Page.captureScreenshot', { format: 'png' }, ps).then(r => fs.writeFileSync(path.join(shots, `ribbon-only-${lang}-${look}.png`), Buffer.from(r.data, 'base64')));
    const vtt = (await nodesOf()).find(n => n.nodeName === 'BUTTON' && attr(n, 'data-fmt') === 'vtt'); await press(await centre(vtt)); await sleep(300);
    const send = (await nodesOf()).find(n => n.nodeName === 'BUTTON' && attr(n, 'data-act') === 'send'); await press(await centre(send));
    await wait(() => evaluate(worker, '__native.filter(r => r.youtube).length === 1'));
    const sent = await evaluate(worker, '__native.filter(r => r.youtube)[0]');
    check('Send carries the choice with the page link: only, language, SRT/VTT', sent.url === PAGE && sent.subs && sent.subs.mode === 'only' && sent.subs.fmt === 'vtt' && typeof sent.subs.lang === 'string' && Object.keys(sent.subs).every(k => ['mode', 'lang', 'auto', 'fmt'].includes(k)));
    check('no cookies were read for the lookup or the handoff', (await evaluate(worker, '__native.every(r => !("cookie" in r))')));
    const stored = await evaluate(worker, 'chrome.storage.local.get(["subsLast","subsFmt"])'); await sleep(200);
    check('the pick is remembered for next time', typeof (await evaluate(worker, 'chrome.storage.local.get(["subsLast","subsFmt"])')).subsLast === 'string');
    // the app is not running: graceful text, the whole-video send still works
    await evaluate(worker, '__mode = "noapp"; 0'); await call('Page.navigate', { url: 'https://www.youtube.com/watch?v=abcdefghijk' }, ps); await sleep(1200);
    const c2 = await wait(() => find(n => n.nodeName === 'BUTTON' && (n.attributes || []).includes('aria-haspopup') && /\bc\b/.test(attr(n, 'class') || '')).then(r => r && r.p ? r : null));
    await wait(async () => { if ((await nodesOf()).some(n => n.nodeName === 'BUTTON' && attr(n, 'role') === 'tab')) return true; const c = await find(n => n.nodeName === 'BUTTON' && (n.attributes || []).includes('aria-haspopup') && /\bc\b/.test(attr(n, 'class') || '')); if (c && c.p) await press(c.p); await sleep(500); return false; }, 40);
    await press(await tabPos(1)); await sleep(1500);
    const wanted = JSON.parse(fs.readFileSync(path.join(root, 'extension/_locales', lang === 'pt' ? 'pt_BR' : lang, 'messages.json'), 'utf8')).ytsub_unavailable.message; // the ribbon is in a closed shadow root: read its text through the accessibility tree
    const ax = (await call('Accessibility.getFullAXTree', {}, ps)).nodes.map(n => (n.name && n.name.value) || '').join('|');
    check('the app not running gives the plain sentence in the browser language, no error', ax.includes(wanted));
    await call('Page.captureScreenshot', { format: 'png' }, ps).then(r => fs.writeFileSync(path.join(shots, `ribbon-noapp-${lang}-${look}.png`), Buffer.from(r.data, 'base64')));
    console.log('RESULT ' + checks + ' checks passed'); child.kill(); await sleep(500); try { fs.rmSync(scratch, { recursive: true, force: true }); } catch {} process.exit(0);
  } catch (e) { console.log('FAIL ' + (e.stack || e)); try { child.kill(); } catch {} process.exit(1); }
})();
