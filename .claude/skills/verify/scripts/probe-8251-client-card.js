// SPDX-License-Identifier: Apache-2.0
// #8251 — the host's client card without «Ще» (boards StudentCardNoAccount, StudentCardEdit), driven by REAL clicks on the page's own controls:
// dock «Назад · Записати» → «Змінити» (the link by the name) → the edit step with its dock «Скасувати · Зберегти» and the last row «Деактивувати картку» →
// the confirmation step (FlowConfirmStep) → «Назад» returns to the edit step → deactivate for real → «Активувати картку» restores. Each step prints what it measured,
// and the starting state is measured too, so a step cannot pass for a page that never moved.
// Usage: node probe-8251-client-card.js <wsPort> <baseUrl> <email> <password> <clientName> <outDir> [WxH=390x844] [theme=light]
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, isDisciplinesGateActive, passDisciplinesGate, setDeviceMetrics, setTheme } = require('./_cdp');
const [port, base, email, pass, clientName, outDir, size = '390x844', theme = 'light'] = process.argv.slice(2);
const [W, H] = size.split('x').map(Number);

(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(Number(port));
  await setup(send, { dom: true });
  const shot = async (n) => { const r = await send('Page.captureScreenshot', { format: 'png' }); fs.writeFileSync(`${outDir}/${n}-${size}-${theme}.png`, Buffer.from(r.data, 'base64')); console.log('captured', `${n}-${size}-${theme}`); };
  const click = async (js) => {
    const v = await evaluate(send, `(() => { const el = (${js}); if (!el) return ''; el.scrollIntoView({block:'center'}); const b = el.getBoundingClientRect(); return JSON.stringify({x:b.left+b.width/2,y:b.top+b.height/2}); })()`);
    if (!v) return false;
    const { x, y } = JSON.parse(v);
    await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
    await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
    await sleep(1500);
    return true;
  };
  const byText = (sel, t) => `[...document.querySelectorAll(${JSON.stringify(sel)})].find(e => e.textContent.trim().includes(${JSON.stringify(t)}) && e.offsetParent !== null)`;
  const state = () => evaluate(send, `JSON.stringify({
    dock: [...document.querySelectorAll('.dock button, .dk-act')].map(e => e.textContent.trim()).filter(Boolean),
    plate: [...document.querySelectorAll('.cc-plate .cc-ak')].map(e => e.textContent.trim()),
    editLink: !!document.querySelector('.cc-edit-link'),
    editStep: !!document.querySelector('.cd-edit'),
    rowDanger: (document.querySelector('.cd-row-danger') || {}).innerText || null,
    rowRestore: (document.querySelector('.cd-row-restore') || {}).innerText || null,
    confirmStep: !!document.querySelector('.fcs'),
    status: (document.querySelector('.cc-badge[role=status]') || {}).textContent || null,
    more: [...document.querySelectorAll('button')].some(e => e.offsetParent !== null && e.textContent.trim() === 'Ще'),
  })`);

  await nav(send, base + '/me/feed'); await sleep(1500);
  console.log('login', await fillAndSubmitLogin(send, email, pass)); await sleep(3000);
  if (await isDisciplinesGateActive(send)) await passDisciplinesGate(send);
  await evaluate(send, `localStorage.setItem('flowos-consent', JSON.stringify({essential:true,analytics:true,marketing:true,decided:true,v:2}))`);
  await setDeviceMetrics(send, W, H, { mobile: W < 700 });
  await setTheme(send, base, theme);

  await nav(send, base + '/admin/crm'); await sleep(3500);
  // the passkey offer is a banner over the sheet in a fresh dev session — dismissed by a real click, so the shots show the sheet
  await click(byText('button', 'Не зараз'));
  console.log('opened the row', await click(byText('.ct-row', clientName)));
  await sleep(1500);
  console.log('1 CARD', await state()); await shot('1-card');

  console.log('2 click «Змінити»', await click(`document.querySelector('.cc-edit-link')`));
  await evaluate(send, `document.querySelector('.cd-edit').scrollIntoView({block:'center'})`); await sleep(500);
  console.log('2 EDIT STEP', await state()); await shot('2-edit');

  console.log('3 click «Деактивувати картку» row', await click(`document.querySelector('.cd-row-danger')`));
  console.log('3 CONFIRM STEP', await state()); await shot('3-confirm');

  console.log('4 click dock «Назад»', await click(byText('.dock button, .dk-act', 'Назад')));
  console.log('4 BACK IN EDIT', await state());

  console.log('5 again the row, then the destructive dock key', await click(`document.querySelector('.cd-row-danger')`));
  console.log('5 destructive key', await click(byText('.dock button, .dk-act', 'Деактивувати')));
  await sleep(1500);
  console.log('5 AFTER DEACTIVATE', await state()); await shot('5-inactive');

  console.log('6 «Змінити» → «Активувати картку»', await click(`document.querySelector('.cc-edit-link')`), await click(`document.querySelector('.cd-row-restore')`));
  console.log('6 AFTER RESTORE', await state());

  ws.close(); process.exit(0);
})().catch(e => { console.error('ERR', e.message); process.exit(1); });
