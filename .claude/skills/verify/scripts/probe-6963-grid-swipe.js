// SPDX-License-Identifier: Apache-2.0
// #6963 — with the phone day-panel sheet up, a REAL touch swipe-down on the grid closes it; a sideways one pages the month.
// Usage: node probe-6963-grid-swipe.js 9222 <base> <email> <pass>
const { connect, setup, nav, fillAndSubmitLogin, isDisciplinesGateActive, passDisciplinesGate, sleep, evaluate, clickSelector, setDeviceMetrics } = require('./_cdp.js');
const [port, base, email, pass] = process.argv.slice(2);
const state = `JSON.stringify({ period: document.querySelector('.fcal-period')?.textContent,
  sheetUp: !!document.querySelector('.fcal-shell--has-panel:not(.fcal-shell--panel-default) .fcal-panel') })`;
(async () => {
  const { ws, send } = await connect(Number(port));
  await setup(send);
  await setDeviceMetrics(send, 390, 844);
  await nav(send, base + '/me/feed'); await sleep(1500);
  await fillAndSubmitLogin(send, email, pass); await sleep(3000);
  if (await isDisciplinesGateActive(send)) await passDisciplinesGate(send);
  await nav(send, base + '/calendar'); await sleep(3500);
  const swipe = async (x0, y0, x1, y1) => {
    await send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [{ x: x0, y: y0 }] });
    for (let i = 1; i <= 8; i++) {
      await send('Input.dispatchTouchEvent', { type: 'touchMove', touchPoints: [{ x: x0 + (x1 - x0) * i / 8, y: y0 + (y1 - y0) * i / 8 }] });
      await sleep(16);
    }
    await send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
    await sleep(1200);
  };
  const openDay = async () => { await clickSelector(send, '.fcal-cell:not(.fcal-cell--skel)', 13); await sleep(1500); };
  await openDay();
  console.log('1 sheet open     ', await evaluate(send, state));
  await swipe(200, 300, 200, 420);
  console.log('2 after swipe-DOWN on grid (expect sheetUp:false, same period)', await evaluate(send, state));
  await openDay();
  console.log('3 sheet re-open  ', await evaluate(send, state));
  await swipe(320, 400, 120, 400);
  console.log('4 after swipe-LEFT on grid (expect next period)', await evaluate(send, state));
  ws.close();
})().catch(e => { console.error('PROBE ERROR', e); process.exit(1); });
