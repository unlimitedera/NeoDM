// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
'use strict';
/* 2.1.0 item 35: the video-corner button on Facebook resolves its media from its own video element only.
   Pure rules of sniff.js plus the service worker (single-page navigation, the post-link hand-over). No browser needed; the real-browser fixture is tests/extension-v210-facebook-smoke.cjs. */
const test = require('node:test');
const assert = require('node:assert/strict');
const S = require('../extension/sniff.js');
const { makeBackground, tick } = require('./extension-harness.cjs');

const POST = 'https://www.facebook.com/someone/videos/1234567890/';
const file = (id, extra = {}) => ({ id, url: id, rawUrl: id, kind: 'video', track: 'file', complete: true, size: 5e6, quality: '', time: 100000, first: 100000, ...extra });
const el = (key, extra = {}) => ({ key, fb: true, url: '', blob: true, age: 5000, since: 90000, solo: true, post: POST, title: 'Sunset at the lake', ...extra });

test('post addresses: only Facebook post, video, reel and watch addresses are accepted', () => {
  for (const ok of ['https://www.facebook.com/someone/videos/123/', 'https://www.facebook.com/reel/987654321', 'https://www.facebook.com/watch/?v=123456789', 'https://m.facebook.com/someone/posts/pfbid02abc', 'https://fb.watch/abc123/', 'https://www.facebook.com/permalink.php?story_fbid=1&id=2', 'https://www.facebook.com/groups/77/posts/88/'])
    assert.equal(S.isFacebookHost(ok), true, ok), assert.ok(S.facebookPermalink(ok), ok);
  for (const bad of ['https://www.facebook.com/', 'https://www.facebook.com/watch/', 'https://www.facebook.com/watch/?v=abc', 'https://evil.example/facebook.com/reel/123', 'https://facebook.com.evil.example/reel/123', 'https://user:pw@www.facebook.com/reel/123', 'javascript:alert(1)', 'https://www.facebook.com/' + 'a'.repeat(3000), '', null])
    assert.equal(S.facebookPermalink(bad), '', String(bad));
  assert.equal(S.facebookPermalink('https://www.facebook.com/reel/123#comments'), 'https://www.facebook.com/reel/123');
});

test('element description: since, post and solo are validated and dropped when invalid', () => {
  const ok = S.cleanMeta({ key: 'eabcd1', since: 1700000000000, post: POST, solo: true });
  assert.equal(ok.since, 1700000000000); assert.equal(ok.post, POST); assert.equal(ok.solo, true);
  const bad = S.cleanMeta({ key: 'eabcd1', since: -5, post: 'https://example.com/reel/1', solo: 'yes' });
  assert.equal(bad.since, undefined); assert.equal(bad.post, undefined); assert.equal(bad.solo, undefined);
});

test('a file the player was fed (hooks) or the element\'s own address is what the button sends', () => {
  const mine = file('https://video.fbcdn.net/v/a.mp4', { owner: 'eA', hookOwned: true, source: 'hook' });
  const other = file('https://video.fbcdn.net/v/b.mp4', { owner: 'eB', hookOwned: true });
  const r = S.resolveElement(el('eA', { solo: false }), [mine, other]);
  assert.equal(r.state, 'ready'); assert.equal(r.options.length, 1); assert.equal(r.options[0].main.id, mine.id);
  const own = file('https://video.fbcdn.net/v/c.mp4', { owner: 'eC', dom: true, primary: true });
  const r2 = S.resolveElement(el('eC', { solo: false, blob: false, url: own.id }), [own, other]);
  assert.equal(r2.state, 'ready'); assert.equal(r2.options[0].main.id, own.id);
});

test('a reused player: the second video never gets the first video\'s file', () => {
  const first = file('https://video.fbcdn.net/v/first.mp4', { owner: 'ePlayer', hookOwned: true });
  const second = file('https://video.fbcdn.net/v/second.mp4', { owner: 'ePlayer-1', hookOwned: true });
  assert.equal(S.resolveElement(el('ePlayer'), [first, second]).options[0].main.id, first.id);
  assert.equal(S.resolveElement(el('ePlayer-1'), [first, second]).options[0].main.id, second.id);
  const lazy = S.resolveElement(el('ePlayer-2'), [first, second]);
  assert.equal(lazy.state, 'unsupported'); assert.equal(lazy.reason, 'fbnone'); assert.equal(lazy.options.length, 0, 'the third video has no file yet: nothing is offered, never a neighbour\'s file and never a post link');
});

test('no safe match: nothing is offered (no post link, no guess among loose files)', () => {
  const loose = [file('https://video.fbcdn.net/v/p1.mp4'), file('https://video.fbcdn.net/v/p2.mp4')];
  const r = S.resolveElement(el('eX'), loose);
  assert.equal(r.state, 'unsupported'); assert.equal(r.reason, 'fbnone'); assert.equal(r.options.length, 0);
  assert.ok(!JSON.stringify(r).includes('"post"'), 'no option of the kind post exists any more');
  // the same situation on another site keeps the old behaviour (the user chooses among the loose files)
  const other = S.resolveElement({ key: 'eX', blob: true, age: 5000 }, loose);
  assert.equal(other.state, 'choose'); assert.ok(other.options.every(o => o.guess));
  // still looking during the first two seconds
  assert.equal(S.resolveElement(el('eX', { age: 500 }), loose).state, 'checking');
});

test('a file tied to the element by timing alone counts only when no other video plays and it is newer than the video', () => {
  const timed = file('https://video.fbcdn.net/v/t.mp4', { owner: 'eT', first: 95000, time: 95000 });
  assert.equal(S.resolveElement(el('eT', { solo: true }), [timed]).options[0].main.id, timed.id, 'solo and fresh: accepted');
  assert.equal(S.resolveElement(el('eT', { solo: false }), [timed]).reason, 'fbnone', 'another video plays too: timing says nothing');
  assert.equal(S.resolveElement(el('eT', { solo: true, since: 200000 }), [timed]).reason, 'fbnone', 'older than the video in the element: stale');
});

