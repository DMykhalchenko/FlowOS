// SPDX-License-Identifier: Apache-2.0
// chrome-up.js — the pinned headless-Chrome container, started, health-checked and restarted by one command, #10121.
//
//   node .claude/skills/verify/scripts/chrome-up.js [--force]
//
// The container dies in ways that print nothing: a tall full-page capture returned a white PNG with no error,
// Page.captureScreenshot answered -32000, the port refused connections while a long build ran, and after a few
// dozen navigations the next one came back blank (six times in one day, 2026-11-11). Each cure was
// `podman rm -f` and a new container. This does that, but only when a probe says it must:
//   1. the CDP port answers, 2. a page can be opened and evaluates 1+1, 3. a screenshot of it decodes and is
//   not blank. Any failure (or --force) removes the container and starts a new one, then probes again.
// Exit 0 only when the final probe passed. The container is the one of references/browser-containers.md.
const { execFileSync } = require('child_process');
const C = require('./_cdp');

const NAME = 'flowos-cdp';
const force = process.argv.includes('--force');
const sh = (cmd, args) => { try { return execFileSync(cmd, args, { encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'] }); } catch (e) { return null; } };

async function probe() {
  try {
    const v = await C.httpGet(9222, '/json/version');
    if (!v) return 'the CDP port does not answer';
    sh('curl', ['-s', '-X', 'PUT', 'http://127.0.0.1:9222/json/new?about:blank']);
    const { ws, send } = await C.connect(9222);
    await C.enableDomains(send);
    const two = await C.evaluate(send, '1 + 1');
    if (two !== 2) { ws.close(); return `evaluate(1+1) returned ${two}`; }
    await C.evaluate(send, `document.body.style.background = '#c33'; document.body.innerHTML = '<h1 style="font:40px sans-serif">probe</h1>'`);
    const shot = await send('Page.captureScreenshot', { format: 'png' });
    ws.close();
    if (!shot || !shot.data) return 'Page.captureScreenshot returned no data';
    if (!C.looksDrawn(shot.data)) return 'a screenshot of a page that draws a red field and text came back blank';
    return null;
  } catch (e) { return String(e.message).slice(0, 160); }
}

(async () => {
  let why = force ? '--force' : await probe();
  if (!why) { console.log('chrome-up: the container is healthy (CDP answers, evaluates, and draws a non-blank screenshot)'); process.exit(0); }
  console.log(`chrome-up: restarting the container — ${why}`);
  sh('podman', ['rm', '-f', NAME]);
  const started = sh('podman', ['run', '-d', '--rm', '--name', NAME, '-p', '127.0.0.1:9222:9222', '--add-host=host.containers.internal:host-gateway', 'docker.io/chromedp/headless-shell']);
  if (started === null) { console.error('chrome-up: podman run failed — is podman up and the image pulled?'); process.exit(1); }
  for (let i = 0; i < 20; i++) { await C.sleep(750); if (!(why = await probe())) break; }
  if (why) { console.error(`chrome-up: still not healthy after a restart — ${why}`); process.exit(1); }
  console.log('chrome-up: restarted, and healthy');
})();
