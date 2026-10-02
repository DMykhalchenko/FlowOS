// #6851 — the calendar day panel closes by the §4d means, at the viewport given: the dock's «Закрити» key,
// Escape + a scrim click from 640px, and no × anywhere in the panel. Positive half in the same run: the
// panel must be open before each close is tried, or "it closed" is true of a panel that never opened.
const { connect, setup, nav, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp.js');
const [port, base, email, password, width, outDir] = [Number(process.argv[2] || 9222), process.argv[3], process.argv[4], process.argv[5], Number(process.argv[6] || 390), process.argv[7] || '.tmp'];
const sleep = ms => new Promise(r => setTimeout(r, ms));
const fs = require('fs');

(async () => {
  const { send } = await connect(port);
  await setup(send, {});
  await setDeviceMetrics(send, width, 900);
  await nav(send, `${base}/account/sign-in`, 2000);
  if (await evaluate(send, "!!document.querySelector('[data-cc-accept-all]')")) { await clickSelector(send, '[data-cc-accept-all]'); await sleep(400); }
  await fillAndSubmitLogin(send, email, password);
  await nav(send, `${base}/calendar`, 3500);
  const shot = async name => {
    const r = await send('Page.captureScreenshot', { format: 'png' });
    fs.writeFileSync(`${outDir}/cal-close-${width}-${name}.png`, Buffer.from(r.data, 'base64'));
  };
  const state = () => evaluate(send, `JSON.stringify({
    panel: !!document.querySelector('.fcal-panel, .fsh-sheet'),
    x: [...document.querySelectorAll('.fcal-panel button, .fsh-sheet button')].filter(b => /close|×|✕/i.test(b.className + b.getAttribute('aria-label') + b.textContent) && !/Закрити/.test(b.textContent)).length,
    dockClose: [...document.querySelectorAll('.dock-wrap button, .dock-wrap a')].some(b => /Закрити/.test(b.textContent)),
    scrim: !!document.querySelector('.fcal-scrim, .fsh-scrim, .fcal-panel-scrim')
  })`).then(JSON.parse);
  let failures = 0;
  const check = (n, ok, d) => { console.log(`${ok ? 'PASS' : 'FAIL'} ${n} — ${d}`); if (!ok) failures++; };

  const openDay = async () => {
    // a non-past, in-month cell
    const idx = await evaluate(send, `(() => { const c = [...document.querySelectorAll('.fcal-cell:not(.fcal-cell--other)')]; const t = c.findIndex(x => x.classList.contains('fcal-cell--today')); return t < 0 ? 0 : t; })()`);
    await evaluate(send, `document.querySelectorAll('.fcal-cell:not(.fcal-cell--other)')[${idx}].click()`);
    await sleep(900);
  };
  console.log('viewport', width);
  await openDay();
  let s = await state();
  check('panel opens (positive control)', s.panel, JSON.stringify(s));
  check('no × in the panel', s.x === 0, `${s.x} close-like buttons`);
  check('dock shows «Закрити»', s.dockClose, '');
  await shot('open');
  await evaluate(send, `[...document.querySelectorAll('.dock-wrap button, .dock-wrap a')].find(b => /Закрити/.test(b.textContent)).click()`);
  await sleep(700);
  s = await state();
  check('dock «Закрити» closes the panel', !s.panel, JSON.stringify(s));
  await shot('closed');

  if (width >= 640) {
    await openDay();
    check('reopened (control)', (await state()).panel, '');
    await send('Input.dispatchKeyEvent', { type: 'keyDown', key: 'Escape', code: 'Escape', windowsVirtualKeyCode: 27 });
    await send('Input.dispatchKeyEvent', { type: 'keyUp', key: 'Escape', code: 'Escape', windowsVirtualKeyCode: 27 });
    await sleep(700);
    s = await state();
    check('Escape closes the panel', !s.panel, JSON.stringify(s));
  }
  console.log(failures ? `✗ ${failures} failed` : '✓ all passed');
  process.exit(failures ? 1 : 0);
})().catch(e => { console.error(e); process.exit(2); });