test('single-page navigation drops what the left page fetched and keeps what is still on the page (a recent unowned file stays: the length tells whose it is)', () => {
  const state = { page: 'https://www.facebook.com/', items: [file('a', { owner: 'e1' }), file('b', { owner: 'e2', first: 100, time: 100 }), file('c', { first: 100, time: 100 }), file('d', { first: 5e5, time: 5e5 })], els: { e1: { key: 'e1', live: true, seen: 1000 }, e2: { key: 'e2', live: true, seen: 1000 } }, evt: {} };
  S.spaNavigated(state, 400000);
  assert.deepEqual(state.items.map(i => i.id), ['a', 'b', 'c', 'd'], 'a reel player loads the next videos before the address changes: the unowned file stays inside the matching window');
  const old = { page: 'https://www.facebook.com/', items: [file('c', { first: 100, time: 100 }), file('d', { first: 1.3e6, time: 1.3e6 })], els: {}, evt: {} };
  S.spaNavigated(old, 1.4e6); assert.deepEqual(old.items.map(i => i.id), ['d'], 'a file older than the matching window is gone');
  // the next report only lists e1 (the page replaced e2's video)
  S.domReport(state, [{ key: 'e1', tag: 'video', url: '', playing: true, vis: 1 }], 400500, 0, 'https://www.facebook.com/reel/9');
  assert.deepEqual(state.items.map(i => i.id), ['a', 'b', 'c', 'd'], 'a file only timing tied to the gone element stays as a candidate (its length tells whose it is)');
  const hooked = { page: 'https://www.facebook.com/', items: [file('h', { owner: 'e2', hookOwned: true, first: 100, time: 100 })], els: { e2: { key: 'e2', live: false, seen: 100 } }, evt: {} };
  S.spaNavigated(hooked, 400000); assert.deepEqual(hooked.items.map(i => i.id), [], 'a file the gone element\'s own player was fed goes with it');
  assert.ok(state.els.e1 && !state.els.e2);
});

test('on Facebook one title and one length do not make a different video the same one', () => {
  const state = { page: 'https://www.facebook.com/watch/?v=1', items: [file('https://video.fbcdn.net/v/old.mp4', { owner: 'eOld' })], els: { eOld: { key: 'eOld', tag: 'video', live: false, sig: '||Facebook|30', seen: 1 } }, evt: {} };
  S.domReport(state, [{ key: 'eNew', tag: 'video', url: '', title: 'Facebook', dur: 30, playing: true, vis: 1 }], 5000, 0, 'https://www.facebook.com/watch/?v=2');
  assert.ok(state.items.every(i => i.owner !== 'eNew'), 'the old file was not moved to the new element');
  const plain = { page: 'https://video.example/a', items: [file('https://video.example/old.mp4', { owner: 'eOld' })], els: { eOld: { key: 'eOld', tag: 'video', live: false, sig: '||Facebook|30', seen: 1 } }, evt: {} };
  S.domReport(plain, [{ key: 'eNew', tag: 'video', url: '', title: 'Facebook', dur: 30, playing: true, vis: 1 }], 5000, 0, 'https://video.example/b');
  assert.ok(plain.items.some(i => i.owner === 'eNew'), 'other sites keep the old rule');
});

const FB_TAB = { id: 7, url: 'https://www.facebook.com/', title: 'Facebook' };
async function setup() {
  const b = makeBackground({}); await tick();
  const sender = b.pageSender(FB_TAB);
  return { b, sender };
}

test('service worker: a path change inside Facebook prunes the old page, a real page load clears the list', async () => {
  const { b, sender } = await setup();
  b.hooks.tabUpdated(7, { url: FB_TAB.url }, FB_TAB); await tick();
  await b.message({ action: 'media-dom', sources: [{ key: 'eaaa1', tag: 'video', url: 'https://video.fbcdn.net/v/one.mp4', title: 'One', playing: true, vis: 1 }] }, sender); await tick();
  const items = () => (Object.values(b.sessionData)[0] || {}).items || [];
  assert.equal(items().length, 1);
  // the page swaps its video without reloading: the old element is gone, a new one shows another file
  const next = { ...FB_TAB, url: 'https://www.facebook.com/reel/222' };
  b.hooks.tabUpdated(7, { url: next.url }, next); await tick();
  await b.message({ action: 'media-dom', sources: [{ key: 'ebbb2', tag: 'video', url: 'https://video.fbcdn.net/v/two.mp4', title: 'Two', playing: true, vis: 1 }] }, b.pageSender(next)); await tick();
  assert.deepEqual(items().map(i => i.url.split('/').pop()), ['two.mp4']);
});

test('service worker: the post-link message is gone; nothing is ever sent to the app as a post address', async () => {
  const { b, sender } = await setup();
  await b.message({ action: 'media-post', url: POST }, sender);
  await b.message({ action: 'media-post', url: 'https://www.facebook.com/reel/222' }, sender);
  assert.equal(b.nativeRequests.filter(r => r.url).length, 0, 'media-post is not an action any more');
  assert.ok(!/media-post|sendPost|pageUrl: post/.test(require('node:fs').readFileSync(require('node:path').join(__dirname, '..', 'extension', 'background.js'), 'utf8')), 'no post-link code is left in the worker');
});

/* ---- item 40: the link test before a Facebook media link is sent ---- */
test('link test: the one-byte answer is read the way the CDN gives it', () => {
  assert.deepEqual(S.linkVerdict(206, 'bytes 0-0/2088239', '1'), { verdict: 'ok', total: 2088239 });
  assert.deepEqual(S.linkVerdict(200, '', '2088239'), { verdict: 'ok', total: 2088239 });
  for (const code of [401, 403, 404, 410, 451]) assert.equal(S.linkVerdict(code, '', '').verdict, 'refused', String(code));
  for (const code of [0, 301, 429, 500, 503]) assert.equal(S.linkVerdict(code, '', '').verdict, 'unknown', String(code));
  for (const ok of ['https://video-fra3-2.xx.fbcdn.net/o1/v/t2/f2/m366/a.mp4?x=1', 'https://video.fbcdn.net/a', 'https://www.facebook.com/x']) assert.equal(S.isFacebookCdn(ok), true, ok);
  for (const bad of ['https://video.example/a.mp4', 'https://fbcdn.net.evil.example/a', 'https://evilfbcdn.net/a', 'nope']) assert.equal(S.isFacebookCdn(bad), false, bad);
});

