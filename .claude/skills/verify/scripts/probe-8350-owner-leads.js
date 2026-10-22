// SPDX-License-Identifier: Apache-2.0
// #8350 — the detail of a class whose HOST leads it herself (board EventOwnerLeads), behind Release.Calendar.FollowerDetail. REAL clicks on the page's own controls.
// Carries its own control: a second class of the SAME host and studio, where she holds no Leads relation, must show the old body (.ev-hero, the signup list) and no .eol — so
// "the owner view is there" cannot pass for a page that ignores the relation. With `add`, «+ Додати» is clicked for real: the view must give way to the add step and come back on «Назад».
// Usage: node probe-8350-owner-leads.js <wsPort> <baseUrl> <email> <password> <leadsSlotId> <controlSlotId> <outDir> [WxH=390x844] [theme=light] [add]
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, isDisciplinesGateActive, passDisciplinesGate, setDeviceMetrics, setTheme } = require('./_cdp');
const [port, base, email, pass, leadsSlot, controlSlot, outDir, size = '390x844', theme = 'light', action = ''] = process.argv.slice(2);
const [W, H] = size.split('x').map(Number);

(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(Number(port));
  await setup(send, { dom: true });
  await send('Network.enable'); await send('Network.setExtraHTTPHeaders', { headers: { 'Accept-Language': 'uk-UA,uk;q=0.9' } });
  const shot = async (n) => { const r = await send('Page.captureScreenshot', { format: 'png' }); fs.writeFileSync(`${outDir}/${n}-${size}-${theme}.png`, Buffer.from(r.data, 'base64')); console.log('captured', n); };
  const state = () => evaluate(send, `JSON.stringify({
    path: location.pathname,
    ownerView: !!document.querySelector('.eol'),
    oldBody: !!document.querySelector('.ev-hero'),
    oldList: document.querySelectorAll('.ev-signup-row').length,
    eyebrow: (document.querySelector('.eol-eyebrow') || {}).textContent || null,
    title: (document.querySelector('.eol-title') || {}).textContent || null,
    when: (document.querySelector('.eol-when') || {}).textContent || null,
    strip: [...document.querySelectorAll('.eol-cell')].map(e => e.textContent.replace(/\\s+/g, ' ').trim()),
    labels: [...document.querySelectorAll('.eol-label')].map(e => e.textContent.replace(/\\s+/g, ' ').trim()),
    rows: [...document.querySelectorAll('.eol-row')].map(e => e.textContent.replace(/\\s+/g, ' ').trim()),
    more: (document.querySelector('.eol-more') || {}).textContent || null,
    add: !!document.querySelector('.eol-add'),
    dock: [...document.querySelectorAll('.dock button, .dk-act')].map(e => e.textContent.trim()).filter(Boolean),
  })`);
  const click = async (sel) => {
    const v = await evaluate(send, `(() => { const el = document.querySelector(${JSON.stringify(sel)}); if (!el) return ''; el.scrollIntoView({block:'center'}); const b = el.getBoundingClientRect(); return JSON.stringify({x: b.x + b.width/2, y: b.y + b.height/2}); })()`);
    if (!v) return false;
    const { x, y } = JSON.parse(v);
    await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
    await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
    return true;
  };

  await nav(send, base + '/me/feed'); await sleep(1500);
  console.log('login', await fillAndSubmitLogin(send, email, pass)); await sleep(3000);
  if (await isDisciplinesGateActive(send)) await passDisciplinesGate(send);
  await evaluate(send, `localStorage.setItem('flowos-consent', JSON.stringify({essential:true,analytics:true,marketing:true,decided:true,v:2}))`);
  await setDeviceMetrics(send, W, H, { mobile: W < 700 });
  await setTheme(send, base, theme);

  await nav(send, `${base}/me/event/${controlSlot}`); await sleep(4500);
  console.log('CONTROL (no Leads relation)', await state());

  await nav(send, `${base}/me/event/${leadsSlot}`); await sleep(4500);
  console.log('DETAIL', await state()); await shot('owner-leads');

  if (action === 'add') {
    console.log('add clicked', await click('.eol-add')); await sleep(2500);
    console.log('AFTER ADD', await state()); await shot('after-add');
    console.log('back clicked', await click('.dk-act')); await sleep(2500);
    console.log('AFTER BACK', await state());
  }
  ws.close(); process.exit(0);
})().catch(e => { console.error('ERR', e.message); process.exit(1); });
