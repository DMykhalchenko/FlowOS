#!/usr/bin/env node
// #5390 — shoot SlotDetail/BookingDetail/MembershipDetail with the reason input actually revealed
// (the "askingReason" state), at 390px, both themes. A shot of the closed sheet proves nothing about
// this bug: the input only exists after the dock's cancel/suspend key is pressed once.
//
// Two demo accounts, queried from the dev DB rather than guessed: s8.host has future slots AND future
// confirmed bookings (Скасувати needs a class that has not started yet); s9.host has the only ACTIVE
// membership in the local seed (Призупинити needs Active, not date-gated).
//
// Usage: node probe-5390-reason-input.js <cdpPort> <baseUrl> <outDir>

const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics, setTheme, clickSelector } = require('./_cdp');

const [, , port = '9222', base = 'http://host.containers.internal:5000', outDir = '.tmp'] = process.argv;
const HOST_S8 = { email: 's8.host@demo.flowos.ua', password: 'Demo!S8#2026' };
const HOST_S9 = { email: 's9.host@demo.flowos.ua', password: 'Demo!S9#2026' };

// clickSelector only matches by CSS selector; the dock key is identified by its LABEL text, not a
// stable class, so this finds the .dk-act whose <span> text matches and clicks its centre with a real
// CDP mouse event (a synthetic el.click() is ignored by these Blazor Server handlers).
async function clickDockKeyByLabel(send, label) {
  const found = await evaluate(send, `(() => {
    const keys = [...document.querySelectorAll('.dk-act')];
    const el = keys.find(k => k.textContent.trim().includes(${JSON.stringify(label)}));
    if (!el) return '';
    const b = el.getBoundingClientRect();
    return JSON.stringify({ x: b.left + b.width / 2, y: b.top + b.height / 2 });
  })()`);
  if (!found) throw new Error(`dock key not found: "${label}"`);
  const { x, y } = JSON.parse(found);
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
}

// The detail sheet is FlowMasterDetail's own internally-scrolling pane (position: fixed,
// overflow-y: auto) — its overflow is NOT part of the outer document's scrollHeight, so
// captureBeyondViewport:true silently cannot see content that overflows the sheet's own box (measured
// live: the reason input sat just past the fold, under the fixed dock, in a captureBeyondViewport
// shot, and only appeared once scrolled into view within the sheet itself). Scroll the input into the
// sheet's own viewport first, then capture the plain (non-beyond-viewport) frame.
async function shoot(send, selector, name, theme) {
  await evaluate(send, `document.querySelector(${JSON.stringify(selector)})?.scrollIntoView({ block: 'center' })`);
  await sleep(400);
  const shot = await send('Page.captureScreenshot', { format: 'png', captureBeyondViewport: false });
  const out = `${outDir}/live-5390-${name}-${theme}.png`;
  fs.writeFileSync(out, Buffer.from(shot.data, 'base64'));
  console.log('captured', out);
}

async function hasClickableCard(send) {
  return await evaluate(send, `!!document.querySelector('.fc-card--clickable')`);
}

async function loginAs(send, account, theme) {
  await send('Network.clearBrowserCookies');
  await nav(send, base + '/me/feed');
  await sleep(1500);
  const loginResult = await fillAndSubmitLogin(send, account.email, account.password);
  if (loginResult === 'already-signed-in') throw new Error(`expected a sign-in door for ${account.email}, got none`);
  await sleep(2500);
  return await setTheme(send, base, theme);
}

async function run(theme) {
  const { ws, send } = await connect(port);
  await setup(send);
  await setDeviceMetrics(send, 390, 844, { mobile: true });

  // 1) SlotDetail — reached via the "Заняття" feed group (?group=slots), NOT /calendar (that opens
  //    EventDetail instead — found live: /calendar's dock only offered Назад/Редагувати, no
  //    Скасувати, for the exact same slot). «Скасувати» reveals the reason input.
  try {
    const readTheme = await loginAs(send, HOST_S8, theme);
    await nav(send, base + '/me/feed?group=slots');
    await sleep(2000);
    await readTheme();
    if (!(await hasClickableCard(send))) throw new Error('no slot row in ?group=slots');
    await clickSelector(send, '.fc-card--clickable', 0);
    await sleep(1200);
    await clickDockKeyByLabel(send, 'Скасувати');
    await sleep(600);
    await shoot(send, '.sld-input', 'slotdetail', theme);
  } catch (e) {
    console.warn(`WARNING: SlotDetail shot skipped — ${e.message}`);
  }

  // 2) BookingDetail — one of s8's future bookings, «Скасувати» reveals the reason input.
  try {
    await loginAs(send, HOST_S8, theme);
    await nav(send, base + '/me/feed?group=bookings');
    await sleep(2000);
    if (!(await hasClickableCard(send))) throw new Error('no booking row in ?group=bookings');
    await clickSelector(send, '.fc-card--clickable', 0);
    await sleep(1000);
    await clickDockKeyByLabel(send, 'Скасувати');
    await sleep(600);
    await shoot(send, '.bkd-input', 'bookingdetail', theme);
  } catch (e) {
    console.warn(`WARNING: BookingDetail shot skipped — ${e.message}`);
  }

  // 3) MembershipDetail — s9's active membership, «Призупинити» reveals the reason input.
  try {
    await loginAs(send, HOST_S9, theme);
    await nav(send, base + '/me/feed?group=memberships');
    await sleep(3000);
    if (!(await hasClickableCard(send))) throw new Error('no membership row in ?group=memberships');
    await clickSelector(send, '.fc-card--clickable', 0);
    await sleep(1000);
    await clickDockKeyByLabel(send, 'Призупинити');
    await sleep(600);
    await shoot(send, '.mbd-input', 'membershipdetail', theme);
  } catch (e) {
    console.warn(`WARNING: MembershipDetail shot skipped — ${e.message}`);
  }

  ws.close();
}

async function main() {
  fs.mkdirSync(outDir, { recursive: true });
  await run('light');
  await run('dark');
}

main().catch(e => { console.error('ERR', e.message); process.exit(1); });
