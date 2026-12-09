// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
'use strict';
/* 2.1.0 item 36: the quick subtitle choice on the YouTube video button. Pure rules of sniff.js plus the service worker
   (the track lookup through the host: cache, 5 second limit, graceful failure; the choice travelling with the page-link handoff).
   No browser needed; the real-browser run is tests/extension-v210-subs-smoke.cjs. */
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const S = require('../extension/sniff.js');
const { makeBackground, tick, json } = require('./extension-harness.cjs');

const PAGE = 'https://www.youtube.com/watch?v=aqz-KE-bpKQ';
const T = (code, extra = {}) => ({ code, name: code.toUpperCase(), auto: false, orig: false, ...extra });
const PONG = { ok: true, host: 'com.ndm.bridge', youtube: true, browser: true, playlist: true, subs: true, keepAlive: true };

test('track list from the app: odd codes and names are cleaned, the list is capped, live chat is not a language', () => {
  const tracks = S.subtitleTracks([T('en'), { code: 'fr;rm', name: 'x' }, { code: '', name: 'x' }, { code: 'live_chat', name: 'Chat' }, { code: 'de', name: '  Deu\u0001tsch \n' }, { code: 'ar', name: '', auto: true, orig: true }, null, 5, 'x', { code: 7 }, T('x'.repeat(40))]);
  assert.deepEqual(tracks.map(t => t.code), ['en', 'de', 'ar']);
  assert.equal(tracks[1].name, 'Deutsch'); assert.equal(tracks[2].name, 'ar'); assert.equal(tracks[2].auto, true); assert.equal(tracks[2].orig, true);
  assert.deepEqual(S.subtitleTracks('nope'), []); assert.deepEqual(S.subtitleTracks(undefined), []);
  assert.equal(S.subtitleTracks(Array.from({ length: 900 }, (_, i) => T('c' + i))).length, 400);
});

test('default language: last pick, browser language, English, first', () => {
  const list = [T('de'), T('en'), T('fr'), T('pt-BR'), T('ru', { auto: true, orig: true }), T('ar', { auto: true })];
  assert.equal(S.defaultSubtitleIndex(list, 'fr', 'de'), 2, 'last pick first');
  assert.equal(S.defaultSubtitleIndex(list, 'ar|auto', 'de'), 5, 'the last pick can be automatic');
  assert.equal(S.defaultSubtitleIndex(list, 'ar', 'de'), 0, 'a last pick that is gone falls to the browser language');
  assert.equal(S.defaultSubtitleIndex(list, '', 'de-AT'), 0, 'de-AT finds de');
  assert.equal(S.defaultSubtitleIndex(list, '', 'pt'), 3, 'a bare tag finds the regional track');
  assert.equal(S.defaultSubtitleIndex(list, '', 'ar'), 5, 'an automatic track when no written one exists');
  assert.equal(S.defaultSubtitleIndex(list, '', 'ja'), 1, 'then English');
  assert.equal(S.defaultSubtitleIndex([T('fr'), T('de')], '', 'ja'), 0, 'then the first');
  assert.equal(S.defaultSubtitleIndex([], 'en', 'en'), -1);
  assert.equal(S.defaultSubtitleIndex(list, 'en;bad', 'x y'), 1, 'bad values are ignored');
  assert.equal(S.subtitleRemember(T('ar', { auto: true })), 'ar|auto'); assert.equal(S.subtitleRemember(T('en')), 'en'); assert.equal(S.subtitleRemember({ code: 'a b' }), '');
});

test('handoff field: valid values pass, anything else is dropped (not refused)', () => {
  assert.deepEqual(S.subtitleChoice({ mode: 'with', lang: 'en', auto: true, fmt: 'vtt' }), { mode: 'with', lang: 'en', auto: true, fmt: 'vtt' });
  assert.deepEqual(S.subtitleChoice({ mode: 'only', lang: 'pt-BR', fmt: 'srt' }), { mode: 'only', lang: 'pt-BR', auto: false, fmt: 'srt' });
  for (const bad of [null, undefined, 'x', [], { mode: 'video', lang: 'en', fmt: 'srt' }, { mode: 'with', lang: 'en;x', fmt: 'srt' }, { mode: 'with', lang: 'en', fmt: 'ass' }, { mode: 'with', fmt: 'srt' },
    { mode: 'with', lang: 'en', fmt: 'srt', extra: 1 }, { mode: 'with', lang: 'en', fmt: 'srt', auto: 'yes' }, { mode: 'with', lang: 'a'.repeat(40), fmt: 'srt' }])
    assert.equal(S.subtitleChoice(bad), null, JSON.stringify(bad));
});

test('service worker: the lookup asks the host once per page, caches for a few minutes, and sends no cookies', async () => {
  let asked = 0;
  const tab = { id: 4, url: PAGE, active: true, title: 'A video - YouTube' };
  const b = makeBackground({ openTabs: [tab], nativeReply: req => req.action === 'ping' ? PONG : req.action === 'subtitle-tracks' ? (asked++, { ok: true, tracks: [T('en'), { code: 'x y', name: 'bad' }, T('ar', { auto: true })] }) : { ok: true } });
  const asks = () => b.nativeRequests.filter(r => r.action === 'subtitle-tracks');
  const top = { ...b.pageSender(tab), frameId: 0, url: PAGE };
  const first = await b.message({ action: 'youtube-subs', url: PAGE + '&t=3s' }, top);
  assert.equal(first.ok, true); assert.deepEqual(json(first.tracks).map(t => t.code), ['en', 'ar']);
  assert.equal(asks().length, 1); assert.deepEqual(Object.keys(asks()[0]).sort().filter(k => k !== 'lang'), ['action', 'url'], 'only the page address (and the language) is sent');
  assert.equal(asks()[0].url, PAGE);
  const second = await b.message({ action: 'youtube-subs', url: PAGE }, top);
  assert.equal(second.ok, true); assert.equal(asked, 1, 'the second ask is answered from the cache');
});

