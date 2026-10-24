// SPDX-License-Identifier: Apache-2.0
// #8473 — the class row's hover and press are the --state-* plane. Moves a REAL CDP mouse over the first clickable `.cr`, reads its background before / on hover / pressed, and shoots the row.
// Usage: node probe-8473-class-row-hover.js <wsPort> <baseUrl> <email> <password> <outDir> <W>x<H> <light|dark> [route]   (needs the hover container, 9224 — references/browser-containers.md)
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics, setTheme, assertPointerMedia } = require('./_cdp');

const [port, base, email, pass, outDir, vp, theme, route = '/me/feed'] = process.argv.slice(2);
const [W, H] = vp.split('x').map(Number);

async function main() {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(port);
  await setup(send);
  const readTheme = await setTheme(send, base, theme);
  await nav(send, base + '/me/feed');
  await sleep(1500);
  await fillAndSubmitLogin(send, email, pass);
  await sleep(3500);
  await setDeviceMetrics(send, W, H, {});
  await nav(send, base + route);
  await sleep(2500);
  const t = JSON.parse(await readTheme());
  if (t.documentElement !== theme) { console.error(`ERR theme ${t.documentElement} != ${theme}`); process.exit(1); }
  console.log('hoverMedia', await evaluate(send, `matchMedia('(hover: hover)').matches`));
  const total = await evaluate(send, `document.querySelectorAll('.cr').length`);
  const click = await evaluate(send, `(() => { const r = document.querySelector('.cr--clickable'); if (!r) return ''; r.scrollIntoView({block:'center'}); const b = r.getBoundingClientRect(); return JSON.stringify({x: b.x + b.width/2, y: b.y + b.height/2, label: r.getAttribute('aria-label')}); })()`);
  console.log('rows', total, 'clickable', click ? 'yes' : 'NONE');
  if (!click) { ws.close(); process.exit(2); }
  const { x, y } = JSON.parse(click);
  const bg = () => evaluate(send, `(() => { const r = document.querySelector('.cr--clickable'); const s = getComputedStyle(r); return JSON.stringify({bg: s.backgroundColor, radius: s.borderTopLeftRadius}); })()`);
  await send('Input.dispatchMouseEvent', { type: 'mouseMoved', x: 1, y: 1 });
  await sleep(300);
  console.log('rest ', await bg());
  await send('Input.dispatchMouseEvent', { type: 'mouseMoved', x, y });
  await sleep(400);
  console.log('hover', await bg());
  const shot = await send('Page.captureScreenshot', { format: 'png' });
  const out = `${outDir}/cr-hover-${theme}-${vp}.png`;
  fs.writeFileSync(out, Buffer.from(shot.data, 'base64'));
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
  await sleep(150);
  console.log('press', await bg());
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
  console.log('captured', out);
  ws.close();
  process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