const CDN = 'https://video-fra3-2.xx.fbcdn.net/o1/v/t2/f2/m366/vid.mp4', SIGNED = '?_nc_cat=100&_nc_sid=5e9851&_nc_ht=video-fra3-2.xx.fbcdn.net&_nc_ohc=AbC_d-1&efg=eyJ2ZW5jb2RlX3RhZyI6ImRhc2hfdmlkZW8ifQ%3D%3D&oh=00_AYabc&oe=6760AAAA';
const CDN_A = 'https://video-fra3-2.xx.fbcdn.net/o1/v/t2/f2/m366/aud.mp4';
/** A fake CDN: answers by address. rule(url, headers) = { status, range?, length? }. Every call is kept. */
function fakeCdn(rule) {
  const calls = [];
  const fetch = async (url, init = {}) => { calls.push({ url, init }); const r = rule(url, init) || { status: 0 }; if (r.error) throw new Error('network'); return { status: r.status, headers: { get: n => (/range/i.test(n) ? r.range || null : /length/i.test(n) ? String(r.length ?? '') : null) }, body: { cancel() {} } }; };
  return { fetch, calls };
}
async function seeded(rule, extra = {}) {
  const cdn = fakeCdn(rule), b = makeBackground({ fetch: cdn.fetch, ...extra }); await tick();
  const tab = { id: 7, url: 'https://www.facebook.com/someone/videos/1234567890/', title: 'Rdrs Gaming' }, sender = b.pageSender(tab);
  b.hooks.tabUpdated(7, { url: tab.url }, tab); await tick();
  const piece = (u, t, extraQuery = '') => ({ role: 'file', url: u + SIGNED + extraQuery, kind: t === 'audio-only' ? 'audio' : 'video', track: t, size: 2088239, mime: t === 'audio-only' ? 'audio/mp4' : 'video/mp4', quality: t === 'audio-only' ? '' : '360p' });
  await b.message({ action: 'media-hooks', entries: [{ key: 'ePlayer1', list: [piece(CDN, 'video-only', '&bytestart=1310720&byteend=1572863'), piece(CDN_A, 'audio-only', '&bytestart=0&byteend=262143')] }] }, sender); await tick();
  const items = (Object.values(b.sessionData)[0] || {}).items || [];
  const video = items.find(i => /vid\.mp4/.test(i.id)), audio = items.find(i => /aud\.mp4/.test(i.id));
  return { b, sender, cdn, video, audio, tab };
}
const POSTV = 'https://www.facebook.com/someone/videos/1234567890/';

test('link test: an accepted link goes out as before (without the piece parameters), the pair together', async () => {
  const { b, sender, cdn, video, audio } = await seeded(() => ({ status: 206, range: 'bytes 0-0/2088239', length: 1 }));
  assert.ok(video && audio && !/bytestart/.test(video.url) && /bytestart/.test(video.rawUrl));
  const r = await b.message({ action: 'media-download', id: video.id, partner: audio.id, post: POSTV }, sender); assert.equal(r.ok, true); assert.ok(!r.viaPost);
  const r2 = await b.message({ action: 'media-download', id: audio.id, post: POSTV }, sender); assert.equal(r2.ok, true);
  const sent = b.nativeRequests.filter(x => x.url); assert.equal(sent.length, 2);
  assert.equal(sent[0].url, video.url); assert.equal(sent[1].url, audio.url);
  assert.ok(sent[0].url.endsWith(SIGNED), 'every signed parameter is kept byte for byte: ' + sent[0].url);
  assert.ok(cdn.calls.every(c => c.init.headers.Range === 'bytes=0-0'), 'only a one-byte test request is made');
});

test('link test: a refused link is NOT sent, nothing at all goes out (no post address, never a file of another video)', async () => {
  const { b, sender, cdn, video, audio } = await seeded(url => (/bytestart/.test(url) ? { status: 200, length: 262144 } : { status: 403 }));
  const r = await b.message({ action: 'media-download', id: video.id, partner: audio.id, title: 'Reel by Someone' }, sender);
  assert.equal(r.ok, false); assert.equal(r.unfound, true); assert.ok(/Could not find this video yet/.test(r.error));
  assert.equal(b.nativeRequests.filter(x => x.url).length, 0, 'nothing reached the app');
  assert.ok(cdn.calls.length >= 2, 'the whole-file address and the player\'s own address were both tried');
});

test('link test: the address exactly as the player asked is used only when it answers with the whole file', async () => {
  const { b, sender, video, audio } = await seeded(url => (/bytestart/.test(url) ? { status: 206, range: 'bytes 0-0/2088239', length: 1 } : { status: 403 }));
  const r = await b.message({ action: 'media-download', id: video.id, partner: audio.id, post: POSTV }, sender);
  assert.equal(r.ok, true); assert.ok(!r.viaPost);
  const sent = b.nativeRequests.filter(x => x.url); assert.equal(sent.length, 1);
  assert.equal(sent[0].url, video.rawUrl, 'the exact player address, query untouched');
});

test('link test: one half of a pair refused means nothing goes out, neither half alone', async () => {
  const { b, sender, video, audio } = await seeded(url => (/aud\.mp4/.test(url) ? { status: 403 } : { status: 206, range: 'bytes 0-0/2088239', length: 1 }));
  const r = await b.message({ action: 'media-download', id: video.id, partner: audio.id }, sender);
  assert.equal(r.unfound, true); assert.deepEqual(b.nativeRequests.filter(x => x.url).map(x => x.url), []);
});

test('link test: a post address in the message is ignored whatever it says; nothing goes out when the link is refused', async () => {
  const { b, sender, video } = await seeded(() => ({ status: 403 }));
  for (const post of ['https://evil.example/reel/1', 'https://www.facebook.com/reel/987654321', POSTV]) {
    const r = await b.message({ action: 'media-download', id: video.id, post }, sender);
    assert.equal(r.ok, false); assert.ok(!r.viaPost);
  }
  assert.deepEqual(b.nativeRequests.filter(x => x.url).map(x => x.url), []);
});

/* ---- Reels: the corner button must send the reel it sits on, not a preloaded neighbour ---- */
test('Reels: video ids of reel, watch and video addresses; none for a feed or a plain post', () => {
  assert.equal(S.facebookVideoId('https://www.facebook.com/reel/123456789/'), 'r:123456789');
  assert.equal(S.facebookVideoId('https://www.facebook.com/watch/?v=987654321&t=3'), 'v:987654321');
  assert.equal(S.facebookVideoId('https://www.facebook.com/someone/videos/1234567890/'), 'v:1234567890');
  assert.equal(S.facebookVideoId('https://www.facebook.com/videos/1234567890'), 'v:1234567890');
  assert.equal(S.facebookVideoId('https://fb.watch/abc123/'), 'w:abc123');
  for (const none of ['https://www.facebook.com/', 'https://www.facebook.com/someone/posts/pfbid02abc', 'https://www.facebook.com/watch/', 'https://evil.example/reel/123', '', null]) assert.equal(S.facebookVideoId(none), '', String(none));
});