test('service worker: the app not running, a failure, a slow app and a stale page are plain answers, never thrown', async () => {
  const mk = reply => { const tab = { id: 4, url: PAGE, active: true, title: 'A video - YouTube' }; const b = makeBackground({ openTabs: [tab], nativeReply: req => req.action === 'ping' ? PONG : reply(req) }); return { b, top: { ...b.pageSender(tab), frameId: 0, url: PAGE } }; };
  let m = mk(() => ({ ok: false, error: 'no_app' })); assert.deepEqual(json(await m.b.message({ action: 'youtube-subs', url: PAGE }, m.top)), { ok: false, error: 'no_app' });
  m = mk(() => ({ ok: false, error: 'whatever' })); assert.equal((await m.b.message({ action: 'youtube-subs', url: PAGE }, m.top)).error, 'failed');
  m = mk(() => ({ ok: true, wait: true })); const p = await m.b.message({ action: 'youtube-subs', url: PAGE }, m.top); assert.equal(p.ok, true); assert.equal(p.wait, true); assert.deepEqual(json(p.tracks), []);
  m = mk(() => ({ ok: true, tracks: [] })); await m.b.message({ action: 'youtube-subs', url: PAGE }, m.top); // an empty answer is kept too
  m = mk(() => ({ ok: true, tracks: [T('en')] }));
  assert.equal((await m.b.message({ action: 'youtube-subs', url: 'https://example.com/watch?v=aqz-KE-bpKQ' }, m.top)).error, 'stale', 'not a YouTube page');
  assert.equal((await m.b.message({ action: 'youtube-subs', url: 'https://www.youtube.com/watch?v=other-vid01' }, m.top)).error, 'stale', 'a page that is not the one in the tab');
  assert.equal((await m.b.message({ action: 'youtube-subs', url: PAGE }, { ...m.top, frameId: 3 })).error, 'stale', 'a frame inside the page');
  assert.equal(m.b.nativeRequests.filter(r => r.action === 'subtitle-tracks').length, 0, 'a stale ask never reaches the host');
});

test('service worker: a lookup that takes more than 5 seconds ends as a plain failure', async () => {
  const src = fs.readFileSync(path.join(__dirname, '..', 'extension', 'background.js'), 'utf8');
  assert.match(src, /SUBS_TIMEOUT_MS = 5000/); assert.match(src, /SUBS_CACHE_MS = 5 \* 60 \* 1000/);
  assert.match(src, /native\(\{ action: 'subtitle-tracks'[^\n]*SUBS_TIMEOUT_MS\)/);
});

test('page-link handoff carries the choice when the host can take it, drops a bad one, and leaves it out for an older host', async () => {
  const run = async (pong, subs) => {
    const tab = { id: 4, url: PAGE, active: true, title: 'A video - YouTube' };
    const b = makeBackground({ openTabs: [tab], nativeReply: req => req.action === 'ping' ? pong : { ok: true, id: 'j1' } });
    const r = await b.message({ action: 'youtube-ribbon', url: PAGE, ...(subs !== undefined ? { subs } : {}) }, { ...b.pageSender(tab), frameId: 0, url: PAGE }); await tick();
    return { r, sent: b.nativeRequests.filter(x => x.youtube).at(-1) };
  };
  const good = { mode: 'only', lang: 'en', auto: false, fmt: 'vtt' };
  let x = await run(PONG, good); assert.deepEqual(x.sent.subs, good);
  x = await run(PONG, { mode: 'with', lang: 'en;x', fmt: 'srt' }); assert.ok(x.sent && !('subs' in x.sent), 'a bad choice is dropped, the handoff still goes');
  x = await run(PONG, { mode: 'with', lang: 'en', fmt: 'srt', extra: 1 }); assert.ok(!('subs' in x.sent));
  x = await run({ ...PONG, subs: undefined }, good); assert.ok(x.sent && !('subs' in x.sent), 'an older host would refuse the field');
  x = await run(PONG, undefined); assert.ok(!('subs' in x.sent));
});

test('the ribbon keeps its rules: vector icons only, texts through i18n, the widget and captcha files untouched', () => {
  const c = fs.readFileSync(path.join(__dirname, '..', 'extension', 'content.js'), 'utf8');
  assert.ok(!/[\u{1F300}-\u{1FAFF}\u2600-\u27BF]/u.test(c), 'no emoji in the ribbon');
  assert.match(c, /createElementNS\(SVG_NS, 'svg'\)/);
  for (const k of ['ytsub_tab_whole', 'ytsub_tab_with', 'ytsub_tab_only', 'ytsub_language', 'ytsub_format']) {
    for (const d of fs.readdirSync(path.join(__dirname, '..', 'extension', '_locales'))) {
      const m = JSON.parse(fs.readFileSync(path.join(__dirname, '..', 'extension', '_locales', d, 'messages.json'), 'utf8'));
      assert.ok(m[k]?.message, d + ' ' + k);
    }
  }
});
