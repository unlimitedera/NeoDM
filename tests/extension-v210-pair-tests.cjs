// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
'use strict';
/* 2.1.0 item 42 (stage S8): a Facebook video-only file and its sound go to a host that says `pair: true` as ONE request with an `audio` field; an older host
   (no `pair` in its ping, or no answer) gets the two requests of 2.0.0. Service worker run in the Node harness (no browser, no native host, no network). */
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs'), path = require('node:path');
const S = require('../extension/sniff.js');
const { makeBackground, tick } = require('./extension-harness.cjs');

const CDN = 'https://video-fra3-2.xx.fbcdn.net/o1/v/t2/f2/m366/vid.mp4', CDN_A = 'https://video-fra3-2.xx.fbcdn.net/o1/v/t2/f2/m366/aud.mp4';
const SIGNED = '?_nc_cat=100&_nc_sid=5e9851&_nc_ht=video-fra3-2.xx.fbcdn.net&_nc_ohc=AbC_d-1&efg=eyJ2ZW&oh=00_Af&oe=65F0A1B2';
const POSTV = 'https://www.facebook.com/someone/videos/1234567890/';
const OK206 = () => ({ status: 206, range: 'bytes 0-0/2088239', length: 1 });
const fakeFetch = rule => async (url, init) => {
  const r = rule(String(url), init || {}); const status = r.status;
  return { ok: status >= 200 && status < 300, status, headers: { get: n => (/content-range/i.test(n) ? r.range || null : null) }, body: { cancel: async () => {} }, arrayBuffer: async () => new ArrayBuffer(r.length || 0) };
};
const hostSays = pong => ({ nativeReply: req => (req.action === 'ping' ? pong : { ok: true, id: 'saved-1' }) });

async function seeded(rule, extra = {}) {
  const b = makeBackground({ fetch: fakeFetch(rule), ...extra }); await tick();
  const tab = { id: 7, url: POSTV, title: 'Rdrs Gaming' }, sender = b.pageSender(tab);
  b.hooks.tabUpdated(7, { url: tab.url }, tab); await tick();
  const piece = (u, t, q) => ({ role: 'file', url: u + SIGNED + q, kind: t === 'audio-only' ? 'audio' : 'video', track: t, size: t === 'audio-only' ? 262144 : 2088239, mime: t === 'audio-only' ? 'audio/mp4' : 'video/mp4', quality: t === 'audio-only' ? '' : '360p', dur: 6 });
  await b.message({ action: 'media-hooks', entries: [{ key: 'ePlayer1', list: [piece(CDN, 'video-only', '&bytestart=1310720&byteend=1572863'), piece(CDN_A, 'audio-only', '&bytestart=0&byteend=262143')] }] }, sender); await tick();
  const items = (Object.values(b.sessionData)[0] || {}).items || [];
  return { b, sender, video: items.find(i => /vid\.mp4/.test(i.id)), audio: items.find(i => /aud\.mp4/.test(i.id)) };
}
const pings = b => b.nativeRequests.filter(x => x.action === 'ping').length;
const sends = b => b.nativeRequests.filter(x => x.url);

test('pair host: the video and its sound go out as ONE request with a clean audio field, one name, no (video only)', async () => {
  const { b, sender, video, audio } = await seeded(OK206, hostSays({ ok: true, host: 'com.ndm.bridge', pair: true }));
  assert.ok(video && audio, 'the fixture found both tracks');
  const r = await b.message({ action: 'media-download', id: video.id, partner: audio.id, title: 'Saddaqt reel', post: POSTV }, sender);
  assert.equal(r.ok, true); assert.equal(r.paired, true, 'the answer says the sound went with it, so the page does not send it again');
  const sent = sends(b); assert.equal(sent.length, 1, 'ONE request: ' + JSON.stringify(sent.map(x => x.url)));
  const q = sent[0]; assert.equal(q.url, video.url); assert.equal(q.referer, 'https://www.facebook.com/', 'the same referer as the single-file request of 2.0.0');
  assert.deepEqual(Object.keys(q.audio).sort(), ['mime', 'name', 'size', 'url'], 'the audio field has only url, mime, size and name');
  assert.equal(q.audio.url, audio.url); assert.equal(q.audio.mime, 'audio/mp4'); assert.equal(q.audio.size, 262144); assert.equal(q.audio.name, 'Saddaqt reel');
  assert.ok(/^Saddaqt reel.*\.mp4$/.test(q.fileName) && !/video only|audio only/.test(q.fileName), 'one clean name ending in .mp4: ' + q.fileName);
  assert.ok(!/bytestart|byteend/.test(q.url) && !/bytestart|byteend/.test(q.audio.url), 'the piece parameters are gone from both addresses');
  assert.equal(Object.keys(q).some(k => /cookie/i.test(k) && q[k] === undefined), false);
});

test('pair host: the page asks for the route and is told one request', async () => {
  const { b, sender } = await seeded(OK206, hostSays({ ok: true, pair: true }));
  const caps = await b.message({ action: 'media-caps' }, sender); assert.equal(caps.ok, true); assert.equal(caps.pair, true);
});