test('Reels: a file the tab saw while another reel address was current is not tied to this reel by timing', () => {
  const state = { rid: 'r:111', items: [], els: {}, evt: {} };
  S.upsert(state, { id: 'https://video.fbcdn.net/v/a.mp4', url: 'https://video.fbcdn.net/v/a.mp4', kind: 'video', track: 'file', complete: true, size: 4e6 }, 100000);
  state.rid = 'r:222';
  S.upsert(state, { id: 'https://video.fbcdn.net/v/b.mp4', url: 'https://video.fbcdn.net/v/b.mp4', kind: 'video', track: 'file', complete: true, size: 4e6 }, 101000);
  assert.deepEqual(state.items.map(i => [i.id.split('/').pop(), i.rid]).sort(), [['a.mp4', 'r:111'], ['b.mp4', 'r:222']]);
  for (const i of state.items) { i.owner = 'eT'; i.first = 99000; }
  const r = S.resolveElement(el('eT', { rid: 'r:222', since: 90000 }), state.items);
  assert.deepEqual(r.options.map(o => o.main.id.split('/').pop()), ['b.mp4'], 'only the file first seen under the address of this reel');
  assert.equal(S.resolveElement(el('eT', { rid: 'r:333', since: 90000 }), state.items).reason, 'fbnone', 'nothing was seen under this address: nothing is offered');
  assert.equal(S.resolveElement(el('eT', { rid: '', since: 90000 }), state.items).options.length, 2, 'a page without a video address (the feed) keeps the old rule');
  const proof = { ...state.items[0], hookOwned: true };
  assert.equal(S.resolveElement(el('eT', { rid: 'r:333', solo: false }), [proof]).options[0].main.id, proof.id, 'bytes the player was fed are proof whatever the address was (a preloaded neighbour is requested under the previous address)');
});

test('Reels: a player that empties its buffer for another reel loses the file it held; the file is not tied to anything else by timing', () => {
  const A = 'https://video.fbcdn.net/v/reel2.mp4', B = 'https://video.fbcdn.net/v/reel5.mp4', src = (u, t) => ({ role: 'file', url: u, kind: t === 'audio-only' ? 'audio' : 'video', track: t, size: 2e6, mime: 'video/mp4' });
  const state = { page: 'https://www.facebook.com/reel/1002', items: [], els: { ePl: { key: 'ePl', live: true, playing: true, seen: 1 } }, evt: { ePl: { s: 99000, w: 99500 } } };
  S.hooksReport(state, [{ key: 'ePl', list: [src(A, 'video-only')] }], 100000, 0, state.page);
  assert.equal(S.resolveElement(el('ePl', { solo: false }), state.items).options[0].main.id, A);
  S.hooksReport(state, [{ key: 'ePl', list: [] }], 101000, 0, state.page); // the page emptied the buffer
  const old = state.items.find(i => i.id === A);
  assert.ok(old && !old.owner && !old.hookOwned && old.released, 'the old file is no longer the player\'s');
  assert.equal(S.resolveElement(el('ePl', { solo: false }), state.items).reason, 'fbnone', 'between two reels there is no proof: nothing is offered');
  S.assignOwners(state, 120000); assert.ok(!old.owner, 'a released file is not handed to an element by timing');
  S.hooksReport(state, [{ key: 'ePl', list: [src(B, 'video-only')] }], 125000, 0, state.page);
  assert.deepEqual(S.resolveElement(el('ePl', { solo: false }), state.items).options.map(o => o.main.id), [B], 'only the file of the reel it holds now');
});

test('Reels: other sites keep the old rule (a file the player held stays its own after an empty report)', () => {
  const state = { page: 'https://video.example/a', items: [], els: { ePl: { key: 'ePl', live: true, seen: 1 } }, evt: {} };
  S.hooksReport(state, [{ key: 'ePl', list: [{ role: 'file', url: 'https://cdn.video.example/a.mp4', kind: 'video', track: 'file', size: 2e6, mime: 'video/mp4' }] }], 100000, 0, state.page);
  S.hooksReport(state, [{ key: 'ePl', list: [] }], 101000, 0, state.page);
  assert.equal(state.items[0].owner, 'ePl'); assert.ok(state.items[0].hookOwned && !state.items[0].released);
});

test('Reels: service worker records the video address of the tab and stamps files with it', async () => {
  const { b, sender } = await setup();
  const reel = n => ({ ...FB_TAB, url: 'https://www.facebook.com/reel/' + n });
  b.hooks.tabUpdated(7, { url: reel(111).url }, reel(111)); await tick();
  const st = () => Object.values(b.sessionData)[0] || {};
  assert.equal(st().rid, 'r:111');
  await b.message({ action: 'media-hooks', entries: [{ key: 'eaaa1', list: [{ role: 'file', url: 'https://video.fbcdn.net/v/one.mp4', kind: 'video', track: 'file', size: 5e6, mime: 'video/mp4' }] }] }, b.pageSender(reel(111))); await tick();
  assert.equal((st().items || []).find(i => /one\.mp4/.test(i.id)).rid, 'r:111');
  b.hooks.tabUpdated(7, { url: reel(222).url }, reel(222)); await tick();
  assert.equal(st().rid, 'r:222');
  b.hooks.tabUpdated(7, { url: 'https://www.facebook.com/' }, FB_TAB); await tick();
  assert.equal(st().rid, '');
});

test('Reels: on a reel tab no address of any reel is sent to the app', async () => {
  const { b } = await setup();
  const tab = { id: 7, url: 'https://www.facebook.com/reel/222', title: 'Reels' }; b.hooks.tabUpdated(7, { url: tab.url }, tab); await tick();
  const sender = b.pageSender(tab);
  for (const u of ['https://www.facebook.com/reel/111', 'https://www.facebook.com/reel/222', 'https://www.facebook.com/someone/posts/pfbid02abc']) await b.message({ action: 'media-post', url: u }, sender);
  assert.equal(b.nativeRequests.filter(r => r.url).length, 0);
});

