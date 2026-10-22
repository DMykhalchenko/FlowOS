// SPDX-License-Identifier: Apache-2.0
// #8350 — the detail of a class the person only FOLLOWS (board EventFollower), behind Release.Calendar.FollowerDetail. REAL clicks on the page's own controls.
// Carries its own control: the same class opened with the flag OFF must show the old body (.ev-hero, the fill dots) and no .efv, and with it ON the follower view and none of
// those — so "the follower view is there" cannot pass for a page that never looked at the flag. With `unfollow`, the link is clicked for real and the page must leave the sheet.
// Usage: node probe-8350-follower-detail.js <wsPort> <baseUrl> <email> <password> <slotId> <outDir> [WxH=390x844] [theme=light] [unfollow|book]
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, isDisciplinesGateActive, passDisciplinesGate, setDeviceMetrics, setTheme } = require('./_cdp');
const [port, base, email, pass, slotId, outDir, size = '390x844', theme = 'light', action = ''] = process.argv.slice(2);
const [W, H] = size.split('x').map(Number);

(async () => {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(Number(port));
  await setup(send, { dom: true });
  // the interface is Ukrainian: without this the headless browser asks for English and the English resource fallback is what gets photographed
  await send('Network.enable'); await send('Network.setExtraHTTPHeaders', { headers: { 'Accept-Language': 'uk-UA,uk;q=0.9' } });
  const shot = async (n) => { const r = await send('Page.captureScreenshot', { format: 'png' }); fs.writeFileSync(`${outDir}/${n}-${size}-${theme}.png`, Buffer.from(r.data, 'base64')); console.log('captured', `${n}-${size}-${theme}`); };
  const state = () => evaluate(send, `JSON.stringify({
    path: location.pathname,
    followerView: !!document.querySelector('.efv'),
    oldBody: !!document.querySelector('.ev-hero'),
    fillDots: document.querySelectorAll('.ffd-dot').length,
    eyebrow: (document.querySelector('.efv-eyebrow') || {}).textContent || null,
    title: (document.querySelector('.efv-title') || {}).textContent || null,
    labels: [...document.querySelectorAll('.efv-label')].map(e => e.textContent.trim()),
    values: [...document.querySelectorAll('.efv-value, .efv-row-tx, .efv-when')].map(e => e.textContent.trim()),
    note: (document.querySelector('.efv-note') || {}).textContent || null,
    unfollow: (document.querySelector('.efv-unfollow') || {}).textContent || null,
    dock: [...document.querySelectorAll('.dock button, .dk-act')].map(e => e.textContent.trim()).filter(Boolean),
  })`);

  await nav(send, base + '/me/feed'); await sleep(1500);
  console.log('login', await fillAndSubmitLogin(send, email, pass)); await sleep(3000);
  if (await isDisciplinesGateActive(send)) await passDisciplinesGate(send);
  await evaluate(send, `localStorage.setItem('flowos-consent', JSON.stringify({essential:true,analytics:true,marketing:true,decided:true,v:2}))`);
  await setDeviceMetrics(send, W, H, { mobile: W < 700 });
  await setTheme(send, base, theme);

  await nav(send, `${base}/me/event/${slotId}`); await sleep(4500);
  console.log('DETAIL', await state()); await shot('detail');

  // «Записатися» on the dock, for real: the booking is made, so the sheet must stop being the follower view — the stored relation is written by the outbox AFTER the click and
  // still says «only a follow» for a moment (found live in review of #8362).
  if (action === 'book') {
    const v = await evaluate(send, `(() => { const el = [...document.querySelectorAll('.dk-act')].find(e => /book|записатися/i.test(e.textContent)); if (!el) return ''; const b = el.getBoundingClientRect(); return JSON.stringify({x:b.left+b.width/2,y:b.top+b.height/2}); })()`);
    console.log('book key found', !!v);
    if (v) {
      const { x, y } = JSON.parse(v);
      await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
      await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
      await sleep(4500);
      console.log('AFTER BOOK', await state()); await shot('after-book');
    }
  }

  if (action === 'unfollow') {
    const v = await evaluate(send, `(() => { const el = document.querySelector('.efv-unfollow'); if (!el) return ''; el.scrollIntoView({block:'center'}); const b = el.getBoundingClientRect(); return JSON.stringify({x:b.left+b.width/2,y:b.top+b.height/2}); })()`);
    console.log('unfollow link found', !!v);
    if (v) {
      const { x, y } = JSON.parse(v);
      await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
      await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
      await sleep(3500);
      console.log('AFTER UNFOLLOW', await state());
    }
  }
  ws.close(); process.exit(0);
})().catch(e => { console.error('ERR', e.message); process.exit(1); });
