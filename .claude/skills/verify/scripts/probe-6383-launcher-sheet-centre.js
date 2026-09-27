// #6383 — the launcher sheet («Меню») on wide screens (≥880px) opened off-centre (shifted right,
// left edge at the viewport centre) after navigating between pages with the dock, and jerked instead
// of animating cleanly. docs/ui/pages/workspace/spec.md → The launcher sheet: the wide-form window is
// centred over the dock, 16px above it. Reads back computed geometry rather than trusting a
// screenshot (skill gate 4): a screenshot proves the window exists, never that it is centred.
//
// Usage: node probe-6383-launcher-sheet-centre.js <cdpPort> <baseUrl> <email> <password> <outDir>
const fs = require('fs');
const path = require('path');
const { connect, setup, nav, sleep, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics, setTheme } = require('./_cdp');

const [port, base, email, pass, outDir] = process.argv.slice(2);
const results = [];

function check(name, ok, detail) {
  results.push({ name, ok, detail });
  console.log(`${ok ? 'PASS' : 'FAIL'} ${name}${detail ? ` — ${detail}` : ''}`);
}

(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(port);
  await setup(send, { dom: true });

  const shot = async name => {
    const r = await send('Page.captureScreenshot', { format: 'png' });
    const file = path.join(outDir, `6383-${name}.png`);
    fs.writeFileSync(file, Buffer.from(r.data, 'base64'));
    return file;
  };

  // Geometry of the wide-form sheet: is it centred (left edge equidistant from the viewport edges,
  // within 1px rounding), what CSS actually drives that (transform vs the new margin-auto centring),
  // and is any animation still in flight.
  const geometry = () => evaluate(send, `JSON.stringify((() => {
    const sheet = document.querySelector('.ls-sheet');
    if (!sheet) return { present: false };
    const r = sheet.getBoundingClientRect();
    const cs = getComputedStyle(sheet);
    const vw = window.innerWidth;
    const leftGap = r.left;
    const rightGap = vw - r.right;
    return {
      present: true,
      vw, rectLeft: r.left, rectRight: r.right, rectWidth: r.width,
      leftGap, rightGap, gapDelta: Math.abs(leftGap - rightGap),
      transform: cs.transform, left: cs.left, right: cs.right, marginLeft: cs.marginLeft, marginRight: cs.marginRight,
      opacity: cs.opacity,
      animationName: cs.animationName, animationPlayState: cs.animationPlayState,
    };
  })())`).then(JSON.parse);

  const openMenu = async () => { await clickSelector(send, '.dk-key--menu'); };
  const closeIfOpen = async () => {
    const g = await geometry();
    if (g.present) { await clickSelector(send, '.dk-key--menu'); await sleep(500); }
  };
  const navKey = hrefFragment => evaluate(send,
    `(() => { const a = [...document.querySelectorAll('a.dk-key')].find(a => (a.getAttribute('href')||'').includes('${hrefFragment}')); if (!a) return false; a.click(); return true; })()`);

  async function runForTheme(theme) {
    await setDeviceMetrics(send, 1440, 900);
    await setTheme(send, base, theme);
    await nav(send, `${base}/account/sign-in`, 4000);
    await sleep(1000);
    await fillAndSubmitLogin(send, email, pass);
    await sleep(2500);
    if (await clickSelector(send, '[data-cc-reject]')) await sleep(600);
    await nav(send, `${base}/calendar`, 3000);

    // 1) FIRST OPEN — sample mid-animation (~60ms in) and settled (~350ms), both must be centred.
    await openMenu();
    await sleep(60);
    const firstMid = await geometry();
    await sleep(350);
    const firstSettled = await geometry();
    check(`[${theme}] first open, mid-animation, is centred`, firstMid.present && firstMid.gapDelta <= 1.5, JSON.stringify(firstMid));
    check(`[${theme}] first open, settled, is centred`, firstSettled.present && firstSettled.gapDelta <= 1.5, JSON.stringify(firstSettled));
    await shot(`${theme}-first-open`);
    await closeIfOpen();

    // 2) Navigate between pages with the dock (Календар → Профіль), the exact repro steps.
    await navKey('calendar');
    await sleep(1200);
    await navKey('profile');
    await sleep(1200);

    // 3) REOPEN after navigation — this is the reported regression: sample mid-animation and settled.
    await openMenu();
    await sleep(60);
    const reMid = await geometry();
    await sleep(350);
    const reSettled = await geometry();
    check(`[${theme}] reopen after dock nav, mid-animation, is centred`, reMid.present && reMid.gapDelta <= 1.5, JSON.stringify(reMid));
    check(`[${theme}] reopen after dock nav, settled, is centred`, reSettled.present && reSettled.gapDelta <= 1.5, JSON.stringify(reSettled));
    check(`[${theme}] reopen: centring is NOT carried by transform`, reSettled.present && (reSettled.transform === 'none' || !/translate/.test(reSettled.transform)), reSettled.transform);
    await shot(`${theme}-reopen-after-nav`);
    await closeIfOpen();

    // 4) prefers-reduced-motion: no animation, still centred immediately.
    await send('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-reduced-motion', value: 'reduce' }] });
    await openMenu();
    await sleep(30);
    const reduced = await geometry();
    check(`[${theme}] reduced-motion open is centred with no animation`, reduced.present && reduced.gapDelta <= 1.5 && reduced.animationName === 'none', JSON.stringify(reduced));
    await shot(`${theme}-reduced-motion`);
    await closeIfOpen();
    await send('Emulation.setEmulatedMedia', { features: [] });
  }

  await runForTheme('light');
  await runForTheme('dark');

  // 390px sanity — narrow form is untouched, still a bottom sheet, not part of the regression.
  await setDeviceMetrics(send, 390, 844);
  await setTheme(send, base, 'light');
  await nav(send, `${base}/calendar`, 3000);
  await openMenu();
  await sleep(400);
  const narrow = await evaluate(send, `JSON.stringify((() => {
    const s = document.querySelector('.ls-sheet');
    if (!s) return { present: false };
    const cs = getComputedStyle(s);
    return { present: true, left: cs.left, right: cs.right, bottom: cs.bottom };
  })())`).then(JSON.parse);
  check('390px narrow form unaffected (flush bottom sheet)', narrow.present && narrow.left === '0px' && narrow.right === '0px', JSON.stringify(narrow));
  await shot('narrow-sheet');

  ws.close();
  const failed = results.filter(r => !r.ok).length;
  console.log(`\n${results.length - failed}/${results.length} passed`);
  process.exit(failed ? 2 : 0);
})().catch(e => { console.error('ERR', e.message, e.stack); process.exit(1); });