test('link test: no answer from the CDN does not block the old way of sending; other sites are never tested', async () => {
  const gone = await seeded(() => ({ error: true }));
  const r = await gone.b.message({ action: 'media-download', id: gone.video.id, post: POSTV }, gone.sender);
  assert.equal(r.ok, true); assert.equal(gone.b.nativeRequests.filter(x => x.url)[0].url, gone.video.url);
  const calls = []; const b = makeBackground({ fetch: async u => { calls.push(u); return { status: 403, headers: { get: () => null }, body: null }; } }); await tick();
  const tab = { id: 7, url: 'https://video.example/watch?v=1', title: 'Clip' }, sender = b.pageSender(tab); b.hooks.tabUpdated(7, { url: tab.url }, tab); await tick();
  await b.message({ action: 'media-hooks', entries: [{ key: 'ePlayer1', list: [{ role: 'file', url: 'https://cdn.video.example/a.mp4', kind: 'video', track: 'file', size: 5e6, mime: 'video/mp4' }] }] }, sender); await tick();
  const item = ((Object.values(b.sessionData)[0] || {}).items || [])[0];
  const r2 = await b.message({ action: 'media-download', id: item.id }, sender); assert.equal(r2.ok, true);
  assert.equal(calls.length, 0, 'no test request for a non-Facebook page'); assert.equal(b.nativeRequests.filter(x => x.url)[0].url, item.url);
});


/* ---- v3: the video on screen is found by LENGTH ---- */
const NOW = 1e6;
const vf = (id, first, extra = {}) => ({ id, url: 'https://video-x.xx.fbcdn.net/o1/' + id + '.mp4', rawUrl: 'https://video-x.xx.fbcdn.net/o1/' + id + '.mp4?bytestart=0&byteend=9', kind: 'video', track: 'video-only', quality: '360p', size: 5e5, first, time: first, ...extra });
const af = (id, first, extra = {}) => ({ id, url: 'https://video-x.xx.fbcdn.net/o1/' + id + '.mp4', kind: 'audio', track: 'audio-only', quality: '', size: 5e4, first, time: first, ...extra });
const ok = (dur, t = NOW) => ({ state: 'ok', dur, t });
const m3 = (info, items, probes) => S.matchByDuration({ key: 'eA', dur: 6, ...info }, items, probes, NOW);

test('v3 length: one video of the same length is chosen with the audio that was asked for at the same time', () => {
  const items = [vf('v1', NOW - 90000), af('a1', NOW - 89800), vf('v2', NOW - 60000), af('a2', NOW - 59900), vf('v3', NOW - 5000), af('a3', NOW - 4900)];
  const probes = { v1: ok(3), a1: ok(3), v2: ok(6.02), a2: ok(6.0), v3: ok(8), a3: ok(8) };
  const r = m3({}, items, probes); assert.equal(r.state, 'match'); assert.equal(r.video.id, 'v2'); assert.equal(r.audio.id, 'a2');
  assert.deepEqual(r.cands.filter(c => c.chosen).map(c => c.id).sort(), ['a2', 'v2']);
  const res = S.resolveElement({ key: 'eA', fb: true, dur: 6, probes, now: NOW, age: 9000, post: POST }, items);
  assert.equal(res.state, 'ready'); assert.equal(res.options[0].type, 'pair'); assert.equal(res.options[0].main.id, 'v2'); assert.equal(res.options[0].audio.id, 'a2');
});
test('v3 length: while a file is still being measured the button is checking; a file that cannot be measured does not block it', () => {
  const items = [vf('v1', NOW - 5000), af('a1', NOW - 4900)];
  assert.equal(S.resolveElement({ key: 'eA', fb: true, dur: 6, probes: { v1: ok(6) }, now: NOW, age: 9000, post: POST }, items).state, 'checking');
  assert.equal(S.resolveElement({ key: 'eA', fb: true, dur: 6, probes: { v1: ok(6), a1: { state: 'pending', t: NOW - 100 } }, now: NOW, age: 9000, post: POST }, items).state, 'checking');
  const r = S.resolveElement({ key: 'eA', fb: true, dur: 6, probes: { v1: ok(6), a1: { state: 'fail', t: NOW - 100, dur: 0 } }, now: NOW, age: 9000, post: POST }, items);
  assert.equal(r.state, 'ready'); assert.equal(r.options[0].main.id, 'v1'); assert.ok(!r.options[0].audio, 'no audio of this length: the video alone after the check time');
  assert.equal(S.resolveElement({ key: 'eA', fb: true, dur: 6, probes: { v1: ok(6), a1: { state: 'fail', t: NOW - 100, dur: 0 } }, now: NOW, age: 500, post: POST }, items).state, 'checking', 'the audio may still come');
});
test('v3 length: no file of this length means nothing is offered, never another reel\'s file and never a post address', () => {
  const items = [vf('v1', NOW - 5000), af('a1', NOW - 4900)];
  const r = S.resolveElement({ key: 'eA', fb: true, dur: 6, probes: { v1: ok(9), a1: ok(9) }, now: NOW, age: 9000, post: POST }, items);
  assert.equal(r.state, 'unsupported'); assert.equal(r.reason, 'fbnone'); assert.equal(r.options.length, 0);
});
test('v3 length: several qualities of one video are one video; two videos of the same length are two', () => {
  const q = [vf('v360', NOW - 9000, { quality: '360p' }), vf('v720', NOW - 8800, { quality: '720p', size: 9e5 }), af('a', NOW - 8900)];
  const pr = { v360: ok(6), v720: ok(6), a: ok(6) };
  const one = m3({}, q, pr); assert.equal(one.state, 'match'); assert.equal(one.video.id, 'v720', 'the better quality of the same video'); assert.equal(one.audio.id, 'a');
  const two = [...q, vf('w360', NOW - 3000), af('wa', NOW - 2900)];
  const p2 = { ...pr, w360: ok(6.1), wa: ok(6.1) };
  const amb = m3({ t0: 0 }, two, p2); assert.equal(amb.state, 'ambiguous'); assert.equal(amb.video, null);
  const res = S.resolveElement({ key: 'eA', fb: true, dur: 6, probes: p2, now: NOW, age: 9000, post: POST }, two);
  assert.equal(res.reason, 'fbnone', 'ambiguous: nothing is offered'); assert.equal(res.options.length, 0);
});
test('v3 length: an ambiguous pair is settled by proof only, never by the request time', () => {
  const two = [vf('v1', NOW - 9000), af('a1', NOW - 8900), vf('v2', NOW - 3000), af('a2', NOW - 2900)], pr = { v1: ok(6), a1: ok(6), v2: ok(6), a2: ok(6) };
  const byProof = m3({}, [two[0], two[1], { ...two[2], owner: 'eA', hookOwned: true }, two[3]], pr); assert.equal(byProof.state, 'match'); assert.equal(byProof.video.id, 'v2'); assert.equal(byProof.audio.id, 'a2');
  const own = m3({ url: 'v1' }, two, pr); assert.equal(own.state, 'match'); assert.equal(own.video.id, 'v1', 'the element\'s own address is proof');
  for (const t0 of [NOW - 2000, NOW - 6000, NOW + 50000]) assert.equal(m3({ t0, since: t0 }, two, pr).state, 'ambiguous', 'a request time next to the start of playback decides nothing');
});
test('v3 length: a proven file whose length is another video\'s is dropped; a proven file that could not be measured stays', () => {
  const proven = vf('v1', NOW - 5000, { owner: 'eA', hookOwned: true });
  const bad = S.resolveElement({ key: 'eA', fb: true, dur: 6, probes: { v1: ok(9) }, now: NOW, age: 9000, post: POST }, [proven]);
  assert.equal(bad.reason, 'fbnone'); assert.equal(bad.options.length, 0);
  const unknown = S.resolveElement({ key: 'eA', fb: true, dur: 6, probes: { v1: { state: 'fail', t: NOW - 10, dur: 0 } }, now: NOW, age: 9000, post: POST }, [proven]);
  assert.equal(unknown.state, 'ready'); assert.equal(unknown.options[0].main.id, 'v1');
});
test('v3 length: at most 12 candidates, proven and newest first; unusable ones left out', () => {
  const items = []; for (let i = 0; i < 20; i++) items.push(vf('v' + i, NOW - 100000 + i * 1000));
  items.push(vf('old', NOW - 3 * 3600 * 1000), { ...vf('pl', NOW - 1000), track: 'stream' }, { ...vf('own', NOW - 90000, { owner: 'eA', hookOwned: true }) });
  const c = S.probeCandidates(items, 'eA', NOW); assert.equal(c.length, 12); assert.equal(c[0].id, 'own'); assert.ok(!c.some(x => x.id === 'old' || x.id === 'pl'));
  assert.equal(c[1].id, 'v19');
});
test('v3 length: the button without a length (live, not started) keeps the earlier proof rule', () => {
  const mine = file('https://video.fbcdn.net/v/a.mp4', { owner: 'eA', hookOwned: true });
  const r = S.resolveElement(el('eA', { solo: false, dur: 0, probes: {} }), [mine]); assert.equal(r.state, 'ready'); assert.equal(r.options[0].main.id, mine.id);
});

