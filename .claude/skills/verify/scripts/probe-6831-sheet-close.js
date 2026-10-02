// #6831 — component-canon §4d: every sheet closes by swipe-down and the dock's «Закрити» key and carries no ×.
// Drives REAL input (CDP mouse/touch events; a synthetic el.click() never reaches a Blazor Server handler) and
// reads back what each action did. Two surfaces, one per mechanism:
//   A. the calendar day panel (in-flow, shared swipe module + dock layer);
//   B. FlowTimeField's sheet (a FlowSheet drawn by the shell-root host).
// Every absence (sheet gone, × missing) is paired with a presence read in the same step (skill gate 3).
//
// Usage: node probe-6831-sheet-close.js <cdpPort> <baseUrl> <email> <password> <outDir> <W>x<H> <light|dark>
const fs = require('fs');
const path = require('path');
const { connect, setup, nav, sleep, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics, setTheme } = require('./_cdp');

const [port, base, email, pass, outDir, vp, theme] = process.argv.slice(2);
const [W, H] = vp.split('x').map(Number);
const tag = `${W}-${theme}`;
let failed = 0;
const check = (name, ok, detail) => { if (!ok) failed++; console.log(`${ok ? 'PASS' : 'FAIL'} ${name}${detail ? ` — ${detail}` : ''}`); };

