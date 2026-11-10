// SPDX-License-Identifier: Apache-2.0
// «Меню» opened by a REAL click on the dock's («.dk-key--menu») or the rail's («.frl-key--menu») key, then a shot. Optional CLOSE=scrim|key|esc closes it again by that gesture and reports whether the sheet is gone.
// Usage: node probe-menu-open.js <wsPort> <baseUrl> <email> <password> <route> <outDir> <W>x<H> [--theme=light|dark]
const H = require('./_harness');
H.run(async () => {
  const a = H.args(['port', 'base', 'email', 'pass', 'route', 'outDir', 'vp']);
  const s = await H.open({ ...a, mobile: a.W < 768 });
  await s.goto(a.route);
  const key = a.W >= 1024 ? '.frl-key--menu' : '.dk-key--menu';
  s.check(`a real click reached ${key}`, await s.click(key));
  await s.sleep(1200);
  s.check('the menu sheet opened', await s.eval(`!!document.querySelector('.ls-sheet')`));
  console.log('box   :', await s.eval(`(() => { const e = document.querySelector('.ls-sheet'); if (!e) return 'none'; const r = e.getBoundingClientRect(); return JSON.stringify({x: Math.round(r.x), y: Math.round(r.y), w: Math.round(r.width), h: Math.round(r.height)}); })()`));
  await s.shot('menu-open');
  const close = process.env.CLOSE;
  // The scrim is position:fixed, so click() (offsetParent filter) cannot find it: a raw click beside the panel instead.
  if (close === 'scrim') for (const t of ['mousePressed', 'mouseReleased']) await s.send('Input.dispatchMouseEvent', { type: t, x: a.W - 100, y: Math.round(a.H / 2), button: 'left', clickCount: 1 });
  if (close === 'key') await s.click(key);
  if (close === 'esc') await s.send('Input.dispatchKeyEvent', { type: 'keyDown', key: 'Escape', code: 'Escape', windowsVirtualKeyCode: 27 });
  if (close) { await s.sleep(900); s.check(`the sheet closed via ${close}`, !(await s.eval(`!!document.querySelector('.ls-sheet')`))); }
  s.close();
});