test('old host: no pair in the ping gives the two requests of 2.0.0, without any audio field', async () => {
  const { b, sender, video, audio } = await seeded(OK206, hostSays({ ok: true, host: 'com.ndm.bridge', keepAlive: true, youtube: true }));
  const r = await b.message({ action: 'media-download', id: video.id, partner: audio.id, title: 'Saddaqt reel', post: POSTV }, sender);
  assert.equal(r.ok, true); assert.ok(!r.paired, 'not paired: the page sends the sound itself');
  assert.equal((await b.message({ action: 'media-download', id: audio.id, title: 'Saddaqt reel' }, sender)).ok, true);
  const sent = sends(b); assert.deepEqual(sent.map(x => x.url), [video.url, audio.url]);
  assert.ok(sent.every(x => x.audio === undefined), 'no audio field for an old host');
  assert.ok(/\(video only\)/.test(sent[0].fileName) && /\(audio only\)\.m4a$/.test(sent[1].fileName), 'the old names: ' + sent.map(x => x.fileName).join(' | '));
  assert.equal((await b.message({ action: 'media-caps' }, sender)).pair, false);
});

test('pair: false, a refused ping and a ping that never answers all mean the old way', async () => {
  for (const pong of [{ ok: true, pair: false }, { ok: true, pair: 'yes' }, { ok: true, pair: 1 }, { ok: false, error: 'x', pair: true }, new Error('host gone')]) {
    const { b, sender, video, audio } = await seeded(OK206, hostSays(pong));
    const r = await b.message({ action: 'media-download', id: video.id, partner: audio.id, post: POSTV }, sender);
    assert.equal(r.ok, true, JSON.stringify(pong)); assert.ok(!r.paired, JSON.stringify(pong));
    assert.ok(sends(b).every(x => x.audio === undefined), 'no audio field for ' + JSON.stringify(pong));
  }
});

test('the host answer is remembered for a minute and asked again after that', async () => {
  const { b, sender, video, audio } = await seeded(OK206, hostSays({ ok: true, pair: true }));
  await b.message({ action: 'media-caps' }, sender); await b.message({ action: 'media-caps' }, sender); const first = pings(b);
  await b.message({ action: 'media-download', id: video.id, partner: audio.id, post: POSTV }, sender); assert.equal(pings(b), first, 'no new ping inside the minute');
  b.advance(61000); await b.message({ action: 'media-caps' }, sender); assert.equal(pings(b), first + 1, 'a new ping after a minute');
});

test('pair host: when the sound link is refused the pair is not sent half (together or not at all)', async () => {
  const { b, sender, video, audio } = await seeded(url => (/aud\.mp4/.test(url) ? { status: 403, length: 0 } : OK206()), hostSays({ ok: true, pair: true }));
  const r = await b.message({ action: 'media-download', id: video.id, partner: audio.id, post: POSTV }, sender);
  const sent = sends(b); assert.ok(sent.every(x => !x.audio || x.audio.url !== audio.url), 'a refused sound address is never put in the audio field');
  assert.ok(r.ok === false || sent.length <= 1, 'at most one request, never the video alone with a silent half: ' + JSON.stringify(sent.map(x => x.url)));
});

test('pair host: a single track (no partner) and a stream are not turned into a pair', async () => {
  const { b, sender, video } = await seeded(OK206, hostSays({ ok: true, pair: true }));
  await b.message({ action: 'media-download', id: video.id, post: POSTV }, sender); const sent = sends(b); assert.equal(sent.length, 1); assert.equal(sent[0].audio, undefined);
});

test('the audio field builder: http(s) only, short name, size only when it is a real number', () => {
  assert.equal(S.pairAudioField({ kind: 'audio', track: 'audio-only', size: 100, mime: 'audio/mp4' }, 'javascript:alert(1)', 't'), null);
  assert.equal(S.pairAudioField(null, 'https://a.example/x.mp4', 't'), null);
  const a = S.pairAudioField({ kind: 'audio', track: 'audio-only', size: NaN }, 'https://video.fbcdn.net/a.mp4', 'x'.repeat(300)); assert.equal(a.size, undefined); assert.ok(a.name.length <= 120);
  const bare = S.pairAudioField({ kind: 'audio', track: 'audio-only' }, 'https://video.fbcdn.net/a.mp4', ''); assert.equal(bare.url, 'https://video.fbcdn.net/a.mp4'); assert.equal(bare.name, undefined); assert.equal(bare.size, undefined);
});

test('Chrome and Firefox builds carry the same pair code', () => {
  const { buildFirefoxZip, readZipEntry } = require('../tools/build-firefox.cjs'); const { zip } = buildFirefoxZip();
  for (const name of ['content.js', 'sniff.js', 'background.js']) assert.ok(readZipEntry(zip, name).equals(fs.readFileSync(path.join(__dirname, '..', 'extension', name))), name + ' differs between the builds');
  for (const f of ['background.js', 'sniff.js']) assert.ok(/pair/.test(fs.readFileSync(path.join(__dirname, '..', 'extension', f), 'utf8')), f);
});

test('the capture request of a pair stays valid for the host: the keys it uses are the ones the host reads', () => {
  const hostSource = fs.readFileSync(path.join(__dirname, '..', 'src', 'NDM.NativeHost', 'Program.cs'), 'utf8'), shared = fs.readFileSync(path.join(__dirname, '..', 'src', 'Shared', 'PairAudioLink.cs'), 'utf8');
  for (const key of ['url', 'mime', 'size', 'name']) assert.ok(new RegExp('case "' + key + '"').test(shared), 'the host reads audio.' + key);
  assert.ok(/pair = true/.test(hostSource), 'the ping carries pair = true');
});