(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { send } = await connect(port);
  await setup(send, { dom: true });
  await setDeviceMetrics(send, W, H);
  await setTheme(send, base, theme);
  const shot = async name => {
    const r = await send('Page.captureScreenshot', { format: 'png' });
    fs.writeFileSync(path.join(outDir, `6831-${tag}-${name}.png`), Buffer.from(r.data, 'base64'));
  };
  const read = expr => evaluate(send, `JSON.stringify((() => { ${expr} })())`).then(JSON.parse);
  const dock = () => read(`
    const k = document.querySelector('.dk-key--sheet-close');
    return { sheetKey: k ? k.textContent.trim() : null, navKeys: document.querySelectorAll('.dock .dk-key:not(.dk-key--sheet-close)').length };`);
  const swipeDown = async (x, y) => {
    await send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [{ x, y }] });
    for (let i = 1; i <= 8; i++) await send('Input.dispatchTouchEvent', { type: 'touchMove', touchPoints: [{ x, y: y + i * 20 }] });
    await send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
    await sleep(900);
  };

  await nav(send, `${base}/account/sign-in`, 2500);
  await fillAndSubmitLogin(send, email, pass);
  await sleep(2500);
  if (await clickSelector(send, '[data-cc-reject]')) await sleep(600);

  // ── A. calendar day panel ──
  await nav(send, `${base}/calendar`, 3500);
  const phone = W < 640;
  await clickSelector(send, '.fcal-cell--today');
  await sleep(900);
  let a = await read(`const p = document.querySelector('.fcal-panel'); return { panel: !!p, x: !!document.querySelector('.fcal-panel-close'), times: p ? p.querySelector('.fcal-panel-hdr').textContent.includes('×') : null };`);
  check('A: the day panel opens (presence)', a.panel, JSON.stringify(a));
  check('A: the panel has no × button and no × in its header', !a.x && a.times === false, JSON.stringify(a));
  let d = await dock();
  check('A: the dock carries the lit «Закрити» key in place of the nav keys', /Закрити|Close/.test(d.sheetKey || '') && d.navKeys === 0, JSON.stringify(d));
  await shot('calendar-panel');
  await clickSelector(send, '.dk-key--sheet-close');
  await sleep(800);
  a = await read(`return { panel: !!document.querySelector('.fcal-panel') };`);
  d = await dock();
  check('A: the dock key closes the panel and the nav keys return', !a.panel && d.sheetKey === null && d.navKeys === 3, JSON.stringify({ a, d }));
  if (phone) {
    // Opening focuses the fixed panel and can leave the page scrolled; bring the cell back before a real tap.
    await evaluate(send, `document.querySelector('.fcal-cell--today').scrollIntoView({ block: 'center' })`);
    await sleep(600);
    await clickSelector(send, '.fcal-cell--today');
    await sleep(1200);
    const opened = await read(`return { panel: !!document.querySelector('.fcal-panel'), cell: !!document.querySelector('.fcal-cell--today'), shell: document.querySelector('.fcal-shell').className };`);
    const r = await read(`const r = document.querySelector('.fcal-panel').getBoundingClientRect(); return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + 24) };`);
    await swipeDown(r.x, r.y);
    a = await read(`return { panel: !!document.querySelector('.fcal-panel') };`);
    check('A: swipe-down closes the panel', opened.panel && !a.panel, JSON.stringify({ opened, a }));
  }

  // ── B. FlowTimeField's sheet (settings → Сповіщення → quiet hours) ──
  const tapAt = async js => {
    const r = JSON.parse(await evaluate(send, js));
    if (!r) return false;
    for (const type of ['mousePressed', 'mouseReleased']) await send('Input.dispatchMouseEvent', { type, x: r.x, y: r.y, button: 'left', clickCount: 1 });
    return true;
  };
  const rectOf = el => `const r = ${el}.getBoundingClientRect(); return JSON.stringify({ x: Math.round(r.left + r.width / 2), y: Math.round(r.top + r.height / 2) });`;
  // The ring of tabs scrolls sideways on a phone, so open the tab by its key rather than hunting for it.
  await nav(send, `${base}/me/settings?active=notifications`, 3500);
  const hasTrigger = async () => {
    // Give the tab a moment to render before judging it: toggling a checkbox that was merely slow to appear
    // would switch quiet hours OFF and then correctly find no field.
    for (let i = 0; i < 10; i++) {
      await sleep(500);
      const r = await read(`return { trigger: !!document.querySelector('.ftf-trigger'), tab: document.body.innerText.includes('Увімкнути тихі години') };`);
      if (r.trigger || (r.tab && i >= 5)) return r;
    }
    return { trigger: false, tab: false };
  };
  let t = await hasTrigger();
  for (let attempt = 0; attempt < 2 && !t.trigger; attempt++) {
    await tapAt(`(() => { const row = [...document.querySelectorAll('*')].filter(e => e.textContent.includes('Увімкнути тихі години') && e.querySelector('input[type=checkbox]')).pop(); if (!row) return 'null'; const cb = row.querySelector('input[type=checkbox]'); cb.scrollIntoView({ block: 'center' }); ${rectOf('cb')} })()`);
    t = await hasTrigger();
  }
  check('B: a FlowTimeField is on the page (presence)', t.trigger, JSON.stringify(t));
  if (t.trigger) {
    await evaluate(send, `document.querySelector('.ftf-trigger').scrollIntoView({ block: 'center' })`); await sleep(400); await clickSelector(send, '.ftf-trigger');
    await sleep(1200);
    const s = await read(`const p = document.querySelector('.fsh-sheet'); const dockR = document.querySelector('.dock').getBoundingClientRect();
      const r = p ? p.getBoundingClientRect() : null;
      return { sheet: !!p, role: p && p.getAttribute('role'), cells: document.querySelectorAll('.ftf-cell').length,
               x: !!document.querySelector('.ftf-sheet-close'), btnClose: p ? [...p.querySelectorAll('button')].some(b => /×|close/i.test(b.textContent + b.className + (b.getAttribute('aria-label')||''))) : null,
               aboveDock: !!document.elementFromPoint(dockR.left + dockR.width / 2, dockR.top + dockR.height / 2).closest('.dock'),
               host: !!p && !!p.closest('.ftf') === false };`);
    check('B: the time sheet opens as a dialog drawn outside its field (presence)', s.sheet && s.role === 'dialog' && s.cells === 24 && s.host, JSON.stringify(s));
    check('B: no × / close button in the sheet', !s.x && s.btnClose === false, JSON.stringify(s));
    check('B: the dock stays above the sheet and reachable', s.aboveDock === true, JSON.stringify(s));
    d = await dock();
    check('B: the dock shows «Закрити»', /Закрити|Close/.test(d.sheetKey || ''), JSON.stringify(d));
    await shot('time-sheet');
    await clickSelector(send, '.dk-key--sheet-close');
    await sleep(800);
    let after = await read(`return { sheet: !!document.querySelector('.fsh-sheet'), trigger: !!document.querySelector('.ftf-trigger') };`);
    d = await dock();
    check('B: the dock key closes it and restores the nav keys', !after.sheet && after.trigger && d.navKeys === 3, JSON.stringify({ after, d }));
    await evaluate(send, `document.querySelector('.ftf-trigger').scrollIntoView({ block: 'center' })`); await sleep(400); await clickSelector(send, '.ftf-trigger'); await sleep(900);
    await send('Input.dispatchKeyEvent', { type: 'keyDown', key: 'Escape', code: 'Escape', windowsVirtualKeyCode: 27 });
    await send('Input.dispatchKeyEvent', { type: 'keyUp', key: 'Escape', code: 'Escape', windowsVirtualKeyCode: 27 });
    await sleep(800);
    after = await read(`return { sheet: !!document.querySelector('.fsh-sheet') };`);
    check('B: Escape closes it', !after.sheet, JSON.stringify(after));
    if (phone) {
      await evaluate(send, `document.querySelector('.ftf-trigger').scrollIntoView({ block: 'center' })`); await sleep(400); await clickSelector(send, '.ftf-trigger'); await sleep(900);
      const r = await read(`const r = document.querySelector('.fsh-sheet').getBoundingClientRect(); return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + 14) };`);
      await swipeDown(r.x, r.y);
      after = await read(`return { sheet: !!document.querySelector('.fsh-sheet') };`);
      check('B: swipe-down closes it', !after.sheet, JSON.stringify(after));
    } else {
      await evaluate(send, `document.querySelector('.ftf-trigger').scrollIntoView({ block: 'center' })`); await sleep(400); await clickSelector(send, '.ftf-trigger'); await sleep(900);
      for (const type of ['mousePressed', 'mouseReleased'])
        await send('Input.dispatchMouseEvent', { type, x: 8, y: 8, button: 'left', clickCount: 1 });
      await sleep(800);
      after = await read(`return { sheet: !!document.querySelector('.fsh-sheet') };`);
      check('B: a backdrop click closes it (from 640px)', !after.sheet, JSON.stringify(after));
    }
  }
  console.log(failed === 0 ? 'ALL PASS' : `${failed} FAILED`);
  process.exit(failed === 0 ? 0 : 1);
})().catch(e => { console.error(e); process.exit(2); });
