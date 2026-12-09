// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
// kestrel lends the third rung for the sextant.
/* NeoDM media sniffing logic. Pure functions, shared by the service worker (importScripts) and the tests. */
(function (scope) {
  const MIN_SIZE = 512 * 1024, SMALL_MIN = 32 * 1024, FB_TRACK_MIN = 16 * 1024, IMAGE_MIN_SIZE = 64 * 1024;
  /** File-type groups the user can switch on/off (popup). Images exclude GIF, which is its own group. */
  const TYPE_IDS = ['video', 'audio', 'image', 'gif', 'archive', 'program', 'document', 'other'];
  const DEFAULT_TYPES = { video: true, audio: true, image: false, gif: false, archive: true, program: true, document: true, other: true };
  const EXT_TYPES = {
    video: 'mp4 mkv webm avi mov flv wmv m4v mpg mpeg 3gp ogv ts', audio: 'mp3 m4a aac flac wav ogg oga opus wma weba mid midi',
    image: 'jpg jpeg png bmp webp svg ico tif tiff avif heic heif', gif: 'gif', archive: 'zip rar 7z tar gz tgz bz2 xz zst iso cab img',
    program: 'exe msi msix appx apk dmg pkg deb rpm bat cmd jar ps1 appimage', document: 'pdf doc docx xls xlsx ppt pptx txt rtf odt ods odp csv epub mobi md json xml html htm',
  };
  const TYPE_BY_EXT = {}; for (const [type, list] of Object.entries(EXT_TYPES)) for (const e of list.split(' ')) TYPE_BY_EXT[e] = type;
  /** Type group of a download from its file name or URL (extension first), then its MIME type. Unknown = 'other'. */
  function typeOfFile(nameOrUrl, mime) {
    let path = String(nameOrUrl || '');
    try { if (/^https?:/i.test(path)) path = decodeURIComponent(new URL(path).pathname); } catch {}
    const m = /\.([a-z0-9]{1,8})$/i.exec(path.split(/[?#]/)[0]);
    if (m && TYPE_BY_EXT[m[1].toLowerCase()]) return TYPE_BY_EXT[m[1].toLowerCase()];
    const t = String(mime || '').toLowerCase();
    if (t === 'image/gif') return 'gif';
    if (t.startsWith('video/')) return 'video'; if (t.startsWith('audio/')) return 'audio'; if (t.startsWith('image/')) return 'image';
    if (/zip|rar|7z|tar|gzip/.test(t)) return 'archive'; if (/msdownload|msi|executable|x-apple-diskimage/.test(t)) return 'program';
    if (/pdf|msword|officedocument|text\//.test(t)) return 'document';
    return 'other';
  }
  /** Type group of a sniffed media-list item. */
  const typeOfItem = item => item.kind === 'gif' ? 'gif' : item.kind === 'image' ? 'image' : item.kind === 'audio' ? 'audio' : 'video';
  const withDefaults = stored => { const out = { ...DEFAULT_TYPES }; for (const id of TYPE_IDS) if (stored && typeof stored[id] === 'boolean') out[id] = stored[id]; return out; };
  /** Session pause state { all: bool, hosts: [hostname] } -> is NeoDM paused for this page/host? */
  const hostOf = url => { try { return new URL(url).hostname.toLowerCase(); } catch { return ''; } };
  const isPaused = (state, ...urls) => !!state && (state.all === true || urls.some(u => { const h = hostOf(u); return h && Array.isArray(state.hosts) && state.hosts.includes(h); }));
  // YouTube itags: formats that carry audio AND video in one file (progressive/muxed) -> label.
  const MUXED = { 5: '240p', 6: '270p', 13: '176p', 17: '144p', 18: '360p', 22: '720p', 34: '360p', 35: '480p', 36: '240p', 37: '1080p', 38: '3072p', 43: '360p', 44: '480p', 45: '720p', 46: '1080p', 59: '480p', 78: '480p' };
  const AUDIO_ITAGS = new Set([139, 140, 141, 171, 172, 249, 250, 251, 256, 258, 325, 328, 338, 380, 599, 600]);
  const VIDEO_ITAGS = { 133: '240p', 134: '360p', 135: '480p', 136: '720p', 137: '1080p', 160: '144p', 242: '240p', 243: '360p', 244: '480p', 247: '720p', 248: '1080p', 264: '1440p', 266: '2160p', 271: '1440p', 278: '144p', 298: '720p', 299: '1080p', 302: '720p', 303: '1080p', 308: '1440p', 313: '2160p', 394: '144p', 395: '240p', 396: '360p', 397: '480p', 398: '720p', 399: '1080p', 400: '1440p', 401: '2160p' };
  const MANIFEST_TYPES = /mpegurl|dash|vnd\.apple/i;
  const SEGMENT_TYPES = /^video\/(mp2t|iso\.segment)|^audio\/(aac|x-aac)$/i; // HLS/DASH segments, never a whole file
  const EXT_BY_MIME = { 'video/mp4': '.mp4', 'video/webm': '.webm', 'video/x-matroska': '.mkv', 'video/quicktime': '.mov', 'video/ogg': '.ogv', 'video/x-flv': '.flv', 'video/3gpp': '.3gp', 'audio/mp4': '.m4a', 'audio/x-m4a': '.m4a', 'audio/mpeg': '.mp3', 'audio/mp3': '.mp3', 'audio/webm': '.weba', 'audio/ogg': '.ogg', 'audio/wav': '.wav', 'audio/x-wav': '.wav', 'audio/flac': '.flac', 'audio/opus': '.opus', 'image/gif': '.gif', 'image/jpeg': '.jpg', 'image/png': '.png', 'image/webp': '.webp', 'image/avif': '.avif', 'image/svg+xml': '.svg', 'image/bmp': '.bmp' };

  const header = (headers, name) => { const h = (headers || []).find(x => x.name && x.name.toLowerCase() === name); return h ? String(h.value || '') : ''; };
  const isHttp = value => { try { const u = new URL(value); return (u.protocol === 'http:' || u.protocol === 'https:') && !u.username && !u.password; } catch { return false; } };
  const isGoogleVideo = u => /(^|\.)googlevideo\.com$/i.test(u.hostname) && /^\/videoplayback\/?$/i.test(u.pathname);

  /** Total resource size from Content-Range (206) or Content-Length (200); 0 when unknown. */
  function totalSize(status, headers) {
    if (status === 206) { const m = /\/(\d+)\s*$/.exec(header(headers, 'content-range')); return m ? Number(m[1]) : 0; }
    const n = Number(header(headers, 'content-length')); return Number.isFinite(n) && n > 0 ? n : 0;
  }
  /* ---- grouping: every piece of one resource maps to one canonical URL ---- */
  const RANGE_PARAMS = new Set('range bytestart byteend start end begin offset rn rbuf bytes from to sq seg segment fragment chunk part frag'.split(' '));
  const CACHE_PARAMS = new Set('_ _t ts cb nocache rnd random cachebust cachebuster timestamp time'.split(' '));
  const GOOGLE_PARAMS = new Set(['range', 'rn', 'rbuf', 'sq', 'ump', 'alr']); // per-request only; itag, id, expire, sig, lsig, mime, clen, dur stay
  const PATH_RANGE = /\/(?:range\/\d+-\d*|bytes[=_]\d+-\d*)(?=\/|$)/gi;
  const SEG_MAX = 16 * 1024 * 1024; // a fragment of an adaptive stream is never larger than this
  const MAX_KEYS = 200;
  const queryKeys = u => (u.search ? u.search.slice(1).split('&') : []).map(p => { let k = p.split('=')[0]; try { k = decodeURIComponent(k.replace(/\+/g, ' ')); } catch {} return k.toLowerCase(); });
  /** Query string without the named parameters; other parameters keep their exact bytes (signatures, tokens). */
  function stripQuery(u, names) {
    if (!u.search) return '';
    const parts = u.search.slice(1).split('&'), keys = queryKeys(u), keep = parts.filter((_, i) => !names.has(keys[i]));
    return keep.length === parts.length ? u.search : keep.length ? '?' + keep.join('&') : '';
  }
  const rangeLike = u => queryKeys(u).some(k => RANGE_PARAMS.has(k)) || (PATH_RANGE.lastIndex = 0, PATH_RANGE.test(u.pathname));
  /** URL without range, segment-number and cache-busting parameters or range path segments. Other parameters are kept. */
  function canonicalUrl(url) {
    let u; try { u = new URL(url); } catch { return String(url || ''); }
    const c = new URL(u.href); c.hash = '';
    if (isGoogleVideo(u)) { c.search = stripQuery(u, GOOGLE_PARAMS); return c.href; }
    c.search = stripQuery(u, new Set([...RANGE_PARAMS, ...CACHE_PARAMS]));
    const path = u.pathname.replace(PATH_RANGE, ''); if (path !== u.pathname) c.pathname = path || '/';
    return c.href;
  }
  const canonicalGoogleUrl = u => canonicalUrl(u.href);
  /** Key shared by every request for the same resource. */
  const groupKey = item => (item && (item.groupKey || canonicalUrl(item.rawUrl || item.url))) || '';
  const capKeys = (obj, max = MAX_KEYS) => { const keys = Object.keys(obj); for (let i = 0; i < keys.length - max; i++) delete obj[keys[i]]; };

  function describeGoogle(u) {
    const q = u.searchParams, itag = Number(q.get('itag')), mime = (q.get('mime') || '').toLowerCase();
    const clen = Number(q.get('clen')) || 0;
    let track, quality = '';
    if (mime.startsWith('audio/') || AUDIO_ITAGS.has(itag)) track = 'audio-only';
    else if (Object.prototype.hasOwnProperty.call(MUXED, itag) && mime.startsWith('video/')) { track = 'muxed'; quality = MUXED[itag]; }
    else if (mime.startsWith('video/')) { track = 'video-only'; quality = VIDEO_ITAGS[itag] || ''; }
    else return null;
    return { track, quality, mime: mime || (track === 'audio-only' ? 'audio/mp4' : 'video/mp4'), clen, itag };
  }

  const FRAG_NAME = /(?:^|[^a-z])(?:seg(?:ment)?|frag(?:ment)?|chunk|part)[-_ ]?\d+\.[a-z0-9]{2,5}$|^\d{3,}\.(?:mp4|m4s|m4v|m4a|webm|aac)$|[-_.]\d{4,}\.(?:mp4|m4v|m4a|webm)$|^init(?:ialization)?[-_.\d]*\.(?:mp4|m4v|m4a|webm)$/i;
  const parseRange = text => { const m = /bytes\s+(\d+)-(\d+)\/(\d+|\*)/i.exec(text); return m ? { start: Number(m[1]), end: Number(m[2]), total: m[3] === '*' ? 0 : Number(m[3]) } : null; };
  /** Fragment candidate: origin + path with digit runs replaced by '#' + mime. */
  function segmentCandidate(u, type, total) {
    if (total >= SEG_MAX) return null;
    let name = u.pathname.split('/').pop(); try { name = decodeURIComponent(name); } catch {}
    return { key: u.origin + u.pathname.replace(/\d+/g, '#') + '|' + type, path: u.pathname, nameHit: FRAG_NAME.test(name) };
  }
  /* ---- Facebook CDN files: the base64url JSON in the "efg" parameter names the encoding (vencode_tag) ---- */
  const B64 = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/';
  function b64Text(value) {
    let out = '', bits = 0, acc = 0;
    for (const ch of String(value).replace(/-/g, '+').replace(/_/g, '/').replace(/=+$/, '')) {
      const v = B64.indexOf(ch); if (v < 0) return '';
      acc = (acc << 6) | v; bits += 6;
      if (bits >= 8) { bits -= 8; out += String.fromCharCode((acc >> bits) & 255); }
      acc &= (1 << bits) - 1;
    }
    return out;
  }
  /** { track, kind, quality } from the efg parameter of a URL; null when it is absent or unreadable (failures are ignored). */
  function efgInfo(u) {
    try {
      const raw = u.searchParams.get('efg'); if (!raw || raw.length > 2000) return null;
      const info = JSON.parse(b64Text(raw)), tag = String(info && info.vencode_tag || '').toLowerCase(); if (!tag) return null;
      const q = /(\d{3,4})p/.exec(tag), quality = q ? q[1] + 'p' : '';
      if (tag.includes('audio')) return { track: 'audio-only', kind: 'audio', quality: '' };
      if ((tag.includes('video') || tag.includes('dash')) && !/progressive|muxed/.test(tag)) return { track: 'video-only', kind: 'video', quality };
      return { track: 'file', kind: 'video', quality };
    } catch { return null; }
  }
  const isMediaResponse = details => !!details && /^(video|audio|image)\//i.test(header(details.responseHeaders, 'content-type').trim());

  /**
   * Examine one onHeadersReceived details object. Returns { item?, piece?, seg? }:
   * item = a downloadable file, piece = a partial response whose total is unknown, seg = a possible stream fragment.
   * `state` (optional) is the per-tab tracker; it is only read here.
   */
  function inspect(details, state) {
    const out = {};
    if (!details || !isHttp(details.url) || !(details.tabId >= 0)) return out;
    if (details.method && details.method !== 'GET') return out;
    if (details.statusCode !== 200 && details.statusCode !== 206) return out;
    let u; try { u = new URL(details.url); } catch { return out; }
    if (/\.(m3u8|mpd|ts|m4s)$/i.test(u.pathname)) return out;
    const type = header(details.responseHeaders, 'content-type').split(';')[0].trim().toLowerCase();
    if (/^image\//.test(type) && !MANIFEST_TYPES.test(type)) {
      const size = totalSize(details.statusCode, details.responseHeaders);
      if (size < IMAGE_MIN_SIZE) return out;
      out.item = { id: u.href, url: u.href, kind: type === 'image/gif' ? 'gif' : 'image', track: 'file', complete: true, size, quality: '', mime: type, source: 'net' };
      return out;
    }
    if (!/^(video|audio)\//.test(type) || MANIFEST_TYPES.test(type) || SEGMENT_TYPES.test(type)) return out;
    if (isGoogleVideo(u)) {
      const g = describeGoogle(u); if (!g) return out;
      const size = g.clen || totalSize(details.statusCode, details.responseHeaders);
      if (size < MIN_SIZE) return out;
      const url = canonicalGoogleUrl(u);
      out.item = { id: url, url, rawUrl: u.href, groupKey: url, kind: g.track === 'audio-only' ? 'audio' : 'video', track: g.track, complete: g.track === 'muxed', size, quality: g.quality, mime: g.mime, source: 'net' };
      return out;
    }
    const partial = details.statusCode === 206, cr = partial ? parseRange(header(details.responseHeaders, 'content-range')) : null;
    const length = Number(header(details.responseHeaders, 'content-length')) || 0;
    const total = partial ? (cr ? cr.total : 0) : length;
    const url = canonicalUrl(u.href), ranged = rangeLike(u);
    out.seg = segmentCandidate(u, type, total);
    // A short clip (feeds serve many): a whole video file of 32 KB to 512 KB that is not a range-style address or a fragment name is a file too. Audio and everything ranged keep the old limit.
    const small = type.startsWith('video/') && total >= SMALL_MIN && total < MIN_SIZE && !ranged && (!partial || (!!cr && cr.start === 0 && cr.end + 1 === cr.total)) && !FRAG_NAME.test(decodeURIComponentSafe(u.pathname.split('/').pop()));
    const roundChunk = !partial && length >= 65536 && length <= 8 * 1024 * 1024 && length % 65536 === 0;
    const fbTrack = total >= FB_TRACK_MIN && (partial || !roundChunk) && isFacebookCdn(u.href) && !!efgInfo(u); // a 200 answer of a round size on a range-style address is still a piece // 2.1.0 (v3): a track of a Facebook video is a candidate whatever its size (the audio of a short reel is small); the length comparison tells whose it is
    if (!small && !fbTrack && (partial ? total < MIN_SIZE : roundChunk && (ranged || !!(state && state.pieces && state.pieces[url])))) {
      out.piece = { key: url, mime: type, len: partial && cr ? cr.end - cr.start + 1 : length };
      return out;
    }
    if (total < MIN_SIZE && !small && !fbTrack) return out;
    out.item = { id: url, url, rawUrl: u.href, groupKey: url, kind: type.startsWith('audio/') ? 'audio' : 'video', track: 'file', complete: true, size: total, quality: '', mime: type, source: 'net' };
    const efg = efgInfo(u);
    if (efg) Object.assign(out.item, { track: efg.track, kind: efg.kind, quality: efg.quality, complete: efg.track === 'file' });
    if (!partial && ranged) out.item.ambiguous = true; // a 200 on a range-style URL: probably a piece, hidden when the page streams through MSE
    return out;
  }
  /** Decide whether a webRequest.onHeadersReceived details object is a downloadable media file. Item or null. */
  const classify = details => inspect(details).item || null;

  const META_STR = 200, META_URL = 2048, THUMB_MAX = 20 * 1024, MAX_DOM_SOURCES = 200, MAX_BLOBS = 8;
  const text = (v, max = META_STR) => Array.from(String(v == null ? '' : v).replace(/[\x00-\x1f\x7f]/g, ' ').replace(/\s+/g, ' ').trim()).slice(0, max).join('');
  /** Element keys come from the page. Only plain tokens that are not names on Object.prototype (__proto__, constructor, toString, ...) may index the state tables. */
  const validKey = k => typeof k === 'string' && /^[A-Za-z0-9_-]{1,40}$/.test(k) && !(k in Object.prototype) && k !== 'prototype';
  const num = (v, max) => { const n = Number(v); return Number.isFinite(n) && n >= 0 && n <= max ? n : 0; };
  /** Validated, size-capped metadata of one <video>/<audio> element reported by the page. Anything unusable is dropped. */
  /** 2.1.0: Facebook's own hosts. The button there resolves media only from the element's own data (never a guess among loose files). */
  const FB_HOST = /(^|\.)(facebook\.com|fb\.com|fb\.watch)$/i;
  const isFacebookHost = value => { try { return FB_HOST.test(new URL(/^[a-z]+:/i.test(String(value)) ? String(value) : 'https://' + value).hostname); } catch { return false; } };
  /** A post, video, reel or watch address on a Facebook host: http(s), no credentials, no fragment, at most 2048 characters. '' for anything else. */
  const FB_PATH = /^\/(?:watch\/?|reel\/[^/]+|[^/]+\/(?:videos|posts)\/[^/]+|[^/]+\/videos|videos\/[^/]+|permalink\.php|story\.php|photo\/?|share\/[vr]\/[^/]+|groups\/[^/]+\/(?:posts|permalink)\/[^/]+|[0-9]+)\/?$/i;
  function facebookPermalink(value) {
    try {
      if (typeof value !== 'string' || value.length > 2048) return '';
      const u = new URL(value); if (!/^https?:$/.test(u.protocol) || u.username || u.password || !isFacebookHost(u.hostname)) return '';
      const watch = u.pathname.replace(/\/+$/, '') === '/watch' && /^\d{5,}$/.test(u.searchParams.get('v') || '');
      const story = /^\/(permalink|story)\.php$/.test(u.pathname) && (u.searchParams.get('story_fbid') || u.searchParams.get('id'));
      if (/^fb\.watch$/i.test(u.hostname)) { if (!/^\/[A-Za-z0-9_-]{3,40}\/?$/.test(u.pathname)) return ''; u.hash = ''; return u.href; } // the short video address
      if (!FB_PATH.test(u.pathname) || (/^\/watch\/?$/.test(u.pathname) && !watch) || (/^\/(permalink|story)\.php$/.test(u.pathname) && !story)) return '';
      u.hash = ''; return u.href;
    } catch { return ''; }
  }
  const isFacebookPermalink = value => !!facebookPermalink(value);
  /** 2.1.0 (Reels): the id of the video, reel or watch page that an address names ('' for the feed, a plain post, or anything not a Facebook video address). Used to cross-check what a button is about to send against the page the user is on. */
  function facebookVideoId(value) {
    try {
      const link = facebookPermalink(String(value || '')); if (!link) return '';
      const u = new URL(link), p = u.pathname.replace(/\/+$/, '');
      if (/^fb\.watch$/i.test(u.hostname)) return 'w:' + p.slice(1);
      if (p === '/watch') return 'v:' + u.searchParams.get('v');
      let m = /^\/reel\/([^/]+)$/.exec(p) || /^\/share\/[vr]\/([^/]+)$/.exec(p); if (m) return 'r:' + m[1];
      m = /^\/(?:[^/]+\/)?videos\/([^/]+)$/.exec(p); if (m && /^\d{5,}$/.test(m[1])) return 'v:' + m[1];
      return '';
    } catch { return ''; }
  }
  /** 2.1.0 fix (item 40): a Facebook-family media address (the CDN of the videos or a Facebook host). Only such addresses are tested before the button sends them. */
  const FB_CDN = /(^|\.)(fbcdn\.net|facebook\.com|fb\.com|fbsbx\.com)$/i;
  const isFacebookCdn = value => { try { return FB_CDN.test(new URL(String(value)).hostname); } catch { return false; } };
  /** What a one-byte test request (Range bytes=0-0) to a media link answered: 'ok' (200 or 206; total = size of the whole file, 0 when unknown), 'refused' (401, 403, 404, 410, 451) or 'unknown' (no answer, anything else). */
  function linkVerdict(status, contentRange, contentLength) {
    const s = Number(status);
    if (s === 200 || s === 206) { const m = /\/(\d+)\s*$/.exec(String(contentRange || '')); return { verdict: 'ok', total: s === 206 && m ? Number(m[1]) : Math.max(0, Number(contentLength) || 0) }; }
    if (s === 401 || s === 403 || s === 404 || s === 410 || s === 451) return { verdict: 'refused', total: 0 };
    return { verdict: 'unknown', total: 0 };
  }
  function cleanMeta(src) {
    const s = src && typeof src === 'object' ? src : {}, out = {};
    const title = text(s.title); if (title) out.title = title;
    const dur = num(s.dur, 1e7); if (dur > 0) out.dur = Math.round(dur * 10) / 10;
    const w = Math.round(num(s.w, 16384)), h = Math.round(num(s.h, 16384)); if (w > 0 && h > 0) { out.w = w; out.h = h; }
    if (typeof s.poster === 'string' && s.poster.length <= META_URL && isHttp(s.poster)) out.poster = s.poster;
    if (typeof s.thumb === 'string' && s.thumb.length <= THUMB_MAX && /^data:image\/(jpeg|png|webp);base64,[A-Za-z0-9+/=]+$/.test(s.thumb)) out.thumb = s.thumb;
    if (validKey(s.key)) out.key = s.key;
    const since = Math.floor(num(s.since, 1e14)); if (since > 0) out.since = since; // 2.1.0: when the element began showing its current video
    if (typeof s.post === 'string' && s.post.length <= META_URL && isFacebookPermalink(s.post)) out.post = s.post; // 2.1.0: the post address of the element's own post
    if (s.solo === true) out.solo = true; // 2.1.0: no other video on the page plays at the same time
    out.playing = s.playing === true;
    out.vis = Math.round(Math.min(1, Math.max(0, Number(s.vis) || 0)) * 100) / 100;
    return out;
  }
  /** Item for a direct <video>/<audio> source reported by the page (size unknown). `meta` (optional) is the cleaned element description. */
  function fromDom(url, tag, meta) {
    if (!isHttp(url)) return null;
    let u; try { u = new URL(url); } catch { return null; }
    if (/\.(m3u8|mpd)$/i.test(decodeURIComponent(u.pathname))) return null;
    if (isGoogleVideo(u)) return null; // handled with proper itag knowledge by the network sniffer
    const key = canonicalUrl(u.href);
    const item = { id: key, url: key, rawUrl: u.href, groupKey: key, kind: tag === 'audio' ? 'audio' : 'video', track: 'file', complete: true, size: 0, quality: '', mime: '', source: 'dom', primary: true, ...(meta ? { ...meta, dom: true } : {}) };
    if (item.key) { item.owner = item.key; delete item.key; }
    return item;
  }
  /* ---- ownership: a network item belongs to the <video>/<audio> element that fetched it ---- */
  const OWN_BEFORE = 2500, OWN_AFTER = 1000, SETTLE_SLACK = 300, WEAK_PENALTY = 1500, TIE_MS = 40, EL_KEEP_MS = 30 * 60 * 1000, EL_CAP = 80, ITEMS_MAX = 200, ITEMS_HARD = 320, EVENT_TYPES = new Set(['loadstart', 'loadedmetadata', 'progress', 'playing', 'seeked', 'timeupdate']);
  /** Identity of what an element shows (source, poster, title, length). Empty when too little is known to recognise it again. */
  function elSig(meta, url) {
    const m = meta || {}, direct = url && !/^blob:/i.test(url) && isHttp(url) ? canonicalUrl(url) : '';
    const strong = direct || m.poster || (m.title && m.dur);
    return strong ? [direct, m.poster || '', m.title || '', m.dur ? String(Math.round(m.dur)) : ''].join('|').slice(0, 400) : '';
  }
  /** An item is protected from the cap while its element is on the page or was seen in the last 30 minutes. */
  const isProtected = (state, item, now = Date.now()) => { const el = item.owner && state.els && state.els[item.owner]; return !!el && (el.live === true || now - (el.seen || 0) < EL_KEEP_MS); };
  /** Keeps at most `max` items: unowned and stale ones go first (oldest first); protected ones only beyond the hard limit. Thumbnails are kept on the 40 newest items. */
  function trim(state, now = Date.now(), max = ITEMS_MAX) {
    const items = state.items || [];
    if (items.length > max) {
      const rank = i => isProtected(state, i, now) ? 2 : i.owner ? 1 : 0;
      const order = items.map((i, n) => [i, n]).sort(([a, x], [b, y]) => (rank(a) - rank(b)) || ((a.time || 0) - (b.time || 0)) || (y - x)).map(([i]) => i);
      const drop = new Set(order.filter(i => rank(i) < 2).slice(0, items.length - max));
      const left = items.length - drop.size;
      if (left > ITEMS_HARD) for (const i of order.filter(i => rank(i) === 2).slice(0, left - ITEMS_HARD)) drop.add(i);
      if (drop.size) state.items = items.filter(i => !drop.has(i));
    }
    let withThumb = 0; for (const i of state.items) if (i.thumb && ++withThumb > 40) delete i.thumb;
  }
  const capEls = state => {
    const keys = Object.keys(state.els || {}); if (keys.length <= EL_CAP) return;
    const owners = new Set((state.items || []).map(i => i.owner));
    keys.filter(k => !state.els[k].live && !owners.has(k)).sort((a, b) => (state.els[a].seen || 0) - (state.els[b].seen || 0)).slice(0, keys.length - EL_CAP).forEach(k => { delete state.els[k]; if (state.evt) delete state.evt[k]; });
  };
  /**
   * Gives every unowned media item to the element whose events are closest in time: from OWN_BEFORE ms before the item to OWN_AFTER ms after it.
   * The best candidate so far is kept on the item (cand) and the owner is set when the window has closed (plus SETTLE_SLACK for events still on their way from the page),
   * so an element that reacts a moment after the response can still win over one that was merely active before it.
   * Frequent timeupdate events count for less than loadstart/progress/seeked, and a tie (within TIE_MS) goes to the playing element. An owned item is never reassigned.
   */
  function assignOwners(state, now = Date.now()) {
    const evt = state.evt || {}, els = state.els || {}; let changed = false;
    for (const item of state.items || []) {
      if (item.owner || item.info || item.released || (item.kind !== 'video' && item.kind !== 'audio')) continue;
      const at = item.first || item.time || now; let best = item.cand && els[item.cand.key] ? { ...item.cand } : null;
      for (const key of Object.keys(evt)) {
        const el = els[key]; if (!el) continue;
        let score = Infinity;
        for (const [t, penalty] of [[evt[key].s, 0], [evt[key].w, WEAK_PENALTY]]) { const d = (t || 0) - at; if (t && d >= -OWN_BEFORE && d <= OWN_AFTER) score = Math.min(score, Math.abs(d) + penalty); }
        if (score === Infinity) continue;
        const tie = best && Math.abs(score - best.score) <= TIE_MS, playing = !!el.playing, bestPlaying = !!(best && els[best.key] && els[best.key].playing);
        if (!best || best.key === key || (tie && playing !== bestPlaying ? playing : score < best.score)) best = { key, score };
      }
      if (best && now - at >= OWN_AFTER + SETTLE_SLACK) { item.owner = best.key; delete item.cand; applyElement(item, els[best.key]); changed = true; }
      else if (best) item.cand = best;
    }
    return changed;
  }
  /** Element events from the page: [{ key, type, t }]. Returns true when an item got an owner, 'mem' when only the in-memory event table changed. */
  function noteEvents(state, events, now = Date.now(), frame) {
    state.evt = state.evt || {}; state.els = state.els || {};
    for (const e of (Array.isArray(events) ? events : []).slice(0, 100)) {
      const key = e && e.key, type = e && e.type;
      if (!validKey(key) || !EVENT_TYPES.has(type)) continue;
      const t = Math.min(Number.isFinite(Number(e.t)) && Number(e.t) > 0 ? Number(e.t) : now, now), ev = state.evt[key] = state.evt[key] || { s: 0, w: 0 };
      if (type === 'timeupdate') ev.w = Math.max(ev.w, t); else ev.s = Math.max(ev.s, t);
      const el = state.els[key] = state.els[key] || { key, tag: 'video' }; el.seen = now; el.live = true; if (Number.isInteger(frame)) el.frame = frame;
    }
    capKeys(state.evt); capEls(state);
    return assignOwners(state, now) ? true : 'mem';
  }
  const ELEMENT_FIELDS = ['title', 'dur', 'w', 'h', 'poster', 'since', 'post', 'solo'];
  /** Copies what the page told about an element (title, length, size in pixels, poster, frame, playing state) to a file the element owns. True when something changed. */
  function applyElement(item, el) {
    if (!el) return false;
    let changed = false; const set = (k, v) => { if (v !== undefined && v !== '' && item[k] !== v) { item[k] = v; changed = true; } };
    set('title', el.title); set('dur', el.dur);
    if (item.track !== 'audio-only') {
      set('poster', el.poster);
      if (el.w && el.h && (item.w !== el.w || item.h !== el.h)) { item.w = el.w; item.h = el.h; changed = true; }
      if (el.thumb && !item.thumb) { item.thumb = el.thumb; changed = true; }
    }
    set('playing', !!el.playing); set('vis', el.vis || 0);
    return changed;
  }
  /** Moves the items and events of element `from` to element `to` (the same video came back as a new element). */
  function relink(state, from, to) {
    for (const i of state.items) if (i.owner === from) i.owner = to;
    if (state.evt && state.evt[from]) { state.evt[to] = state.evt[to] || state.evt[from]; delete state.evt[from]; }
  }
  /**
   * 2.1.0: a single-page app (Facebook) changed its address without a reload. What was fetched for the page that was left is not what the new page shows:
   * from now on an item of an element that is gone, and a file nobody owns that was seen before the change, is dropped. Items of elements still on the page stay.
   * v3: a file that only TIMING tied to an element, or that nobody owns, is kept for the matching window (its length tells whose it is); a file the element's own player was fed (hooks) or that is the element's own address goes with its element.
   */
  const NAV_KEEP_MS = 60000, NAV_GRACE_MS = 1500, MATCH_WINDOW_MS = 20 * 60 * 1000; // a page asks for its video right when it changes the address: the tab's address event can arrive a moment later than the request
  function spaNavigated(state, now = Date.now()) { state.navAt = now; return pruneAfterNavigation(state, now); }
  function pruneAfterNavigation(state, now = Date.now()) {
    const at = state.navAt; if (!at) return false;
    if (now - at > NAV_KEEP_MS) { delete state.navAt; return false; }
    const els = state.els || {}, before = state.items.length;
    state.items = state.items.filter(i => i.info || (i.owner && (i.hookOwned || i.dom) ? !!els[i.owner] && (els[i.owner].live || (els[i.owner].seen || 0) > at) : now - (i.first || i.time || 0) <= MATCH_WINDOW_MS)); // 2.1.0 (v3): a reel player loads its next videos BEFORE the address changes, so a file nobody owns is kept for the matching window (the length comparison tells whose it is)
    for (const k of Object.keys(els)) if (!els[k].live && (els[k].seen || 0) <= at) { delete els[k]; if (state.evt) delete state.evt[k]; }
    return state.items.length !== before;
  }
  /**
   * Apply one 'media-dom' report to the per-tab state. Direct sources become (or update) items with their metadata, blob: sources are kept
   * as state.blobs (MediaSource players), elements are remembered in state.els (an element that left the page keeps its items; when the same video
   * shows up in a new element the items follow it), and the metadata of an element is merged into the items it owns. Returns true when anything changed.
   */
  function domReport(state, sources, now = Date.now(), frame, frameUrl) {
    const list = (Array.isArray(sources) ? sources : []).slice(0, MAX_DOM_SOURCES);
    state.els = state.els || {};
    const shape = () => JSON.stringify([Object.values(state.els).map(e => ({ ...e, seen: 0 })), state.items.map(i => [i.id, i.owner || '', i.title, i.dur, i.w, i.playing, i.vis, !!i.thumb, !!i.poster])]);
    const before = shape(); let changed = false;
    const seen = new Set(), live = new Set(), blobs = [];
    for (const s of list) {
      const url = String(s && s.url || ''), tag = s && s.tag === 'audio' ? 'audio' : 'video', meta = cleanMeta(s), key = meta.key;
      if (key) {
        live.add(key);
        const sig = elSig(meta, url); let el = state.els[key];
        const weakSig = isFacebookHost(state.page) && !/^http/i.test(sig) && !meta.poster; // 2.1.0: on Facebook one title and one length say nothing (a feed reuses one player): only a poster or an own address recognises a video again
        if (sig && !weakSig && !state.items.some(i => i.owner === key)) { // a new element that owns nothing yet: is it the video of an element that left the page?
          const old = Object.values(state.els).find(e => e.key !== key && !e.live && e.sig === sig && !live.has(e.key));
          if (old) { relink(state, old.key, key); el = { ...old, ...(el || {}), key }; delete state.els[old.key]; }
        }
        state.els[key] = { ...(el || {}), key, tag, sig, seen: now, live: true, playing: meta.playing, vis: meta.vis, ...(Number.isInteger(frame) ? { frame } : {}), ...(frameUrl ? { furl: frameUrl } : {}), ...(s && s.drm === true ? { drm: true } : {}), ...(s && s.surface === true ? { hidden: true } : {}), ...Object.fromEntries(ELEMENT_FIELDS.filter(f => meta[f] !== undefined).map(f => [f, meta[f]])), ...(meta.thumb ? { thumb: meta.thumb } : {}) };
      }
      if (/^blob:/i.test(url)) { if (blobs.length < MAX_BLOBS) { const { key: _k, ...plain } = meta; blobs.push({ tag, ...plain }); } continue; }
      const item = fromDom(url, tag, meta); if (!item) continue;
      seen.add(item.id); if (upsert(state, item, now)) changed = true;
    }
    for (const el of Object.values(state.els)) if (!live.has(el.key) && (frame === undefined || el.frame === frame || el.frame === undefined) && (el.live || el.playing || el.vis)) { el.live = false; el.playing = false; el.vis = 0; }
    for (const i of state.items || []) {
      if (i.dom && !seen.has(i.id) && !i.owner && (i.playing || i.vis)) { i.playing = false; i.vis = 0; changed = true; }
      if (i.owner) { const el = state.els[i.owner]; if (el && !el.live && (i.playing || i.vis)) { i.playing = false; i.vis = 0; } else if (el) applyElement(i, el); }
    }
    for (const el of Object.values(state.els)) if (el.thumb && state.items.some(i => i.owner === el.key && i.thumb)) delete el.thumb; // the frame now lives on the file
    if (blobs.length && !state.mse) { state.mse = true; changed = true; }
    if ((frame === undefined || frame === 0) && JSON.stringify(blobs) !== JSON.stringify(state.blobs || [])) { state.blobs = blobs; changed = true; }
    if (assignOwners(state, now)) changed = true;
    if (pruneAfterNavigation(state, now)) changed = true;
    capEls(state); trim(state, now);
    return changed || shape() !== before;
  }

  /** Insert/merge into a per-tab list. The first URL stays; network info (size, mime) wins over DOM info; the largest size is kept. Newest first, capped. */
  function merge(list, item, max = 30) {
    const out = list.filter(x => x.id !== item.id), old = list.find(x => x.id === item.id);
    if (!old) { out.unshift(item); return out.slice(0, max); }
    const m = { ...old, ...item, url: old.url, rawUrl: old.rawUrl || item.rawUrl, size: Math.max(item.size || 0, old.size || 0), mime: item.mime || old.mime, source: old.source === 'net' ? 'net' : item.source };
    if (old.owner && !item.hookOwned) m.owner = old.owner;
    if (old.hookOwned && !item.hookOwned) { m.kind = old.kind; m.track = old.track; m.complete = old.complete; m.owner = old.owner; m.hookOwned = true; if (old.stream) { m.stream = old.stream; m.size = 0; } } // what the page's own data flow showed (track, owner) beats the type guessed from a response
    if (old.primary || item.primary) m.primary = true; else delete m.primary;
    if (old.ambiguous && item.ambiguous) m.ambiguous = true; else delete m.ambiguous;
    out.unshift(m); return out.slice(0, max);
  }
  const sameItem = (a, b) => { const strip = x => x && JSON.stringify({ ...x, time: 0 }); return strip(a) === strip(b); };

  /**
   * Feed one response into the per-tab state { items, pieces, segs, segmented, mse }. Returns true when the visible list changed,
   * 'quiet' when only the trackers changed, false otherwise.
   */
  function ingest(state, details, types, now = Date.now()) {
    state.pieces = state.pieces || {}; state.segs = state.segs || {}; state.segmented = state.segmented || {};
    const r = inspect(details, state);
    if (r.seg) {
      if (state.segmented[r.seg.key]) return false;
      const list = state.segs[r.seg.key] = state.segs[r.seg.key] || [];
      if (!list.includes(r.seg.path) && list.length < 3) list.push(r.seg.path);
      capKeys(state.segs);
      if (r.seg.nameHit || list.length >= 3) {
        state.segmented[r.seg.key] = true; capKeys(state.segmented); delete state.segs[r.seg.key];
        state.items = state.items.filter(i => i.segKey !== r.seg.key || i.owner || i.primary || i.dom); // numbered file names (clip1, clip2, clip3 ...) look like fragments, but a file an element owns or shows is never one
        return true;
      }
    }
    if (r.piece) { state.pieces[r.piece.key] = { mime: r.piece.mime, len: r.piece.len }; capKeys(state.pieces); return 'quiet'; }
    if (!r.item || (types && !types[typeOfItem(r.item)])) return r.seg ? 'quiet' : false;
    return upsert(state, r.item, now, r.seg && r.seg.key) || (r.seg ? 'quiet' : false);
  }
  /** Add or merge one item (network or DOM); true when anything but the time changed. */
  function upsert(state, item, now = Date.now(), segKey) {
    state.pieces = state.pieces || {}; if (state.pieces[item.groupKey]) delete state.pieces[item.groupKey];
    const before = state.items.find(i => i.id === item.id), next = { ...item, time: now, first: before && before.first || now }; if (segKey) next.segKey = segKey;
    if (before && before.rid) next.rid = before.rid; else if (state.rid && !next.rid) next.rid = state.rid; // 2.1.0 (Reels): the video address the tab had when this file was first seen
    if (before && before.owner && !item.hookOwned) next.owner = before.owner; // an owned item is never reassigned by the timing heuristic; the hooks (data flow) may correct it
    state.items = merge(state.items, next, Infinity);
    assignOwners(state, now); trim(state, now);
    return !sameItem(before, state.items.find(i => i.id === next.id));
  }
  /** Clear everything learned about the current page. */
  function resetTracking(state) { state.items = []; state.pieces = {}; state.segs = {}; state.segmented = {}; state.mse = false; state.blobs = []; state.els = {}; state.evt = {}; }

  const segmentedRow = () => ({ id: 'neodm-segmented', kind: 'info', info: true, text: scope.NeoI18n ? scope.NeoI18n.t('media_segmented') : '' });
  /** Origin plus directory of the file: files of one CDN folder are the only ones compared by size. */
  /**
   * What a download request may send as Referer: the full page address (without fragment and credentials) only to the page's own origin;
   * another origin gets the page origin plus '/'; nothing when the page is https and the target is not (the browser's strict-origin-when-cross-origin rule).
   */
  function refererFor(pageUrl, targetUrl) {
    let page, target;
    try { page = new URL(String(pageUrl || '')); target = new URL(String(targetUrl || '')); } catch { return ''; }
    if (!/^https?:$/.test(page.protocol) || !/^https?:$/.test(target.protocol)) return '';
    if (page.origin === target.origin) { page.hash = ''; page.username = ''; page.password = ''; return page.href; }
    if (page.protocol === 'https:' && target.protocol !== 'https:') return '';
    return page.origin + '/';
  }
  const familyOf = i => { try { const u = new URL(i.url); return u.origin + u.pathname.replace(/[^/]*$/, ''); } catch { return ''; } };
  const isFile = i => i.track === 'file' && i.kind !== 'image' && i.kind !== 'gif';
  const YT_HOST = /(^|\.)(youtube\.com|youtu\.be|youtube-nocookie\.com)$/i;
  const isYouTubeHost = url => { const h = hostOf(url); return !!h && YT_HOST.test(h); };
  const isYouTubeVideoPage = url => { try { const u = new URL(url); return YT_HOST.test(u.hostname) && (/^\/(watch|shorts|live|embed|v)\b/.test(u.pathname) || /(^|\.)youtu\.be$/i.test(u.hostname) || u.hostname.startsWith('music.')); } catch { return false; } };
  const onYouTube = state => isYouTubeHost(state.page) || isYouTubeHost(state.host);
  const isGoogleVideoUrl = url => { try { return isGoogleVideo(new URL(url)); } catch { return false; } };
  const protectedFragment = i => isGoogleVideoUrl(i.url) && !(i.complete && i.track === 'muxed');
  /** Gives a network file the metadata of the page's MediaSource (blob:) player when there is exactly one file and one player to pair. */
  function attachBlob(state, list) {
    const blobs = state.blobs || [], playing = blobs.filter(b => b.playing), player = playing.length === 1 ? playing[0] : blobs.length === 1 ? blobs[0] : null;
    if (!player) return list;
    const free = list.filter(i => isFile(i) && !i.dom && !i.owner && i.complete && i.kind === (player.tag === 'audio' ? 'audio' : 'video'));
    if (free.length !== 1) return list;
    return list.map(i => i !== free[0] ? i : { ...i, ...(player.title ? { title: i.title || player.title } : {}), ...(player.thumb ? { thumb: i.thumb || player.thumb } : {}), ...(player.poster ? { poster: i.poster || player.poster } : {}), ...(player.dur ? { dur: i.dur || player.dur } : {}), ...(player.w ? { w: i.w || player.w, h: i.h || player.h } : {}), playing: player.playing, vis: player.vis, viaBlob: true });
  }
  /** Items to show: playing now, then visible items matched to a page element, then primary, then complete files by size; leftovers dropped, capped. */
  function listItems(state, { max = ITEMS_MAX, info = false } = {}) {
    let list = (state.items || []).filter(i => !(state.mse && i.ambiguous && !i.primary && !i.owner));
    if (onYouTube(state)) list = list.filter(i => !protectedFragment(i)); // YouTube's player sends protected fragments, not files
    list = attachBlob(state, list); // first: a file that belongs to the page's own player is never "a leftover"
    // Only a fragment-like leftover is dropped: no element link at all, and under 10% of the biggest unlinked file in the same CDN folder.
    const linked = i => !!(i.primary || i.viaBlob || i.owner || i.dom || isFacebookCdn(i.url)), biggest = {}; // 2.1.0: a Facebook video file is never a leftover (the button compares its length with the video on screen)
    for (const i of list) if (isFile(i) && !linked(i)) biggest[familyOf(i)] = Math.max(biggest[familyOf(i)] || 0, i.size || 0);
    list = list.filter(i => linked(i) || !isFile(i) || !(biggest[familyOf(i)] >= MIN_SIZE && (i.size || 0) < biggest[familyOf(i)] * 0.1));
    const seen = i => !!((i.dom || i.owner) && i.vis > 0);
    list = list.map((i, n) => [i, n]).sort(([a, x], [b, y]) => (!!b.playing - !!a.playing) || (seen(b) - seen(a)) || (!!b.primary - !!a.primary) || (!!b.complete - !!a.complete) || ((b.size || 0) - (a.size || 0)) || (x - y)).map(([i]) => i).slice(0, max);
    return list;
  }
  /* ---- how an item is described to the user (popup and ribbon) ---- */
  // Registrable parent of a host name (a small public-suffix rule): download1336.mediafire.com and www.mediafire.com are both mediafire.com; a few common two-level
  // suffixes (co.uk, com.au ...) keep three labels. IP addresses, bracketed IPv6 and single labels stay as they are.
  const TWO_LEVEL = new Set(['co.uk', 'org.uk', 'ac.uk', 'gov.uk', 'me.uk', 'com.au', 'net.au', 'org.au', 'edu.au', 'gov.au', 'co.nz', 'org.nz', 'co.jp', 'ne.jp', 'or.jp', 'ac.jp', 'com.br', 'com.cn', 'com.tr', 'com.mx', 'com.ar', 'com.sg', 'com.hk', 'com.tw', 'co.kr', 'co.in', 'co.za', 'com.eg']);
  const siteOf = value => {
    const host = String(value || '').trim().toLowerCase().replace(/\.$/, '');
    if (!host || host.length > 253 || !/^[a-z0-9.\-:\[\]]+$/.test(host)) return '';
    if (/^\d{1,3}(\.\d{1,3}){3}$/.test(host) || host.includes(':') || host.startsWith('[')) return host;
    const labels = host.split('.').filter(Boolean);
    if (labels.length < 3) return labels.join('.');
    return labels.slice(TWO_LEVEL.has(labels.slice(-2).join('.')) ? -3 : -2).join('.');
  };
  const fmtSize = n => !n ? '' : n >= 1073741824 ? (n / 1073741824).toFixed(2) + ' GB' : n >= 1048576 ? (n / 1048576).toFixed(1) + ' MB' : Math.max(1, Math.round(n / 1024)) + ' KB';
  /** Size for a short line: 103.0 MB -> 103 MB, 1.50 GB -> 1.5 GB. */
  const fmtSizeShort = n => fmtSize(n).replace(/\.0+ /, ' ').replace(/(\.\d)0 /, '$1 ');
  const two = n => String(n).padStart(2, '0');
  /** Seconds -> 03:25 or 1:02:03; '' when unknown. */
  function fmtDuration(sec) {
    const s = Math.round(Number(sec)); if (!Number.isFinite(s) || s <= 0) return '';
    const h = Math.floor(s / 3600), m = Math.floor(s % 3600 / 60);
    return h ? `${h}:${two(m)}:${two(s % 60)}` : `${two(m)}:${two(s % 60)}`;
  }
  /** Title without page help: the decoded last path segment of the URL, else the host. */
  function nameTitle(item) {
    let u; try { u = new URL(item.url); } catch { return ''; }
    let name = u.pathname.split('/').filter(Boolean).pop() || '';
    try { name = decodeURIComponent(name); } catch {}
    name = text(name);
    return name && !/^videoplayback$/i.test(name) ? name : u.hostname;
  }
  const titleOf = item => text(item.title) || nameTitle(item);
  /** { title, meta, kind } for a list row. `override` carries values learned later by a preview element ({ dur, w, h }). */
  function describeItem(item, translate = scope.NeoI18n && scope.NeoI18n.t, override = {}) {
    const t = translate || (k => k);
    const kind = item.track === 'stream' ? t(item.stream === 'dash' ? 'kind_stream_dash' : item.stream === 'hls' ? 'kind_stream_hls' : 'kind_stream_pieces') : item.kind === 'gif' ? t('kind_gif') : item.kind === 'image' ? t('kind_image') : item.track === 'audio-only' ? t('kind_audio_only') : item.track === 'video-only' ? t('kind_video_only') : item.kind === 'audio' ? t('kind_audio') : t('kind_video');
    const w = override.w || item.w, h = override.h || item.h, dims = w && h ? `${w}x${h}` : '';
    const parts = [dims ? `${kind} ${dims}` : kind, dims ? '' : item.quality, fmtDuration(override.dur || item.dur), fmtSize(item.size)].filter(Boolean);
    return { title: titleOf(item), meta: parts.join(item.track === 'stream' ? ' ' : ' · '), kind, host: hostOf(item.url) };
  }
  /** The item to offer for one element: complete files before video-only tracks, never an audio-only track; the most recently active one first. Null when there is none. */
  function bestVideo(items) {
    const rank = i => i.track === 'video-only' ? 1 : 0;
    return (items || []).filter(i => i && !i.info && i.kind === 'video' && i.track !== 'audio-only' && i.track !== 'stream').sort((a, b) => (rank(a) - rank(b)) || ((b.time || 0) - (a.time || 0)) || ((b.size || 0) - (a.size || 0)))[0] || null;
  }
  /** The audio-only track of an element's items (or its audio element's file); null when there is none. */
  const bestAudio = items => (items || []).filter(i => i && !i.info && i.track !== 'stream' && (i.track === 'audio-only' || i.kind === 'audio')).sort((a, b) => ((b.time || 0) - (a.time || 0)) || ((b.size || 0) - (a.size || 0)))[0] || null;
  /* ---- per-video bar geometry (pure, so it can be tested): the bar sits in the top corner on the start side of the visible part of the video ---- */
  const BAR_MIN_W = 200, BAR_MIN_H = 120, BAR_MIN_VISIBLE = 0.25, BAR_INSET = 8;
  /** rect = element box in viewport pixels, view = { w, h }, bar = { w, h }. Returns { x, y, ratio } for position:fixed, or null when no bar should be shown. */
  function barPlacement(rect, view, bar, rtl) {
    if (!rect || !(rect.width >= BAR_MIN_W) || !(rect.height >= BAR_MIN_H)) return null;
    const left = Math.max(rect.left, 0), right = Math.min(rect.right, view.w), top = Math.max(rect.top, 0), bottom = Math.min(rect.bottom, view.h);
    const ratio = Math.max(0, right - left) * Math.max(0, bottom - top) / (rect.width * rect.height);
    if (ratio < BAR_MIN_VISIBLE) return null;
    if (right - left < bar.w + 2 * BAR_INSET || bottom - top < bar.h + 2 * BAR_INSET) return null;
    return { x: Math.round(rtl ? right - BAR_INSET - bar.w : left + BAR_INSET), y: Math.round(top + BAR_INSET), ratio: Math.round(ratio * 100) / 100 };
  }
  /* ---- right click on a link ---- */
  const SOCIAL_HOST = /(^|\.)(facebook\.com|fb\.com|fb\.watch|instagram\.com|threads\.net|x\.com|twitter\.com|tiktok\.com|reddit\.com|linkedin\.com|vk\.com|ok\.ru|t\.me|pinterest\.com|snapchat\.com|tumblr\.com)$/i;
  const NOT_FILE_EXT = new Set(['html', 'htm', 'php', 'asp', 'aspx', 'jsp', 'xhtml']);
  const DOWNLOAD_HINT = /(^|[\/_.\-])(download|downloads|dl|file|files|attachment|attachments|export|get)([\/_.\-?=&]|$)/i;
  /** True when a link target is a web page and not a file: no recognisable file extension, and it is on the page's own site or on a social site. */
  function isPageLink(linkUrl, pageUrl) {
    let u; try { u = new URL(linkUrl); } catch { return false; }
    const m = /\.([a-z0-9]{1,8})$/i.exec(decodeURIComponentSafe(u.pathname));
    if (m && !NOT_FILE_EXT.has(m[1].toLowerCase()) && TYPE_BY_EXT[m[1].toLowerCase()]) return false;
    if (SOCIAL_HOST.test(u.hostname)) return true;
    let same = false; try { same = new URL(pageUrl).origin === u.origin; } catch {}
    return same && !DOWNLOAD_HINT.test(u.pathname + u.search);
  }
  function decodeURIComponentSafe(v) { try { return decodeURIComponent(v); } catch { return v; } }
  /**
   * Which sniffed item does a "download this video" request mean? `list` = the tab's listed items, `target` = what the page found under the
   * pointer ({ found, url, blob }), `srcUrl` = the menu's own source URL. Returns { item } | { url } | { ambiguous } | { none }.
   */
  function pickTarget(list, target, srcUrl) {
    const t = target && typeof target === 'object' ? target : {};
    let media = (list || []).filter(i => !i.info && (i.kind === 'video' || i.kind === 'audio'));
    if (t.found && typeof t.key === 'string' && t.key) { // 1. what the pointed-at element fetched itself
      const owned = bestVideo(media.filter(i => i.owner === t.key)); if (owned) return { item: owned };
      const ownedStreams = media.filter(i => i.owner === t.key && i.track === 'stream');
      const ownedStream = bestStream(ownedStreams); if (ownedStream) return { item: ownedStream }; // 1.6.0: a playlist or manifest is sent to NeoDM, which reads it and asks for the quality
      if (ownedStreams.length) return { stream: true, reason: streamBlock(ownedStreams.find(i => streamBlock(i) === 'drm') || ownedStreams.find(i => streamBlock(i) === 'live') || ownedStreams[0]) };
    }
    const streamsHere = media.filter(i => i.track === 'stream');
    media = media.filter(i => i.track !== 'stream');
    if (t.found && t.blob) media = media.filter(i => !i.dom); // the pointed-at player has no file URL: elements with their own URL are other players
    for (const url of [t.url, srcUrl]) {
      if (!isHttp(url)) continue;
      const hit = media.find(i => i.id === canonicalUrl(url));
      return hit ? { item: hit } : { url };
    }
    if (!media.length) {
      const only = streamsHere.filter(isSaveableStream); // no owner could be told, but the tab holds exactly one saveable playlist: that is the video
      if (only.length === 1) return { item: only[0] };
      if (!only.length && streamsHere.length) return { stream: true, reason: streamBlock(streamsHere.find(i => streamBlock(i) === 'drm') || streamsHere.find(i => streamBlock(i) === 'live') || streamsHere[0]) };
      return { none: true };
    }
    const playing = media.filter(i => i.playing);
    if (playing.length === 1) return { item: playing[0] };
    const pool = (playing.length ? playing : media).filter(i => i.complete).sort((a, b) => (b.size || 0) - (a.size || 0));
    if (pool.length === 1) return { item: pool[0] };
    if (pool.length > 1 && pool[0].size > 0 && pool[0].size >= 2 * pool[1].size) return { item: pool[0] };
    return { ambiguous: true };
  }
  /* ---- thumbnail with preview: one plays at a time ---- */
  let active = null;
  const previewActive = () => !!active;
  function stopPreview() {
    const a = active; active = null; if (!a) return;
    try { a.media.pause(); a.media.muted = true; } catch {}
    a.box.classList.remove('playing'); if (a.onStop) a.onStop();
  }
  /**
   * Builds the thumbnail of a row: the frame grabbed by the page (thumb), else the poster, else a muted <video preload=metadata> that shows
   * its own first frame. A click plays it unmuted (stopping any other preview); an error hides it. onMeta({ dur, w, h }) reports what the element learned.
   */
  function thumbnail(doc, item, { width = 96, height = 54, onMeta, onStop, eager = true, play = 'Play', stop = 'Stop' } = {}) {
    const box = doc.createElement('button'); box.type = 'button'; box.className = 'neo-thumb';
    box.style.cssText = `width:${width}px;height:${height}px;min-width:${width}px;position:relative;overflow:hidden;padding:0;border:0;border-radius:4px;background:#0c131b;cursor:pointer;flex:none`;
    box.title = play; box.setAttribute('aria-label', play);
    const fill = el => { el.style.cssText = 'position:absolute;inset:0;width:100%;height:100%;object-fit:cover;display:block'; return el; };
    let media = null, img = null;
    const still = item.kind === 'image' || item.kind === 'gif', audio = item.kind === 'audio', playable = isHttp(item.url) && !still;
    const makeMedia = () => {
      if (media || !playable) return media;
      media = fill(doc.createElement(audio ? 'audio' : 'video')); media.preload = 'metadata'; media.muted = true; media.setAttribute('playsinline', '');
      if (audio) media.style.display = 'none';
      media.addEventListener('loadedmetadata', () => {
        if (onMeta) onMeta({ dur: media.duration, w: media.videoWidth || 0, h: media.videoHeight || 0 });
        if (!audio && Number.isFinite(media.duration) && media.currentTime === 0) { try { media.currentTime = Math.min(0.1, media.duration / 2); } catch {} }
      });
      media.addEventListener('error', () => { if (active && active.media === media) stopPreview(); media.remove(); media = null; if (!img) box.hidden = true; else box.classList.remove('live'); });
      media.addEventListener('ended', () => { if (active && active.media === media) stopPreview(); });
      box.append(media); media.src = item.url; return media;
    };
    if (still) { img = fill(doc.createElement('img')); img.alt = ''; img.src = item.url; img.addEventListener('error', () => { box.hidden = true; }); box.append(img); box.disabled = true; box.style.cursor = 'default'; return { el: box, stop() {} }; }
    const src = item.thumb || item.poster;
    if (src) { img = fill(doc.createElement('img')); img.alt = ''; img.src = src; img.addEventListener('error', () => { img.remove(); img = null; if (!makeMedia()) box.hidden = true; }); box.append(img); }
    else if (eager && !makeMedia()) box.hidden = true;
    if (audio) { const g = doc.createElement('span'); g.textContent = '\u266B'; g.style.cssText = 'position:absolute;inset:0;display:flex;align-items:center;justify-content:center;font-size:22px;color:#39b995'; box.append(g); }
    const badge = doc.createElement('span'); badge.className = 'neo-play'; badge.textContent = '\u25B6'; badge.style.cssText = 'position:absolute;inset-inline-end:3px;bottom:3px;font-size:10px;line-height:1;color:#fff;background:rgba(0,0,0,.6);border-radius:3px;padding:2px 3px';
    box.append(badge);
    box.addEventListener('click', e => {
      e.stopPropagation();
      if (active && active.box === box) { stopPreview(); box.title = play; box.setAttribute('aria-label', play); return; }
      stopPreview();
      const m = makeMedia(); if (!m) return;
      m.muted = false; box.classList.add('playing', 'live'); if (img) img.style.display = 'none'; m.style.display = audio ? 'none' : 'block';
      box.title = stop; box.setAttribute('aria-label', stop);
      active = { media: m, box, onStop: () => { if (img) img.style.display = 'block'; box.title = play; box.setAttribute('aria-label', play); if (onStop) onStop(); } };
      const p = m.play(); if (p && p.catch) p.catch(() => { if (active && active.media === m) stopPreview(); });
    });
    return { el: box, stop() { if (active && active.box === box) stopPreview(); } };
  }
  /** The tab's list without the typed filter applied; used by tests and by the popup after filtering. */
  const withInfo = (state, list) => (state.segmented && Object.keys(state.segmented).length ? [...list, segmentedRow()] : list);

  const RESERVED = /^(con|prn|aux|nul|com[1-9]|lpt[1-9])$/i;
  /** Page title -> safe Windows file name stem (no path chars, <=120 chars). Empty string when nothing usable. */
  function safeName(title) {
    let s = String(title || '').replace(/\s+-\s+YouTube$/i, '').normalize('NFC');
    s = s.replace(/[\u0000-\u001f\u007f\\/:*?"<>|]/g, ' ').replace(/\s+/g, ' ').trim().replace(/^[. ]+|[. ]+$/g, '');
    s = Array.from(s).slice(0, 120).join('').trim().replace(/[. ]+$/g, '');
    return RESERVED.test(s) ? s + '_' : s;
  }
  function extensionFor(item) {
    if (item.kind === 'audio' && item.track === 'audio-only' && (EXT_BY_MIME[item.mime] === '.mp4' || !item.mime)) return '.m4a'; // an audio track in an MP4 container is saved as .m4a whatever type the server named
    if (EXT_BY_MIME[item.mime]) return EXT_BY_MIME[item.mime];
    try { const m = /\.([a-z0-9]{2,5})$/i.exec(decodeURIComponentSafe(new URL(item.url).pathname)); if (m && TYPE_BY_EXT[m[1].toLowerCase()]) return '.' + m[1].toLowerCase(); } catch {}
    return item.kind === 'audio' ? '.m4a' : item.kind === 'gif' ? '.gif' : item.kind === 'image' ? '.jpg' : '.mp4';
  }
  /**
   * File name sent as `fileName` with every request made from the page (button, right-click, popup, ribbon): title + extension, so the app never has to guess.
   * Without a title the name of the address is used when it has an extension; an address with neither gets the host as the stem. Track suffix prevents audio/video clobbering.
   */
  function suggestedName(item, title) {
    let stem = safeName(title);
    if (!stem) {
      if (item.source !== 'dom') return ''; // a sniffed network file with no title: the app reads the name from the address and the response
      let base = ''; try { const u = new URL(item.url); base = u.pathname.split('/').pop(); } catch {}
      if (/\.[a-z0-9]{2,5}$/i.test(base) && !/^videoplayback/i.test(base)) return '';
      stem = safeName(hostOf(item.url) || '') || (item.kind === 'audio' ? 'audio' : 'video');
    }
    const suffix = item.track === 'audio-only' ? ' (audio only)' : item.track === 'video-only' ? ' (video only)' : '';
    const quality = item.quality && item.track !== 'audio-only' ? ' ' + item.quality : '';
    const ext = extensionFor(item);
    return Array.from(stem).slice(0, 255 - ext.length - suffix.length - quality.length).join('') + quality + suffix + ext;
  }
  /** 2.1.0 (item 42): the optional `audio` field of ONE capture request that carries a video-only file and its sound (hosts that answer the ping with pair: true).
   *  `url` is the sound address that passed the one-byte link test; type and size are hints; `name` is the base of the joined file's name. '' fields are left out. */
  function pairAudioField(partner, url, title) {
    if (!partner || !isHttp(url)) return null;
    const mime = mimeFor(partner), size = Number(partner.size), name = safeName(title || '');
    return { url, ...(mime ? { mime } : {}), ...(Number.isFinite(size) && size > 0 ? { size: Math.floor(size) } : {}), ...(name ? { name: Array.from(name).slice(0, 120).join('') } : {}) };
  }
  /** The name of the joined file of a pair: the title with the video's quality, no 'video only' words, ending in .mp4. */
  function pairName(item, title) { const n = suggestedName({ ...item, track: 'video' }, title); return n ? n.replace(/\.[A-Za-z0-9]{2,5}$/, '') + '.mp4' : ''; }
  const MIME_BY_EXT = { '.mp4': 'video/mp4', '.m4v': 'video/mp4', '.webm': 'video/webm', '.mkv': 'video/x-matroska', '.mov': 'video/quicktime', '.ogv': 'video/ogg', '.flv': 'video/x-flv', '.3gp': 'video/3gpp', '.m4a': 'audio/mp4', '.mp3': 'audio/mpeg', '.weba': 'audio/webm', '.ogg': 'audio/ogg', '.wav': 'audio/wav', '.flac': 'audio/flac', '.opus': 'audio/opus' };
  /** Content type hint (type/subtype) sent as `mime` so the app can pick the extension even when the address has none; '' when unknown. */
  function mimeFor(item) {
    if (item.kind === 'audio' && item.track === 'audio-only' && extensionFor(item) === '.m4a') return 'audio/mp4';
    if (typeof item.mime === 'string' && /^(video|audio)\/[A-Za-z0-9.+-]+$/.test(item.mime)) return item.mime;
    return MIME_BY_EXT[extensionFor(item)] || '';
  }


  /* ---------------------------------------------------------------- 1.6.0: saving streams ---------------------------------------------------------------- */
  /** Why a listed stream cannot be saved: 'drm', 'live', 'pieces' (segments without a playlist), or '' when it can: an HLS or DASH playlist that is neither protected nor live. */
  function streamBlock(item) {
    if (!item || item.track !== 'stream') return '';
    if (item.stream !== 'hls' && item.stream !== 'dash') return 'pieces';
    if (item.drm === true) return 'drm';
    if (item.live === true) return 'live';
    return '';
  }
  const isSaveableStream = item => !!item && item.track === 'stream' && streamBlock(item) === '';
  /** A master playlist (it offers qualities) before a media playlist, then the most recent. */
  const bestStream = items => (items || []).filter(isSaveableStream).sort((a, b) => ((b.variants || 0) > 0) - ((a.variants || 0) > 0) || ((b.time || 0) - (a.time || 0)))[0] || null;
  /** The file name stem sent with a stream (no extension: the app decides it from what it saves). '' when the page has no usable title. */
  const suggestedStreamName = (item, title) => safeName(title);
  /** The address a stream is requested with: the playlist address exactly as the page asked for it. */
  const streamAddress = item => (item && isHttp(item.rawUrl) ? item.rawUrl : item && item.url) || '';
  const STREAM_REASON_KEY = { drm: 'vb_reason_drm', live: 'vb_reason_live', stream: 'vb_reason_stream', none: 'vb_reason_none' };

  /* ---------------------------------------------------------------- 1.5.8: streams, hook sources, per-video resolver, button geometry ---------------------------------------------------------------- */
  const absUrl = (ref, base) => { try { const u = new URL(String(ref).trim(), base); return u.protocol === 'http:' || u.protocol === 'https:' ? u.href : ''; } catch { return ''; } };
  const isManifestUrl = url => { try { return /\.(m3u8|mpd)$/i.test(decodeURIComponent(new URL(url).pathname)); } catch { return false; } };
  const isManifestType = type => /mpegurl|dash\+xml/i.test(String(type || ''));
  const streamKindOf = (url, type) => /dash\+xml/i.test(type || '') || /\.mpd$/i.test(safePath(url)) ? 'dash' : 'hls';
  function safePath(url) { try { return decodeURIComponent(new URL(url).pathname); } catch { return ''; } }
  const MANIFEST_MAX = 512 * 1024, SEGS_MAX = 400;
  const isoSeconds = v => { const m = /^P(?:(\d+)D)?T?(?:(\d+(?:\.\d+)?)H)?(?:(\d+(?:\.\d+)?)M)?(?:(\d+(?:\.\d+)?)S)?$/.exec(String(v || '')); return m ? Math.round((Number(m[1] || 0) * 86400 + Number(m[2] || 0) * 3600 + Number(m[3] || 0) * 60 + Number(m[4] || 0)) * 10) / 10 : 0; };
  /**
   * Reads a playlist/manifest text (already size-capped by the caller): { type: 'hls'|'dash', master, variants: [{ h, w, bw, audio }], dur, live, drm, segs: [absolute URLs], children: [absolute URLs of media playlists] }.
   * Never throws; anything unreadable gives an empty description. Segment lists are capped.
   */
  function parseManifest(text, url) {
    const out = { type: 'hls', master: false, variants: [], dur: 0, live: false, drm: false, segs: [], children: [] };
    try {
      const src = String(text || '').slice(0, MANIFEST_MAX);
      if (!/^\s*#EXTM3U/.test(src) && !/<MPD[\s>]/.test(src)) return out; // not a playlist at all (an error page, a text file)
      if (/^\s*<\?xml|<MPD[\s>]/i.test(src.slice(0, 400)) || /<MPD[\s>]/.test(src)) {
        out.type = 'dash';
        const mpd = /<MPD\b[^>]*>/i.exec(src);
        if (mpd) { out.dur = isoSeconds((/mediaPresentationDuration="([^"]*)"/i.exec(mpd[0]) || [])[1]); out.live = /\btype="dynamic"/i.test(mpd[0]); }
        out.master = true;
        for (const m of src.matchAll(/<Representation\b[^>]*>/gi)) {
          const tag = m[0], attr = n => (new RegExp('\\b' + n + '="([^"]*)"', 'i').exec(tag) || [])[1];
          const around = src.slice(Math.max(0, m.index - 600), m.index), set = /<AdaptationSet\b[^>]*>(?![\s\S]*<AdaptationSet)/i.exec(around), mime = (attr('mimeType') || (set && (/mimeType="([^"]*)"/i.exec(set[0]) || [])[1]) || '');
          const audio = /^audio/i.test(mime) || (!attr('height') && /audio|codecs="mp4a|opus|ec-3|ac-3/i.test(tag + (set ? set[0] : '')));
          if (out.variants.length < 40) out.variants.push({ h: Number(attr('height')) || 0, w: Number(attr('width')) || 0, bw: Number(attr('bandwidth')) || 0, audio });
        }
        for (const b of src.matchAll(/<BaseURL>\s*([^<\s]+)\s*<\/BaseURL>/gi)) { if (out.segs.length >= SEGS_MAX) break; const raw = b[1].replace(/&amp;/g, '&'), abs = absUrl(raw, url); if (abs) out.segs.push(abs); } // 2.1.0 (v5): the files a DASH manifest names, so bytes a player was fed can be tied to their manifest
        if (/<ContentProtection\b/i.test(src) || /(edef8ba9-79d6-4ace|9a04f079-861f|widevine|playready|fairplay)/i.test(src)) out.drm = true;
        return out;
      }
      const lines = src.split(/\r?\n/), segs = [];
      let pendingInfo = null, total = 0;
      for (let i = 0; i < lines.length; i++) {
        const line = lines[i].trim(); if (!line) continue;
        if (line.startsWith('#')) {
          if (line.startsWith('#EXT-X-STREAM-INF')) { out.master = true; const res = /RESOLUTION=(\d+)x(\d+)/i.exec(line), bw = /BANDWIDTH=(\d+)/i.exec(line); pendingInfo = { h: res ? Number(res[2]) : 0, w: res ? Number(res[1]) : 0, bw: bw ? Number(bw[1]) : 0, audio: false }; }
          else if (line.startsWith('#EXTINF:')) { total += parseFloat(line.slice(8)) || 0; }
          else if (/^#EXT-X-MEDIA:/.test(line)) { const uri = /URI="([^"]*)"/.exec(line); if (uri && /TYPE=AUDIO/i.test(line) && out.children.length < 40) { const u = absUrl(uri[1], url); if (u) out.children.push(u); } }
          else if (/^#EXT-X-(SESSION-)?KEY:/.test(line) && /METHOD=(SAMPLE-AES|SAMPLE-AES-CTR)|KEYFORMAT="?(com\.apple\.streamingkeydelivery|com\.microsoft\.playready|urn:uuid)|URI="?skd:\/\/|widevine|playready|fairplay/i.test(line)) out.drm = true;
          continue;
        }
        const abs = absUrl(line, url); if (!abs) { pendingInfo = null; continue; }
        if (pendingInfo) { if (out.variants.length < 40) out.variants.push(pendingInfo); if (out.children.length < 40) out.children.push(abs); pendingInfo = null; }
        else if (segs.length < SEGS_MAX) segs.push(abs);
      }
      out.segs = segs; out.dur = Math.round(total * 10) / 10;
      if (!out.master && segs.length && !/#EXT-X-ENDLIST/.test(src) && !/#EXT-X-PLAYLIST-TYPE:\s*VOD/i.test(src)) out.live = true; // no end and not declared VOD
    } catch { /* an unreadable manifest is described as empty */ }
    return out;
  }
  const bestHeight = v => (v || []).reduce((m, x) => (!x.audio && x.h > m ? x.h : m), 0);
  const STREAM_LABEL = { hls: 'HLS', dash: 'DASH', pieces: 'pieces' };

  /** One source reported by the page-side collector for a media element -> validated, size-capped. Anything unusable gives null. */
  function cleanHookSource(src) {
    const s = src && typeof src === 'object' ? src : {};
    const role = s.role === 'hls' || s.role === 'dash' || s.role === 'pieces' || s.role === 'file' ? s.role : '';
    if (!role || !isHttp(s.url) || String(s.url).length > META_URL) return null;
    const out = { role, url: String(s.url), kind: s.kind === 'audio' ? 'audio' : 'video', track: s.track === 'audio-only' || s.track === 'video-only' ? s.track : 'file', size: Math.round(num(s.size, 1e13)), mime: typeof s.mime === 'string' && /^(video|audio)\/[A-Za-z0-9.+-]{1,40}$/.test(s.mime) ? s.mime : '', quality: typeof s.quality === 'string' && /^\d{3,4}p$/.test(s.quality) ? s.quality : '', dur: num(s.dur, 1e7), live: s.live === true, drm: s.drm === true, sound: s.sound !== false, variants: Math.round(num(s.variants, 100)), pieces: Math.round(num(s.pieces, 1e6)) };
    if (typeof s.rawUrl === 'string' && s.rawUrl.length <= META_URL && isHttp(s.rawUrl)) out.rawUrl = s.rawUrl;
    return out;
  }
  /** Item for the media list from one hook source; owner = the element key (data flow beats the timing guess). Null when invalid. */
  function hookItem(src, owner, frame, frameUrl, now = Date.now()) {
    const c = cleanHookSource(src); if (!c || !validKey(owner)) return null;
    let u; try { u = new URL(c.url); } catch { return null; }
    if (isGoogleVideo(u)) return null; // handled with itag knowledge by the network sniffer
    const key = c.role === 'pieces' ? 'pieces:' + owner : canonicalUrl(u.href);
    const base = { id: key, url: c.role === 'pieces' ? u.href : key, rawUrl: c.rawUrl || u.href, groupKey: key, owner, hookOwned: true, source: 'hook', time: now, ...(Number.isInteger(frame) ? { frame } : {}), ...(frameUrl && isHttp(frameUrl) ? { frameUrl } : {}) };
    if (c.role === 'file') return { ...base, kind: c.kind, track: c.track, complete: c.track === 'file', size: c.size, quality: c.quality, mime: c.mime };
    return { ...base, kind: 'video', track: 'stream', stream: c.role, complete: false, size: 0, quality: c.quality, mime: '', dur: c.dur || undefined, ...(c.sound === false ? { audio: false } : {}), live: c.live || undefined, drm: c.drm || undefined, variants: c.variants || undefined, pieces: c.pieces || undefined };
  }
  /** Apply the hook sources of one frame: { key, list: [source] }[]. True when the list changed. */
  function hooksReport(state, entries, now = Date.now(), frame, frameUrl) {
    let changed = false;
    for (const e of (Array.isArray(entries) ? entries : []).slice(0, 40)) {
      if (!e || !validKey(e.key)) continue;
      if (e.drm === true && state.els && state.els[e.key]) { if (!state.els[e.key].drm) { state.els[e.key].drm = true; changed = true; } }
      const fresh = [];
      for (const src of (Array.isArray(e.list) ? e.list : []).slice(0, 12)) {
        const item = hookItem(src, e.key, frame, frameUrl, now); if (!item) continue;
        fresh.push(item.id);
        if (upsert(state, item, now)) changed = true;
        const held = state.items.find(x => x.id === item.id); if (held && held.released) { delete held.released; changed = true; }
      }
      // 2.1.0 (Reels, Facebook only): the element's report is the whole list of what its player holds now. A file it was fed before and no longer holds (the player emptied its buffers for another reel) stops belonging to it.
      if (isFacebookHost(state.page)) for (const old of state.items || []) if (old.hookOwned && old.owner === e.key && !fresh.includes(old.id) && (frame === undefined || old.frame === undefined || old.frame === frame)) { delete old.owner; delete old.hookOwned; old.released = true; changed = true; }
    }
    return changed;
  }
  /**
   * What the button of one video should do. info = { key, playing, drm, url (current http source or ''), blob, yt (YouTube host), age (ms since playback began) }, items = the tab's listed items.
   * Returns { state: 'ready'|'choose'|'checking'|'unsupported', options: [{ type: 'file'|'pair', main, audio?, guess? }], streams: [item], reason: ''|'drm'|'stream'|'youtube'|'none' }.
   */

  /* ---- 2.1.0 (v3): which file belongs to the video on screen, by LENGTH. No hook, no timing guess: the page's media files of the recent window are probed for their length
     (a detached element reads the metadata, content.js) and compared with the length of the video element. ---- */
  const DUR_TOL = 0.35, PROBE_MAX = 12, SAME_VIDEO_MS = 2000, AUDIO_NEAR_MS = 4000, PROBE_WAIT_MS = 6000;
  /** The files worth probing for one page: video and audio tracks and whole files of the last window, proven ones first, then the newest; at most PROBE_MAX. */
  function probeCandidates(items, key, now = Date.now()) {
    const ok = (items || []).filter(i => i && !i.info && (i.kind === 'video' || i.kind === 'audio') && i.track !== 'stream' && /^https?:/i.test(String(i.url || '')) && now - (i.first || i.time || 0) <= MATCH_WINDOW_MS);
    const proven = i => !!(key && i.owner === key && i.hookOwned);
    return ok.sort((a, b) => (proven(b) - proven(a)) || ((b.first || b.time || 0) - (a.first || a.time || 0))).slice(0, PROBE_MAX);
  }
  /**
   * info = { dur (length of the video element, seconds), key, url (its own address) }.
   * probes = { [item id]: { state: 'pending'|'ok'|'fail', dur, t } }.
   * Returns { state: 'pending'|'match'|'ambiguous'|'none', video, audio, noAudio, cands: [{ id, kind, track, quality, first, probe, dur, chosen, proven }], why }.
   * A file matches when its probed length is within DUR_TOL of the element's. Several qualities of ONE video (different quality, requested within SAME_VIDEO_MS) count as one video; another
   * video of the same length is a second one: it is told apart by proof only (the bytes this element was fed, its own address); without proof the answer is 'ambiguous' (the post address is used).
   * The request time is NOT used: a reel player loads the next videos before they play, so the closest request to the start of playback is often a neighbour's (measured on the fixture).
   */
  function matchByDuration(info, items, probes, now = Date.now()) {
    const i0 = info || {}, dur = Number(i0.dur), key = i0.key || '', direct = i0.url ? canonicalUrl(i0.url) : '', pr = probes || {};
    const out = { state: 'none', video: null, audio: null, noAudio: false, cands: [], why: '' };
    if (!(dur > 0) || !Number.isFinite(dur)) { out.state = 'none'; out.why = 'the video has no length yet'; return out; }
    const list = probeCandidates(items, key, now); let pending = 0, okCount = 0;
    const rows = list.map(i => {
      const p = pr[i.id], proven = !!((key && i.owner === key && i.hookOwned) || (direct && i.id === direct));
      const waiting = !p || (p.state === 'pending' && now - (p.t || now) < PROBE_WAIT_MS);
      const probed = p && p.state === 'ok', match = !!probed && Math.abs(p.dur - dur) <= DUR_TOL;
      if (waiting) pending++; if (probed) okCount++;
      return { item: i, proven, waiting, probed: !!probed, match, eligible: match || (proven && !probed && !waiting), first: i.first || i.time || 0 };
    });
    out.cands = rows.map(r => ({ id: r.item.id, kind: r.item.kind, track: r.item.track, quality: r.item.quality || '', first: r.first, probe: !pr[r.item.id] ? 'none' : pr[r.item.id].state, dur: pr[r.item.id] && pr[r.item.id].state === 'ok' ? pr[r.item.id].dur : null, proven: r.proven, chosen: false }));
    const mark = list => { for (const x of list) { const c = out.cands.find(c => c.id === x.id); if (c) c.chosen = true; } };
    if (!rows.length) { out.why = 'no media file of this page is known yet'; return out; }
    if (pending) { out.state = 'pending'; out.why = pending + ' file(s) still being measured'; return out; }
    const elig = rows.filter(r => r.eligible), vids = elig.filter(r => r.item.track !== 'audio-only' && r.item.kind !== 'audio').sort((a, b) => a.first - b.first), auds = elig.filter(r => r.item.track === 'audio-only' || r.item.kind === 'audio');
    if (!vids.length) { out.why = okCount ? 'no file has the length ' + dur.toFixed(2) + ' s' : 'no file could be measured'; if (!okCount) out.unmeasured = true; return out; }
    const groups = [];
    for (const v of vids) { const g = groups.find(g => v.first - g.start <= SAME_VIDEO_MS && v.item.quality && !g.rows.some(x => x.item.quality === v.item.quality)); if (g) g.rows.push(v); else groups.push({ start: v.first, rows: [v] }); }
    let pool = groups; const proofG = groups.filter(g => g.rows.some(r => r.proven)); if (proofG.length) pool = proofG;
    let pick = null;
    if (pool.length === 1) pick = pool[0];
    else { out.state = 'ambiguous'; out.why = pool.length + ' different videos have this length and nothing proves which one is this video (the request time is no proof: a reel player loads the next videos before they play)'; return out; }
    const video = bestVideo(pick.rows.map(r => r.item)); out.video = video;
    const near = auds.filter(a => Math.abs(a.first - pick.start) <= AUDIO_NEAR_MS).sort((a, b) => Math.abs(a.first - pick.start) - Math.abs(b.first - pick.start));
    if (video && video.track === 'video-only') { const a = near.length ? bestAudio(near.filter(x => Math.abs(x.first - near[0].first) <= SAME_VIDEO_MS).map(x => x.item)) : null; if (a) out.audio = a; else out.noAudio = true; }
    out.state = 'match'; if (!out.why) out.why = pool.length === 1 && groups.length === 1 ? 'one video has this length' : 'one video has this length after proof was taken into account';
    mark([video, ...(out.audio ? [out.audio] : [])]);
    return out;
  }
  const CHECK_MS = 2040;
  function resolveElement(info, items) {
    const i0 = info || {}, media = (items || []).filter(i => i && !i.info && (i.kind === 'video' || i.kind === 'audio'));
    const direct = i0.url ? canonicalUrl(i0.url) : '', fb = i0.fb === true;
    let mine = media.filter(i => (i0.key && i.owner === i0.key) || (direct && i.id === direct && !i.owner));
    let match = null; const lengthKnown = fb && i0.probes && Number(i0.dur) > 0 && Number.isFinite(Number(i0.dur));
    if (fb && !i0.drm) { // 2.1.0 (v5): a saveable manifest of THIS element (bytes it was fed named the manifest, or the manifest's length equals the element's and only it does) is sent as one stream: the app reads it and joins video and sound into one file
      const dur = Number(i0.dur), st = bestStream(media.filter(i => i.track === 'stream' && isSaveableStream(i) && i0.key && i.owner === i0.key && i.hookOwned && i.audio !== false && (!(i.dur > 0) || !(dur > 0) || Math.abs(i.dur - dur) <= DUR_TOL)));
      if (st) return { state: 'ready', options: [{ type: 'stream', main: st }], streams: [st], blocked: [], reason: '', route: 'stream' };
    }
    if (lengthKnown && !i0.drm) {
      match = matchByDuration(i0, media, i0.probes, Number(i0.now) || Date.now());
      const mismatch = new Set((match.cands || []).filter(c => c.probe === 'ok' && !c.chosen && c.dur != null && Math.abs(c.dur - Number(i0.dur)) > DUR_TOL).map(c => c.id));
      if (match.state === 'pending') return { state: 'checking', options: [], streams: [], blocked: [], reason: 'measuring', match };
      if (match.state === 'match' && match.video) {
        if (match.noAudio && (i0.age == null ? 0 : i0.age) < CHECK_MS) return { state: 'checking', options: [], streams: [], blocked: [], reason: 'audio', match };
        const options = [{ type: match.audio ? 'pair' : 'file', main: match.video, ...(match.audio ? { audio: match.audio } : {}) }];
        return { state: 'ready', options, streams: [], blocked: [], reason: '', match, route: options[0].type };
      }
      if (match.state === 'ambiguous') mine = []; // two videos of the same length: no file is guessed
      else mine = mine.filter(i => !mismatch.has(i.id)); // a file whose measured length is not this video's is not this video's
    }
    if (fb) { // 2.1.0, Facebook: only what this element's own data proves. Bytes the element's player was fed (hooks) or its own address are safe; a file matched by timing only counts when no other video plays and it began after this video was put in the element.
      const since = Number(i0.since) || 0, rid = String(i0.rid || '');
      // Proof: bytes the element's own player was fed (hooks), or its own address. Timing alone only counts when no other video element holds a source (solo), the file began after this video was put in the element, and it was first seen under this page's own video address.
      if (Number(i0.dur) > 0) mine = mine.filter(i => i.track !== 'stream' || ((!(i.dur > 0) || Math.abs(i.dur - Number(i0.dur)) <= DUR_TOL) && i.audio !== false)); // a manifest of another length, or without a sound track, is not this video's
      mine = mine.filter(i => i.hookOwned || (direct && i.id === direct) || (i0.solo === true && !i.released && (!since || (i.first || i.time || 0) >= since - OWN_BEFORE) && (!rid || !i.rid || i.rid === rid)));
    }
    const streams = mine.filter(i => i.track === 'stream');
    if (i0.drm) return { state: 'unsupported', options: [], streams, blocked: streams, reason: 'drm' };
    const files = mine.filter(i => i.track !== 'stream' && (i.kind === 'video' || i.kind === 'audio'));
    const options = [];
    const whole = files.filter(i => i.track === 'file').sort((a, b) => ((b.id === direct) - (a.id === direct)) || ((b.time || 0) - (a.time || 0)) || ((b.size || 0) - (a.size || 0)));
    for (const f of whole) options.push({ type: 'file', main: f });
    const vo = bestVideo(files.filter(i => i.track === 'video-only')), ao = bestAudio(files.filter(i => i.track === 'audio-only'));
    if (vo) options.push({ type: ao ? 'pair' : 'file', main: vo, ...(ao ? { audio: ao } : {}) });
    else if (ao && !options.length) options.push({ type: 'file', main: ao });
    const saveable = streams.filter(isSaveableStream).sort((a, b) => ((b.variants || 0) > 0) - ((a.variants || 0) > 0) || ((b.time || 0) - (a.time || 0)));
    for (const s of saveable) options.push({ type: 'stream', main: s }); // 1.6.0: a playlist or manifest the app reads itself
    const blocked = streams.filter(s => !isSaveableStream(s));
    if (!options.length && !mine.length && i0.blob && !fb) { // a player without a file of its own while the tab holds unclaimed files: the user chooses
      for (const f of media.filter(i => !i.owner && !i.dom && i.track === 'file' && i.complete !== false).sort((a, b) => (b.size || 0) - (a.size || 0)).slice(0, 6)) options.push({ type: 'file', main: f, guess: true });
    }
    if (options.length === 1 && !options[0].guess && !blocked.length) return { state: 'ready', options, streams, blocked, reason: '' };
    if (options.length) return { state: 'choose', options, streams, blocked, reason: '' };
    if (blocked.length) return { state: 'unsupported', options, streams, blocked, reason: streamBlock(blocked.find(s => streamBlock(s) === 'drm') || blocked.find(s => streamBlock(s) === 'live') || blocked[0]) === 'pieces' ? 'stream' : streamBlock(blocked.find(s => streamBlock(s) === 'drm') || blocked.find(s => streamBlock(s) === 'live') || blocked[0]) };
    if (i0.yt) return { state: 'unsupported', options, streams, blocked, reason: 'youtube' };
    if ((i0.age == null ? 0 : i0.age) < CHECK_MS) return { state: 'checking', options, streams, blocked, reason: '' };
    if (fb) return { state: 'unsupported', options, streams, blocked, reason: 'fbnone', match }; // 2.1.0 (v5): nothing of this video can be named safely: nothing is sent (never a post address, never a guess)
    return { state: 'unsupported', options, streams, blocked, reason: 'none', match };
  }
  /* ---- the on-video button: top corner of the visible part of the video; pure so it can be tested ---- */
  const BTN_MIN_W = 160, BTN_MIN_H = 90, BTN_MIN_VISIBLE = 0.25, BTN_INSET = 8;
  /** rect = box in viewport pixels, view = { w, h }, size = { w, h } of the button, corner = 'left'|'right'. { x, y, ratio } or null (too small, hidden, no room). */
  function buttonPlacement(rect, view, size, corner) {
    if (!rect || !(rect.width >= BTN_MIN_W) || !(rect.height >= BTN_MIN_H)) return null;
    const left = Math.max(rect.left, 0), right = Math.min(rect.right, view.w), top = Math.max(rect.top, 0), bottom = Math.min(rect.bottom, view.h);
    const ratio = Math.max(0, right - left) * Math.max(0, bottom - top) / (rect.width * rect.height);
    if (ratio < BTN_MIN_VISIBLE) return null;
    if (right - left < size.w + 2 * BTN_INSET || bottom - top < size.h + 2 * BTN_INSET) return null;
    return { x: Math.round(corner === 'right' ? right - BTN_INSET - size.w : left + BTN_INSET), y: Math.round(top + BTN_INSET), ratio: Math.round(ratio * 100) / 100 };
  }
  /** Hosts for which the user switched the button off ('Don't show on this site'): cleaned list, max 100. */
  const HIDDEN_HOSTS_MAX = 500;
  const cleanHiddenHosts = v => { const seen = new Set(); return (Array.isArray(v) ? v : []).filter(h => typeof h === 'string' && h.length > 0 && h.length <= 253 && /^[a-z0-9.\-:\[\]]+$/.test(h) && !seen.has(h) && seen.add(h)).slice(-HIDDEN_HOSTS_MAX); };
  /** The list with one more site (a host name, never a URL: no path, query or port is stored). 'www.' and any subdomain collapse to the registrable site; invalid input leaves the list as it is. The oldest entries go first when the list is full. */
  const addHiddenHost = (list, host) => { const site = siteOf(String(host || '').replace(/^www\./i, '')); const l = cleanHiddenHosts(list); if (!site || l.includes(site)) return l; return cleanHiddenHosts([...l, site]); };
  const isHiddenHost = (list, ...hosts) => { const l = cleanHiddenHosts(list); return hosts.some(h => { const x = String(h || '').toLowerCase(); return x && l.includes(x); }); };
  /** Summary of the videos the tab's frames reported: { videos, frames, downloadable, reasons }. */
  function summarize(state, items) {
    const els = Object.values((state && state.els) || {}).filter(e => e.live && e.tag === 'video' && !e.gone);
    const frames = new Set(els.map(e => (Number.isInteger(e.frame) ? e.frame : 0)));
    let downloadable = 0, streams = 0; const reasons = [];
    for (const e of els) {
      const r = resolveElement({ key: e.key, drm: e.drm === true, yt: onYouTube(state || {}), age: 1e9, blob: false }, items);
      if (r.streams && r.streams.length) streams++;
      if (r.options.length) downloadable++; else if (r.reason) reasons.push(r.reason);
    }
    return { videos: els.length, streams, frames: frames.size, downloadable, reasons: [...new Set(reasons)] };
  }

  scope.NeoSniff = { DUR_TOL, HIDDEN_HOSTS_MAX, addHiddenHost, TYPE_IDS, DEFAULT_TYPES, typeOfFile, typeOfItem, withDefaults, hostOf, isPaused, MIN_SIZE, IMAGE_MIN_SIZE, classify, inspect, ingest, upsert, resetTracking, listItems, withInfo, isMediaResponse, canonicalUrl, groupKey, segmentedRow, MAX_KEYS, fromDom, merge, safeName, suggestedName, pairAudioField, pairName, mimeFor, extensionFor, isHttp, cleanMeta, domReport, isYouTubeHost, isYouTubeVideoPage, fmtSize, fmtSizeShort, siteOf, fmtDuration, nameTitle, titleOf, describeItem, pickTarget, bestVideo, bestAudio, barPlacement, isPageLink, noteEvents, assignOwners, trim, elSig, efgInfo, isProtected, validKey, refererFor, ITEMS_MAX, OWN_AFTER, OWN_BEFORE, SETTLE_SLACK, thumbnail, stopPreview, previewActive, THUMB_MAX, parseManifest, isManifestUrl, isManifestType, streamKindOf, bestHeight, cleanHookSource, hookItem, hooksReport, resolveElement, streamBlock, isSaveableStream, bestStream, suggestedStreamName, streamAddress, STREAM_REASON_KEY, buttonPlacement, cleanHiddenHosts, isHiddenHost, summarize, isFacebookHost, facebookPermalink, isFacebookCdn, linkVerdict, spaNavigated, pruneAfterNavigation, facebookVideoId, matchByDuration, probeCandidates, DUR_TOL, PROBE_MAX, CHECK_MS, BTN_MIN_W, BTN_MIN_H, MANIFEST_MAX, absUrl };
  scope.NeoSniff.youtubePage = value => {
    if (typeof value !== 'string' || value.length > 4096 || /[\s%\x00-\x1f\x7f\\]/.test(value)) return '';
    const m = /^(https?):\/\/(youtube\.com|www\.youtube\.com|m\.youtube\.com|music\.youtube\.com|youtu\.be)(\/[^?#]*)?(\?[^#]*)?(#[^\r\n]*)?$/i.exec(value);
    if (!m) return '';
    const p = m[3] || ''; let id = '';
    if (m[2].toLowerCase() === 'youtu.be') id = p.slice(1);
    else if (p === '/watch') { const ids = (m[4] || '').slice(1).split('&').filter(x => x.startsWith('v=')); if (ids.length === 1) id = ids[0].slice(2); }
    else if (p.startsWith('/shorts/')) id = p.slice(8);
    return /^[A-Za-z0-9_-]{11}$/.test(id) ? 'https://www.youtube.com/watch?v=' + id : '';
  };
  /** 1.11.0: a real, finite playlist id: PL..., UU..., OLAK5uy_... (mixes RD..., the account lists LL and WL and anything else are refused). Same rule as the app and the host. */
  scope.NeoSniff.youtubePlaylistId = id => typeof id === 'string' && /^(?:PL[A-Za-z0-9_-]{16,64}|UU[A-Za-z0-9_-]{22}|OLAK5uy_[A-Za-z0-9_-]{30,40})$/.test(id);
  /** The canonical playlist page address of youtube.com/playlist?list=ID with exactly one valid list id; '' otherwise. */
  scope.NeoSniff.youtubePlaylist = value => {
    if (typeof value !== 'string' || value.length > 4096 || /[\s%\x00-\x1f\x7f\\]/.test(value)) return '';
    const m = /^https?:\/\/(?:youtube\.com|www\.youtube\.com|m\.youtube\.com|music\.youtube\.com)\/playlist(\?[^#]*)?(#[^\r\n]*)?$/i.exec(value);
    if (!m) return '';
    const lists = (m[1] || '').slice(1).split('&').filter(x => x.startsWith('list='));
    return lists.length === 1 && scope.NeoSniff.youtubePlaylistId(lists[0].slice(5)) ? 'https://www.youtube.com/playlist?list=' + lists[0].slice(5) : '';
  };
  /** A video page or a playlist page: what the YouTube handoff accepts. */
  scope.NeoSniff.youtubeLink = value => scope.NeoSniff.youtubePage(value) || scope.NeoSniff.youtubePlaylist(value);
  /* ---- 2.1.0, item 36: quick subtitle choice on YouTube videos. Pure helpers; the app builds the list, the extension only shows it and picks the language to start with. ---- */
  const SUBS_CODE = /^[A-Za-z0-9][A-Za-z0-9_.-]{0,23}$/;
  const subsPrimary = code => String(code).split(/[-_]/)[0].toLowerCase();
  /** The tracks of an answer from the app: at most 400, each with a plain language code and a clean name; anything else is dropped. */
  scope.NeoSniff.subtitleTracks = raw => {
    if (!Array.isArray(raw)) return [];
    const out = [];
    for (const t of raw.slice(0, 400)) {
      if (!t || typeof t !== 'object' || typeof t.code !== 'string' || !SUBS_CODE.test(t.code) || t.code.toLowerCase() === 'live_chat') continue;
      const name = (typeof t.name === 'string' ? t.name : '').replace(/[\u0000-\u001f\u007f]/g, '').trim().slice(0, 80) || t.code;
      out.push({ code: t.code, name, auto: t.auto === true, orig: t.orig === true });
    }
    return out;
  };
  const subsFind = (tracks, test) => { for (let i = 0; i < tracks.length; i++) if (test(tracks[i])) return i; return -1; };
  /** The track to start with: the one picked last time ("en" or "en|auto"), then the browser language (written tracks first), then English, then the first. -1 for an empty list. */
  scope.NeoSniff.defaultSubtitleIndex = (tracks, last, browserLanguage) => {
    if (!Array.isArray(tracks) || !tracks.length) return -1;
    if (typeof last === 'string' && last) {
      const parts = last.split('|'), auto = parts[1] === 'auto';
      const hit = subsFind(tracks, t => t.code.toLowerCase() === parts[0].toLowerCase() && !!t.auto === auto); if (hit >= 0) return hit;
    }
    const byLanguage = tag => {
      const primary = subsPrimary(tag);
      for (const wantAuto of [false, true]) {
        const exact = subsFind(tracks, t => !!t.auto === wantAuto && t.code.toLowerCase() === String(tag).toLowerCase()); if (exact >= 0) return exact;
        const plain = subsFind(tracks, t => !!t.auto === wantAuto && !t.orig && subsPrimary(t.code) === primary); if (plain >= 0) return plain;
        const any = subsFind(tracks, t => !!t.auto === wantAuto && subsPrimary(t.code) === primary); if (any >= 0) return any;
      }
      return -1;
    };
    if (typeof browserLanguage === 'string' && SUBS_CODE.test(browserLanguage.trim())) { const b = byLanguage(browserLanguage.trim()); if (b >= 0) return b; }
    const en = byLanguage('en'); return en >= 0 ? en : 0;
  };
  /** The choice that goes with the page-link handoff: { mode: 'with'|'only', lang, auto, fmt: 'srt'|'vtt' }, or null when any part is not valid (the handoff then goes without it). */
  scope.NeoSniff.subtitleChoice = raw => {
    if (!raw || typeof raw !== 'object' || Array.isArray(raw)) return null;
    const keys = Object.keys(raw); if (keys.some(k => !['mode', 'lang', 'auto', 'fmt'].includes(k))) return null;
    if (!['with', 'only'].includes(raw.mode) || typeof raw.lang !== 'string' || !SUBS_CODE.test(raw.lang) || !['srt', 'vtt'].includes(raw.fmt)) return null;
    if (raw.auto !== undefined && typeof raw.auto !== 'boolean') return null;
    return { mode: raw.mode, lang: raw.lang, auto: raw.auto === true, fmt: raw.fmt };
  };
  /** The last pick as it is kept in storage: "en" or "en|auto"; '' when not valid. */
  scope.NeoSniff.subtitleRemember = track => track && typeof track.code === 'string' && SUBS_CODE.test(track.code) ? track.code + (track.auto ? '|auto' : '') : '';
  /* ---- 2.0.0: refresh link. Pure helpers for finding the fresh address of an expired download on the page it came from. ---- */
  const REFRESH_URL_MAX = 8192, REFRESH_LOGIN = /(^|[\/._-])(log-?in|sign-?in|signin|sso|auth|authorize|users\/sign_in|account\/login)([\/._-]|$)/i;
  const refreshParts = value => {
    try {
      const u = new URL(String(value));
      if (!/^https?:$/.test(u.protocol) || !u.hostname || u.username || u.password) return null;
      let file = u.pathname.replace(/\/+$/, ''); file = file.slice(file.lastIndexOf('/') + 1);
      try { file = decodeURIComponent(file); } catch { /* keep the raw name */ }
      return { host: u.hostname.toLowerCase(), path: u.pathname, file: file.toLowerCase(), href: u.href };
    } catch { return null; }
  };
  /** The best candidate for the fresh address of `old`: the same file path with a new query wins, then the same file name (a file name needs an extension to count). '' when nothing fits. */
  scope.NeoSniff.refreshPick = (old, candidates, page) => {
    const o = refreshParts(old);
    if (!o || !Array.isArray(candidates)) return '';
    let best = '', bestScore = 0;
    const seen = new Set();
    for (const raw of candidates.slice(0, 600)) {
      if (typeof raw !== 'string' || raw.length > REFRESH_URL_MAX || seen.has(raw)) continue;
      seen.add(raw);
      const k = refreshParts(raw);
      if (!k || k.href === o.href || raw === old) continue;
      let score = 0;
      if (k.host === o.host && k.path === o.path) score = 100;
      else if (k.file.length >= 3 && k.file.includes('.') && k.file === o.file) score = k.host === o.host ? 85 : 80;
      if (score > bestScore) { best = raw; bestScore = score; }
    }
    return best;
  };
  /** True when the page the scan came from looks like a sign-in: a password box, or an address that moved to a login path the original page was not on. */
  scope.NeoSniff.refreshSignIn = (scan, page) => {
    if (!scan || typeof scan !== 'object') return false;
    if (scan.password === true) return true;
    const here = refreshParts(scan.href), start = refreshParts(page);
    return !!here && REFRESH_LOGIN.test(here.path) && !(start && REFRESH_LOGIN.test(start.path));
  };
  /** The marker the app adds to the page address when it opens it for a refresh: the one-time code, or ''. */
  scope.NeoSniff.refreshNonce = value => { const m = /#neodm-refresh=([0-9a-f]{16,32})$/.exec(String(value || '')); return m ? m[1] : ''; };
  /** A page address worth keeping with a download: http(s), no user name, no fragment, at most 2048 characters; '' otherwise. */
  scope.NeoSniff.pageAddress = value => { const p = refreshParts(value); if (!p) return ''; const text = String(value).split('#')[0]; return text.length <= 2048 ? text : ''; };
  if (typeof module !== 'undefined') module.exports = scope.NeoSniff;
})(globalThis);
