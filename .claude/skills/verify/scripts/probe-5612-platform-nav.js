// probe-5612-platform-nav.js — one-off verification for #5612: platform-admin routes in the
// account menu. Logs in as the dev-seeded platform admin (dev-owner@flowos.local, granted via
// Platform:Admins in appsettings.Development.json), opens FlowAccountMenu at 390px and 1440px in
// BOTH themes, screenshots the panel showing the four platform rows, then does a REAL click on one
// of them and confirms the app actually navigated there (not just that the link exists).
const fs = require('fs');
const { connect, setup, nav, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics, setTheme, sleep } = require('./_cdp');

const port = process.argv[2] || '9222';
const base = process.argv[3] || 'http://host.containers.internal:5000';
const email = process.argv[4] || 'dev-owner@flowos.local';
const pass = process.argv[5] || 'DevOwner!2026';
const outDir = process.argv[6] || '.tmp';

async function shootAt(send, w, h, label) {
  // .fam-catch is `position: fixed`, which makes offsetParent null in Chromium — clickSelector's
  // generic offsetParent!==null visibility filter can never match it. The trigger button itself
  // toggles the panel, so close through that instead (still a real CDP click on a real element).
  const isOpen = await evaluate(send, `!!document.querySelector('.fam-panel')`);
  if (isOpen) {
    await clickSelector(send, '.fam-trigger');
    await sleep(300);
  }
  await setDeviceMetrics(send, w, h, { mobile: w < 700 });
  await sleep(600);
  const opened = await clickSelector(send, '.fam-trigger');
  console.log(`[${label} ${w}x${h}] trigger click result:`, opened);
  await sleep(700);
  const panelPresent = await evaluate(send, `!!document.querySelector('.fam-panel')`);
  console.log(`[${label} ${w}x${h}] panel present after click:`, panelPresent);
  const links = await evaluate(send, `JSON.stringify([...document.querySelectorAll('.fam-panel a.fam-item')].map(a => a.getAttribute('href')))`);
  const shot = await send('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(`${outDir}/live-5612-${label}-${w}x${h}.png`, Buffer.from(shot.data, 'base64'));
  console.log(`[${label} ${w}x${h}] links in panel:`, links);
  return JSON.parse(links);
}

(async () => {
  const { send } = await connect(port);
  await setup(send, { dom: false });
  await nav(send, `${base}/me/feed`);
  const loginResult = await fillAndSubmitLogin(send, email, pass);
  console.log('login:', loginResult);
  await sleep(1500);

  const expected = ['/platform/legal', '/platform/privacy-requests', '/platform/subscriptions', '/platform/conversion-leads'];

  for (const theme of ['light', 'dark']) {
    const effective = await setTheme(send, base, theme);
    await nav(send, `${base}/me/feed`);
    const seen = await effective();
    console.log(`theme=${theme} effective:`, seen);

    const mobileLinks = await shootAt(send, 390, 844, theme);
    const desktopLinks = await shootAt(send, 1440, 900, theme);

    for (const href of expected) {
      if (!mobileLinks.includes(href)) throw new Error(`[${theme}] 390px panel missing ${href}`);
      if (!desktopLinks.includes(href)) throw new Error(`[${theme}] 1440px panel missing ${href}`);
    }
    console.log(`PASS [${theme}]: all four platform links present in the panel at both widths`);
  }

  // Real click, not just presence — DoD wants an actual action taken.
  const before = await evaluate(send, `location.pathname`);
  const clicked = await clickSelector(send, 'a.fam-item[href="/platform/legal"]');
  if (!clicked) throw new Error('could not click the Legal documents row');
  await sleep(1500);
  const after = await evaluate(send, `location.pathname`);
  console.log(`navigation: ${before} -> ${after}`);
  if (after !== '/platform/legal') throw new Error(`clicking the row did not navigate to /platform/legal (landed on ${after})`);

  const pageHeading = await evaluate(send, `document.querySelector('h1')?.textContent || 'NO H1'`);
  console.log('landed page heading:', pageHeading);

  console.log('PASS: clicking the new row is a real, working navigation');
})().catch(e => { console.error('FAIL:', e.message); process.exit(1); });