test('v3 length: a small audio or video track of a Facebook CDN link (efg tag) is a candidate; the same size elsewhere is still a piece', () => {
  const efg = Buffer.from(JSON.stringify({ vencode_tag: 'dash_ln_heaac_vbr3_audio' })).toString('base64');
  const hdr = (range, total) => [{ name: 'content-type', value: 'audio/mp4' }, { name: 'content-range', value: range + '/' + total }, { name: 'content-length', value: '65536' }];
  const fb = S.inspect({ url: 'https://video-x.xx.fbcdn.net/o1/v/t2/f2/m366/a.mp4?_nc_cat=1&efg=' + efg + '&bytestart=0&byteend=65535', tabId: 1, method: 'GET', statusCode: 206, responseHeaders: hdr('bytes 0-65535', 120000) }, { pieces: {} });
  assert.ok(fb.item && !fb.piece); assert.equal(fb.item.track, 'audio-only'); assert.equal(fb.item.size, 120000);
  const other = S.inspect({ url: 'https://cdn.example.com/o1/a.mp4?efg=' + efg + '&bytestart=0&byteend=65535', tabId: 1, method: 'GET', statusCode: 206, responseHeaders: hdr('bytes 0-65535', 120000) }, { pieces: {} });
  assert.ok(!other.item && other.piece, 'another site: the old rule');
  const tiny = S.inspect({ url: 'https://video-x.xx.fbcdn.net/o1/a.mp4?efg=' + efg, tabId: 1, method: 'GET', statusCode: 206, responseHeaders: hdr('bytes 0-99', 9000) }, { pieces: {} });
  assert.ok(!tiny.item, 'under 16 KB is no track');
});

test('both builds carry the new strings in all ten locales', () => {
  const fs = require('node:fs'), path = require('node:path');
  const dir = path.join(__dirname, '..', 'extension', '_locales'), langs = fs.readdirSync(dir);
  assert.equal(langs.length, 10);
  for (const l of langs) {
    const m = JSON.parse(fs.readFileSync(path.join(dir, l, 'messages.json'), 'utf8').replace(/^\uFEFF/, ''));
    assert.ok(m.vb_debug_copied && m.vb_debug_copied.message.length > 3 && m.vb_debug_failed && m.vb_debug_failed.message.length > 3, l); for (const k of ['vb_fb_unfound', 'vb_fb_unfound_debug', 'vb_fb_retry', 'vb_pair_note', 'vb_sent_pair', 'vb_pair_short']) assert.ok(m[k] && m[k].message.length >= 2, l + ' ' + k); assert.ok(!m.vb_post_send && !m.vb_post_hint, l + ' no post-link text any more');
  }
});

test('the Firefox build is made from the same files (nothing to keep in step by hand)', () => {
  const fs = require('node:fs'), path = require('node:path'), { buildFirefoxZip, readZipEntry } = require('../tools/build-firefox.cjs');
  const { zip } = buildFirefoxZip();
  for (const name of ['content.js', 'sniff.js', 'background.js', '_locales/en/messages.json', '_locales/ja/messages.json'])
    assert.ok(readZipEntry(zip, name).equals(fs.readFileSync(path.join(__dirname, '..', 'extension', name))), name + ' differs between the builds');
});

