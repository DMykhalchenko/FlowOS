// Live-verify #5992 — PasskeyPrompt findability emphasis. cdpshot.js alone photographs CookieConsent
// (z-index 40) burying PasskeyPrompt (z-index 38) on a fresh session, per component-canon §15 — that
// is documented, correct behaviour, not this task's subject. This probe accepts consent first (a real
// CDP click, matching the collision the canon already names), waits for the reveal, then screenshots
// so the banner itself — the thing #5992 actually changed — is what's captured.
//
// Theme must be set BEFORE the first navigation (cdpshot.js's proven order) — the cookie/localStorage
// write does not retroactively repaint an already-rendered document, so calling setTheme() after nav()
// silently no-ops and the shot just inherits whatever theme the CDP profile already had (caught live:
// the first version of this script did exactly that and every "-light" shot came out dark).
const { connect, setup, nav, setTheme, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp.js');
const fs = require('fs');

const port = Number(process.argv[2] || 9222);
const base = process.argv[3] || 'http://host.containers.internal:5000';
const email = process.argv[4] || 'dev-owner@flowos.local';
const pass = process.argv[5] || 'DevOwner!2026';
const outDir = process.argv[6] || '.tmp';
const [W, H] = (process.argv[7] || '390x844').split('x').map(Number);
const theme = process.argv[8] || 'light';

(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(port);
  await setup(send, {});
  await setDeviceMetrics(send, W, H);

  const readTheme = await setTheme(send, base, theme);

  await nav(send, base + '/me/feed', 2500);
  await fillAndSubmitLogin(send, email, pass);
  await new Promise(r => setTimeout(r, 800));

  const accepted = await clickSelector(send, '[data-cc-accept-all]');
  console.log(accepted ? 'clicked consent accept' : '(no consent banner found — already decided?)');
  await new Promise(r => setTimeout(r, 600));

  const t = JSON.parse(await readTheme());
  if (t.documentElement !== theme) {
    console.error(`ERR theme not applied: asked ${theme}, documentElement=${t.documentElement} — refusing to shoot a mislabelled screenshot`);
    process.exit(1);
  }
  console.log(`theme ok: ${theme}`);

  const present = await evaluate(send, `!!document.querySelector('section.pp')`);
  console.log(`PasskeyPrompt present: ${present}`);

  const shot = await send('Page.captureScreenshot', { format: 'png', captureBeyondViewport: true });
  const out = `${outDir}/live-passkey-${W}x${H}-${theme}.png`;
  fs.writeFileSync(out, Buffer.from(shot.data, 'base64'));
  console.log(`captured ${out}`);
  ws.close();
  process.exit(0);
})().catch(e => { console.error('FAILED', e); process.exit(1); });
