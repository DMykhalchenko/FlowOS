// SPDX-License-Identifier: Apache-2.0
// The desktop detail panel of a feed cell: opens the first row (`.ct-row` of «Учні», `.fc-open` of a card cell) with a REAL click and shoots, reporting the panel's computed surface.
// Usage: node probe-detail-panel.js <wsPort> <baseUrl> <email> <password> <route> <outFile> <W>x<H> [--theme=light|dark]
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics, clickSelector, setTheme } = require('./_cdp');

const [port, base, email, pass, route, outFile, vp, themeArg] = process.argv.slice(2);
const [W, H] = vp.split('x').map(Number);
const theme = themeArg && themeArg.startsWith('--theme=') ? themeArg.slice(8) : null;

async function main() {
  const { ws, send } = await connect(port);
  await setup(send);
  if (theme) await setTheme(send, base, theme);
  await nav(send, base + '/me/feed');
  await sleep(1500);
  await fillAndSubmitLogin(send, email, pass);
  await sleep(3500);
  await setDeviceMetrics(send, W, H, { mobile: W < 768 });
  await nav(send, base + route);
  await sleep(2500);
  console.log('row   :', await clickSelector(send, '.ct-row, .fc-open'));
  await sleep(1500);
  console.log('panel :', await evaluate(send, `(() => { const e = document.querySelector('.fmd-detail'); if (!e) return 'none'; const s = getComputedStyle(e), r = e.getBoundingClientRect(); return JSON.stringify({bg: s.backgroundColor, border: s.borderTopColor, radius: s.borderTopLeftRadius, blur: s.backdropFilter, x: Math.round(r.x), right: Math.round(innerWidth - r.right)}); })()`));
  const shot = await send('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(outFile, Buffer.from(shot.data, 'base64'));
  ws.close();
  process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
