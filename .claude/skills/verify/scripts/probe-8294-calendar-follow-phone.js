// SPDX-License-Identifier: Apache-2.0
// #8294 / 22m — the PHONE half of «Роль · Стежу» (board RoleFilterFollow, CalendarMonthFollow), Release.Calendar.PhoneBoards ON: the FAB opens the fan, «Роль» opens its card, «Стежу» is the last value;
// REAL mouse clicks on the page's own controls. Same two-direction control as the desktop probe: nothing followed before the value is chosen, dashed dots and the «стежу» legend word after, gone after «Скинути».
// Usage: node probe-8294-calendar-follow-phone.js <wsPort> <baseUrl> <email> <password> <outDir> [theme=light]
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, isDisciplinesGateActive, passDisciplinesGate, setDeviceMetrics, setTheme } = require('./_cdp');
const [port, base, email, pass, outDir, theme = 'light'] = process.argv.slice(2);

(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(Number(port));
  await setup(send, { dom: true });
  const shot = async (n) => { const r = await send('Page.captureScreenshot', { format: 'png' }); fs.writeFileSync(`${outDir}/${n}-390x844-${theme}.png`, Buffer.from(r.data, 'base64')); console.log('captured', `${n}-390x844-${theme}`); };
  const clickText = async (sel, re) => {
    const v = await evaluate(send, `(() => { const el = [...document.querySelectorAll(${JSON.stringify(sel)})].filter(e => e.getClientRects().length > 0 && ${re}.test(e.textContent || e.getAttribute('aria-label') || ''))[0]; if (!el) return ''; const b = el.getBoundingClientRect(); return JSON.stringify({ x: b.left + b.width / 2, y: b.top + b.height / 2 }); })()`);
    if (!v) return false;
    const { x, y } = JSON.parse(v);
    await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
    await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
    return true;
  };
  const state = () => evaluate(send, `JSON.stringify({
    phone: !!document.querySelector('.fcal-shell--phone'),
    followedDots: document.querySelectorAll('.fcal-dot--following').length,
    dots: [...document.querySelectorAll('.fcal-dots')].reduce((n, e) => n + e.children.length, 0),
    legend: [...document.querySelectorAll('.fcal-roles-item')].map(e => e.textContent.trim()),
    rows: document.querySelectorAll('.cr, .cdr').length,
    chips: [...document.querySelectorAll('.csm')].map(e => e.textContent.trim()),
    values: [...document.querySelectorAll('.ff-card [role=checkbox], .ff-card button, .ff-phone [role=checkbox]')].map(e => e.textContent.trim()).filter(Boolean).slice(0, 12),
  })`);

  await nav(send, base + '/me/feed'); await sleep(1500);
  await fillAndSubmitLogin(send, email, pass); await sleep(3000);
  if (await isDisciplinesGateActive(send)) await passDisciplinesGate(send);
  await evaluate(send, `localStorage.setItem('flowos-consent', JSON.stringify({essential:true,analytics:true,marketing:true,decided:true,v:2}))`);
  await setDeviceMetrics(send, 390, 844, { mobile: true });
  await setTheme(send, base, theme);
  await nav(send, base + '/calendar'); await sleep(4000);

  console.log('BEFORE ', await state()); await shot('default');
  console.log('fab     ', await clickText('.ff-fab', '/./')); await sleep(900); await shot('fan');
  // the fan's round button is the target; its WORD is a sibling label inside the same item
  const roleBtn = await evaluate(send, `(() => { const it = [...document.querySelectorAll('.ff-fan-item')].find(i => /Роль/.test(i.textContent)); const b = it && it.querySelector('.ff-cat'); if (!b) return ''; const r = b.getBoundingClientRect(); return JSON.stringify({ x: r.left + r.width / 2, y: r.top + r.height / 2 }); })()`);
  if (roleBtn) { const { x, y } = JSON.parse(roleBtn); await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 }); await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 }); }
  console.log('Роль    ', !!roleBtn); await sleep(900); console.log('CARD   ', await state()); await shot('role-card');
  console.log('Стежу   ', await clickText('.ff-card [role=checkbox], .ff-card button, .ff-phone [role=checkbox]', '/Стежу/')); await sleep(900);
  await shot('role-card-chosen');
  // close the card / fan, then read the month
  await evaluate(send, `document.querySelector('.ff-scrim')?.click()`); await sleep(3500);
  console.log('AFTER  ', await state()); await shot('following-on');
  // select a day that carries followed classes (the 24th) to see the row of a followed class
  console.log('day 24  ', await clickText('.fcal-cell', '/^\\s*24/')); await sleep(1500);
  console.log('ROWS   ', await state()); await shot('following-day');
  console.log('ROWTEXT', await evaluate(send, `JSON.stringify([...document.querySelectorAll('.cr, .cdr')].slice(0, 3).map(e => e.innerText.replace(/\\s+/g, ' ')))`));
  // reset
  console.log('fab     ', await clickText('.ff-fab', '/./')); await sleep(800);
  console.log('reset   ', await clickText('.ff-reset, button', '/Скинути/')); await sleep(3500);
  console.log('RESET  ', await state()); await shot('after-reset');
  ws.close(); process.exit(0);
})().catch(e => { console.error('ERR', e.message); process.exit(1); });