/* ---- v4: the pair (video + audio) is two requests to the app; the audio half is never captured again from the browser ---- */
const OK206 = () => ({ status: 206, range: 'bytes 0-0/2088239', length: 1 });
const browserItem = (url, extra = {}) => ({ id: 91, url, finalUrl: url, state: 'in_progress', paused: false, incognito: false, mime: 'video/mp4', filename: 'aud.mp4', referrer: 'https://www.facebook.com/', ...extra });
test('v4 pair: video and audio are two native requests, the browser downloads API is never used, and the audio address is remembered', async () => {
  const { b, sender, video, audio } = await seeded(OK206, { settings: { captureEnabled: true } });
  const used = []; for (const k of ['download', 'cancel', 'search', 'erase', 'removeFile']) b.chrome.downloads[k] = async () => { used.push(k); return []; };
  for (const [item, partner] of [[video, audio], [audio]]) assert.equal((await b.message({ action: 'media-download', id: item.id, ...(partner ? { partner: partner.id } : {}), post: POSTV }, sender)).ok, true);
  const sent = b.nativeRequests.filter(x => x.url); assert.deepEqual(sent.map(x => x.url), [video.url, audio.url]);
  assert.deepEqual(used, [], 'the pair never touches the browser downloads API');
  assert.ok(Object.keys((b.sessionData.handedLinks) || {}).some(u => u === audio.url) && Object.keys(b.sessionData.handedLinks).some(u => u === video.url), 'both addresses are remembered in session storage');
});
test('v4 pair: a browser download of the audio (or video) address after the hand-over is dropped, no second request to the app', async () => {
  for (const half of ['audio', 'video']) {
    const { b, sender, video, audio } = await seeded(OK206, { settings: { captureEnabled: true } });
    const log = []; b.chrome.downloads.cancel = async id => log.push('cancel' + id); b.chrome.downloads.erase = async () => log.push('erase'); b.chrome.downloads.search = async () => []; b.chrome.downloads.download = async () => log.push('download');
    await b.message({ action: 'media-download', id: video.id, partner: audio.id, post: POSTV }, sender); await b.message({ action: 'media-download', id: audio.id, post: POSTV }, sender);
    const before = b.nativeRequests.filter(x => x.url).length;
    b.hooks.request({ requestId: 'r9', url: (half === 'audio' ? audio : video).url, method: 'GET' });
    await b.hooks.download(browserItem((half === 'audio' ? audio : video).url)); await tick();
    assert.equal(b.nativeRequests.filter(x => x.url).length, before, half + ': no new request to the app');
    assert.ok(log.includes('cancel91') && log.includes('erase') && !log.includes('download'), half + ': the browser download is stopped and not restarted: ' + log);
  }
});
test('v4 pair: the remembered addresses end after 10 minutes and survive a worker restart (session storage)', async () => {
  const { b, sender, video, audio, } = await seeded(OK206, { settings: { captureEnabled: true } });
  await b.message({ action: 'media-download', id: video.id, partner: audio.id, post: POSTV }, sender);
  const saved = JSON.parse(JSON.stringify(b.sessionData.handedLinks));
  const again = makeBackground({ settings: { captureEnabled: true }, sessionData: { handedLinks: saved } }); await tick();
  const log = []; again.chrome.downloads.cancel = async () => log.push('cancel'); again.chrome.downloads.erase = async () => log.push('erase'); again.chrome.downloads.search = async () => []; again.chrome.downloads.download = async () => log.push('download');
  await again.hooks.download(browserItem(audio.url)); await tick(); assert.ok(log.includes('cancel') && !log.includes('download'), 'a restarted worker still knows the address');
  const late = makeBackground({ settings: { captureEnabled: true }, sessionData: { handedLinks: saved } }); await tick(); late.advance(11 * 60 * 1000);
  late.hooks.request({ requestId: 'r8', url: audio.url, method: 'GET' }); await late.hooks.download(browserItem(audio.url)); await tick();
  assert.ok(late.nativeRequests.filter(x => x.url).length <= 1);
});
test('v4 pair: a busy answer to the audio half is asked again (bounded); a refusal is shown, never handed to the browser', async () => {
  let busy = 1; const { b, sender, video, audio } = await seeded(OK206, { settings: { captureEnabled: true }, nativeReply: req => (req.action === 'ping' ? { ok: true } : req.url && /aud\.mp4/.test(req.url) && busy-- > 0 ? { ok: false, error: 'busy', cancelled: false } : { ok: true, id: 'j' + Math.random() }) });
  const used = []; b.chrome.downloads.download = async () => used.push('download');
  await b.message({ action: 'media-download', id: video.id, partner: audio.id, post: POSTV }, sender);
  const p = b.message({ action: 'media-download', id: audio.id, post: POSTV }, sender);
  for (let i = 0; i < 20; i++) { await tick(); while (b.timers.length) b.timers.shift().fn(); }
  assert.equal((await p).ok, true); assert.equal(b.nativeRequests.filter(x => /aud\.mp4/.test(x.url || '')).length, 2, 'asked twice');
  busy = 99; const q = b.message({ action: 'media-download', id: audio.id, post: POSTV }, sender);
  for (let i = 0; i < 30; i++) { await tick(); while (b.timers.length) b.timers.shift().fn(); }
  const r = await q; assert.equal(r.ok, false); assert.ok(r.error); assert.deepEqual(used, [], 'never handed back to the browser');
  assert.equal(b.nativeRequests.filter(x => /aud\.mp4/.test(x.url || '')).length, 5, '3 tries for the refused press, no more');
});
test('v4: other sites are unchanged (no memory of sent addresses, no retry)', async () => {
  const b = makeBackground({ settings: { captureEnabled: true }, nativeReply: req => (req.action === 'ping' ? { ok: true } : { ok: false, error: 'busy' }) }); await tick();
  b.hooks.headers({ tabId: 7, requestId: 'q', url: 'https://files.example/clip.mp4', method: 'GET', statusCode: 200, type: 'media', responseHeaders: [{ name: 'Content-Type', value: 'video/mp4' }, { name: 'Content-Length', value: '5000000' }] }); await tick();
  const r = await b.message({ action: 'media-download', id: 'https://files.example/clip.mp4' }, b.pageSender()); assert.equal(r.ok, false);
  assert.equal(b.nativeRequests.filter(x => x.url).length, 1); assert.equal(b.sessionData.handedLinks, undefined);
});

