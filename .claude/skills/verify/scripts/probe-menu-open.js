// SPDX-License-Identifier: Apache-2.0
// «Меню» opened by a REAL click on the dock's («.dk-key--menu») or the rail's («.frl-key--menu») key, then a shot. Optional CLOSE=scrim|key|esc closes it again by that gesture and reports whether the sheet is gone.
// Usage: node probe-menu-open.js <wsPort> <baseUrl> <email> <password> <route> <outFile> <W>x<H> [--theme=light|dark]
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
  const key = W >= 1024 ? '.frl-key--menu' : '.dk-key--menu';
  await clickSelector(send, key);
  await sleep(1200);
  console.log('open  :', await evaluate(send, `!!document.querySelector('.ls-sheet')`));
  const box = await evaluate(send, `(() => { const e = document.querySelector('.ls-sheet'); if (!e) return 'none'; const r = e.getBoundingClientRect(); return JSON.stringify({x: Math.round(r.x), y: Math.round(r.y), w: Math.round(r.width), h: Math.round(r.height)}); })()`);
  console.log('box   :', box);
  const shot = await send('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(outFile, Buffer.from(shot.data, 'base64'));
  const close = process.env.CLOSE;
  // The scrim is position:fixed, so clickSelector (which keeps only elements with an offsetParent) cannot find it: a raw click beside the panel instead.
  if (close === 'scrim') for (const t of ['mousePressed', 'mouseReleased']) await send('Input.dispatchMouseEvent', { type: t, x: W - 100, y: Math.round(H / 2), button: 'left', clickCount: 1 });
  if (close === 'key') await clickSelector(send, key);
  if (close === 'esc') await send('Input.dispatchKeyEvent', { type: 'keyDown', key: 'Escape', code: 'Escape', windowsVirtualKeyCode: 27 });
  if (close) { await sleep(900); console.log('closed:', !(await evaluate(send, `!!document.querySelector('.ls-sheet')`)), 'via', close); }
  ws.close();
  process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
