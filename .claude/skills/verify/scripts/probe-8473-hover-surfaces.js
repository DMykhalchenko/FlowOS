// SPDX-License-Identifier: Apache-2.0
// #8473 — hover / press of several surfaces after --key-press became --state-hover / --state-press. REAL CDP mouse, hover-capable browser (9224).
// Usage: node probe-8473-hover-surfaces.js <wsPort> <baseUrl> <email> <password> <W>x<H> <light|dark> <route> <selector>...
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics, setTheme } = require('./_cdp');
const [port, base, email, pass, vp, theme, route, ...selectors] = process.argv.slice(2);
const [W, H] = vp.split('x').map(Number);
(async () => {
  const { ws, send } = await connect(port);
  await setup(send);
  const readTheme = await setTheme(send, base, theme);
  await nav(send, base + '/me/feed'); await sleep(1500);
  await fillAndSubmitLogin(send, email, pass); await sleep(3500);
  await setDeviceMetrics(send, W, H, {});
  await nav(send, base + route); await sleep(2500);
  const t = JSON.parse(await readTheme());
  if (t.documentElement !== theme) { console.error('ERR theme'); process.exit(1); }
  console.log('hoverMedia', await evaluate(send, `matchMedia('(hover: hover)').matches`));
  for (const sel of selectors) {
    const pos = await evaluate(send, `(() => { const e = [...document.querySelectorAll(${JSON.stringify(sel)})].find(x => { const b = x.getBoundingClientRect(); return b.width > 0 && b.height > 0; }); if (!e) return ''; e.scrollIntoView({block:'center'}); const b = e.getBoundingClientRect(); return JSON.stringify({x:b.x+b.width/2,y:b.y+b.height/2}); })()`);
    if (!pos) { console.log(sel, '→ NO ELEMENT'); continue; }
    const { x, y } = JSON.parse(pos);
    const bg = () => evaluate(send, `(() => { const e = document.elementFromPoint(${x}, ${y}); const m = e && e.closest(${JSON.stringify(sel)}); return getComputedStyle(m || e).backgroundColor; })()`);
    await send('Input.dispatchMouseEvent', { type: 'mouseMoved', x: 1, y: 1 }); await sleep(250);
    const rest = await bg();
    await send('Input.dispatchMouseEvent', { type: 'mouseMoved', x, y }); await sleep(350);
    const hover = await bg();
    await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 }); await sleep(120);
    const press = await bg();
    await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
    console.log(`${sel} → rest ${rest} | hover ${hover} | press ${press}`);
    await nav(send, base + route); await sleep(1800);
  }
  ws.close(); process.exit(0);
})().catch(e => { console.error('ERR', e.message); process.exit(1); });