/* ---- v5: the stream route (one file with sound), the title from the reel's container, no post link ---- */
const MPD = (dur, base) => '<?xml version="1.0"?><MPD type="static" mediaPresentationDuration="PT' + dur + 'S"><Period><AdaptationSet mimeType="video/mp4"><Representation id="v" bandwidth="900000" width="640" height="360" codecs="avc1.42c01e"><BaseURL>' + base + 'v.mp4?a=1&amp;b=2</BaseURL></Representation></AdaptationSet><AdaptationSet mimeType="audio/mp4"><Representation id="a" bandwidth="64000" codecs="mp4a.40.2"><BaseURL>' + base + 'a.mp4?a=1&amp;b=2</BaseURL></Representation></AdaptationSet></Period></MPD>';
test('v5 manifest: a DASH manifest lists its length, a video and a sound track and the files it names', () => {
  const m = S.parseManifest(MPD(6, 'https://video.fbcdn.net/o1/'), 'https://video.fbcdn.net/o1/man.mpd');
  assert.equal(m.type, 'dash'); assert.equal(m.dur, 6); assert.ok(m.variants.some(v => v.audio) && m.variants.some(v => !v.audio));
  assert.deepEqual(m.segs, ['https://video.fbcdn.net/o1/v.mp4?a=1&b=2', 'https://video.fbcdn.net/o1/a.mp4?a=1&b=2']);
});
const dashItem = (id, owner, extra = {}) => ({ id, url: id, rawUrl: id, kind: 'video', track: 'stream', stream: 'dash', complete: false, size: 0, quality: '360p', dur: 6, owner, hookOwned: true, time: 100000, first: 100000, variants: 1, ...extra });
test('v5 route: a manifest of this element is sent as ONE stream, before any pair of files', () => {
  const man = dashItem('https://video.fbcdn.net/o1/m1.mpd', 'eA');
  const items = [vf('v1', NOW - 5000), af('a1', NOW - 4900), man];
  const r = S.resolveElement({ key: 'eA', fb: true, dur: 6, probes: { v1: ok(6), a1: ok(6) }, now: NOW, age: 9000 }, items);
  assert.equal(r.state, 'ready'); assert.equal(r.route, 'stream'); assert.equal(r.options.length, 1); assert.equal(r.options[0].type, 'stream'); assert.equal(r.options[0].main.id, man.id);
  const noman = S.resolveElement({ key: 'eA', fb: true, dur: 6, probes: { v1: ok(6), a1: ok(6) }, now: NOW, age: 9000 }, items.slice(0, 2));
  assert.equal(noman.route, 'pair'); assert.equal(noman.options[0].type, 'pair');
});
test('v5 route: a manifest of another element, of another length, without a sound track, live or protected is never used', () => {
  const base = { key: 'eA', fb: true, dur: 6, probes: { v1: ok(6), a1: ok(6) }, now: NOW, age: 9000 }, files = [vf('v1', NOW - 5000), af('a1', NOW - 4900)];
  for (const extra of [{ owner: 'eB' }, { dur: 9 }, { audio: false }, { live: true }, { drm: true }, { hookOwned: false }]) {
    const r = S.resolveElement(base, [...files, dashItem('https://video.fbcdn.net/o1/m1.mpd', 'eA', extra)]);
    assert.equal(r.route, 'pair', JSON.stringify(extra));
  }
  const lone = S.resolveElement({ ...base, dur: 9, probes: {} }, [dashItem('https://video.fbcdn.net/o1/m1.mpd', 'eA')]);
  assert.equal(lone.state, 'unsupported', 'a manifest of another length is no answer'); assert.equal(lone.reason, 'fbnone');
});
test('v5 hook: a manifest source keeps its flag when it has no sound track', () => {
  const state = { page: 'https://www.facebook.com/reel/1', items: [], els: { eA: { key: 'eA', live: true, playing: true, seen: 1 } }, evt: {} };
  S.hooksReport(state, [{ key: 'eA', list: [{ role: 'dash', url: 'https://video.fbcdn.net/o1/m1.mpd', kind: 'video', track: 'file', dur: 6, sound: false }] }], 100000, 0, state.page);
  assert.equal(state.items[0].audio, false); assert.equal(state.items[0].track, 'stream');
  S.hooksReport(state, [{ key: 'eA', list: [{ role: 'dash', url: 'https://video.fbcdn.net/o1/m2.mpd', kind: 'video', track: 'file', dur: 6 }] }], 100500, 0, state.page);
  assert.equal(state.items.find(i => /m2/.test(i.id)).audio, undefined);
});
test('v5 worker: a stream goes out as ONE request with the title of the reel container, without a track suffix; the stale tab title is never used', async () => {
  const { b, sender } = await seeded(() => ({ status: 206, range: 'bytes 0-0/2088239', length: 1 }));
  await b.message({ action: 'media-hooks', entries: [{ key: 'ePlayer1', list: [{ role: 'dash', url: 'https://video.fbcdn.net/o1/man.mpd?x=1', kind: 'video', track: 'file', dur: 6 }] }] }, sender); await tick();
  const man = (Object.values(b.sessionData)[0].items || []).find(i => i.track === 'stream'); assert.ok(man);
  const r = await b.message({ action: 'media-download', id: man.id, title: 'Saddaqt Funny cat\u0007 clip' }, sender); assert.equal(r.ok, true);
  const sent = b.nativeRequests.filter(x => x.url); assert.equal(sent.length, 1);
  assert.equal(sent[0].stream, 'dash'); assert.ok(/^Saddaqt Funny cat clip$/.test(sent[0].fileName), sent[0].fileName); assert.ok(!/video only|audio only|Rdrs Gaming/.test(sent[0].fileName));
});
test('v5 worker: a pair keeps (video only) and (audio only) as 2.0.0 did and takes the container title, not the tab title', async () => {
  const { b, sender, video, audio } = await seeded(() => ({ status: 206, range: 'bytes 0-0/2088239', length: 1 }));
  assert.equal((await b.message({ action: 'media-download', id: video.id, partner: audio.id, title: 'Saddaqt reel' }, sender)).ok, true);
  assert.equal((await b.message({ action: 'media-download', id: audio.id, title: 'Saddaqt reel' }, sender)).ok, true);
  const names = b.nativeRequests.filter(x => x.url).map(x => x.fileName);
  assert.equal(names.length, 2); assert.ok(/^Saddaqt reel .*\(video only\)\.mp4$/.test(names[0]) || /^Saddaqt reel \(video only\)/.test(names[0]), names[0]); assert.ok(/^Saddaqt reel \(audio only\)\.m4a$/.test(names[1]), names[1]);
  assert.ok(!names.some(n => /Rdrs Gaming/.test(n)), 'the tab title is stale on a reel page and is never used');
});
test('v5 content: no post-link text, no post option, no Send post link anywhere in the extension', () => {
  const fs = require('node:fs'), path = require('node:path'), dir = path.join(__dirname, '..', 'extension');
  for (const f of ['content.js', 'sniff.js', 'background.js']) { const s = fs.readFileSync(path.join(dir, f), 'utf8'); assert.ok(!/vb_post_|type: 'post'|sendPostFor|media-post/.test(s), f); }
  assert.equal(JSON.stringify(S.resolveElement({ key: 'x', fb: true, post: POST, age: 9000 }, [])).includes('"post"'), false);
});
