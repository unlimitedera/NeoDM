// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
'use strict';
// Safety guard shared by every real-browser smoke test. The unpacked extension carries the real extension ID, so the registered native
// messaging host would let it reach the user's running NeoDM. Call this right after attaching to the service worker and BEFORE any page is
// opened or any click is made: it proves the attached worker is the extension under test and cuts native messaging off inside it.
// `evalInWorker` is `expression => value` evaluated in the worker. Throws (abort the test) on anything unexpected.
async function guardWorker(evalInWorker, extensionId) {
  const href = await evalInWorker('location.href');
  if (href !== `chrome-extension://${extensionId}/background.js`) throw new Error(`SAFETY: attached worker is ${href}, not the extension under test (${extensionId}); stopping before any click`);
  await evalInWorker(`globalThis.__nativeBlocked = []; chrome.runtime.connectNative = name => { __nativeBlocked.push(String(name)); throw new Error('native messaging blocked by the test'); }; chrome.runtime.sendNativeMessage = () => { __nativeBlocked.push('sendNativeMessage'); throw new Error('native messaging blocked by the test'); }; 1`);
  const ok = await evalInWorker(`(() => { try { chrome.runtime.connectNative('x'); return false; } catch (e) { return /blocked by the test/.test(e.message); } })()`);
  if (!ok) throw new Error('SAFETY: native messaging is not blocked in the worker, stopping before any click');
  await evalInWorker('__nativeBlocked.length = 0; 1');
  return true;
}
// Finds the service worker of the loaded extension (never another extension's background.js).
async function findOurWorker(call, extensionId, sleep, tries = 50) {
  for (let i = 0; i < tries; i++) {
    const t = (await call('Target.getTargets')).targetInfos.find(x => x.type === 'service_worker' && x.url === `chrome-extension://${extensionId}/background.js`);
    if (t) return t;
    await sleep(200);
  }
  return null;
}
module.exports = { guardWorker, findOurWorker };
