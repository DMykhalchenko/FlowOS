// probe-5232-crmclientdetail-phone.js — one-off shooter for FlowOS#5232: opens the CrmClientDetail
// sheet for an UNLINKED (walk-in) client that has a phone number, at 390px/1440px, light/dark, to show
// the phone renders as a tel: link even with no LinkedActorId / no verification. Not a routine script
// (see SKILL.md's cdpshot.js/shot-all.js for those); kept as evidence for this task's PR.
const fs = require('fs');
const path = require('path');
const { connect, setup, setTheme, nav, sleep, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp');

const PORT = Number(process.argv[2] || 9222);
const BASE = process.argv[3] || 'http://host.containers.internal:5000';
const OUT = process.argv[4] || '.tmp';
const EMAIL = 's7.host@demo.flowos.ua';
const PASS = 'Demo!S7#2026';
// The exact walk-in client created live for this task's verification (no LinkedActorId, a phone on
// file). Matching by name text rather than id — this probe has no DB access of its own.
const CLIENT_NAME = 'Ходьок Клієнт5232';

// clickByText(send, text) — same real CDP mouse-event technique as _cdp.js's clickSelector, but
// located by exact trimmed text content (buttons in this app don't always carry a stable class).
async function clickByText(send, text) {
  const v = await evaluate(send, `(() => {
    const el = [...document.querySelectorAll('button, a')].find(e => e.textContent.trim() === ${JSON.stringify(text)} && e.offsetParent !== null);
    if (!el) return '';
    const b = el.getBoundingClientRect();
    return JSON.stringify({ x: b.left + b.width / 2, y: b.top + b.height / 2 });
  })()`);
  if (!v) return false;
  const { x, y } = JSON.parse(v);
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
  return true;
}

async function openClientDetail(send) {
  await nav(send, `${BASE}/me/feed`, 3000);
  const loginResult = await fillAndSubmitLogin(send, EMAIL, PASS);
  if (loginResult === 'ok') await sleep(2500);

  // Dismiss the cookie-consent banner if present — a real CDP mouse event at its centre (same
  // technique clickSelector uses), located by TEXT since the button carries no stable selector here.
  await clickByText(send, 'Прийняти всі');
  await sleep(300);

  // Switch the feed ring to the «Клієнти» cell. Two clicks: the "Люди" group tab, then "Клієнти".
  await evaluate(send, `(() => {
    const groupTab = [...document.querySelectorAll('[role="tab"]')].find(b => b.textContent.trim() === 'Люди');
    if (groupTab) groupTab.click();
  })()`);
  await sleep(800);
  await evaluate(send, `(() => {
    const clientsTab = [...document.querySelectorAll('[role="tab"], button')].find(b => b.textContent.trim() === 'Клієнти');
    if (clientsTab) clientsTab.click();
  })()`);
  await sleep(1000);

  // Click the target client's card (real CDP mouse event, trusted, so Blazor's @onclick fires).
  const found = await evaluate(send, `(() => {
    const el = [...document.querySelectorAll('.fc-card')].find(c => c.textContent.includes(${JSON.stringify(CLIENT_NAME)}));
    return !!el;
  })()`);
  if (!found) throw new Error(`client card "${CLIENT_NAME}" not found in the «Клієнти» feed — was it created?`);
  await evaluate(send, `(() => {
    [...document.querySelectorAll('.fc-card')].find(c => c.textContent.includes(${JSON.stringify(CLIENT_NAME)})).click();
  })()`);
  await sleep(1200);

  const hasTelLink = await evaluate(send, `!!document.querySelector('a[href^="tel:"]')`);
  return hasTelLink;
}

async function shoot(send, w, h, theme, outPath) {
  const setThemeAndGetEffective = await setTheme(send, BASE, theme);
  // setTheme() only arms the cookie/localStorage for the NEXT navigation — this page is already loaded
  // and won't re-run theme.js's IIFE on its own. Flip the CURRENT page live via the same API the
  // account-menu theme toggle itself calls, so the already-open detail sheet actually repaints.
  await evaluate(send, `window.flowosTheme && window.flowosTheme.set(${JSON.stringify(theme)})`);
  await sleep(200);
  await setDeviceMetrics(send, w, h, { deviceScaleFactor: 2 });
  await sleep(400);
  // Bring the phone link into view regardless of viewport size — a resize can leave the KONTAKT
  // section scrolled off-screen, and re-dismiss the cookie banner in case a resize re-triggered it.
  await evaluate(send, `document.querySelector('a[href^="tel:"]')?.scrollIntoView({block: 'center'})`);
  await sleep(150);
  await clickByText(send, 'Прийняти всі');
  await sleep(150);
  const effective = JSON.parse(await setThemeAndGetEffective());
  const shot = await send('Page.captureScreenshot', { format: 'png', captureBeyondViewport: true });
  fs.writeFileSync(outPath, Buffer.from(shot.data, 'base64'));
  return effective;
}

(async () => {
  const { send } = await connect(PORT);
  await setup(send);

  const hasTelLink = await openClientDetail(send);
  console.log(`tel: link present on first load: ${hasTelLink}`);
  if (!hasTelLink) throw new Error('a[href^="tel:"] not found — the fix is not rendering as expected');

  fs.mkdirSync(OUT, { recursive: true });
  for (const [w, h, label] of [[390, 844, '390'], [1440, 900, '1440']]) {
    for (const theme of ['light', 'dark']) {
      const outPath = path.join(OUT, `crmclientdetail-phone-${label}-${theme}.png`);
      const effective = await shoot(send, w, h, theme, outPath);
      console.log(`${label}/${theme} -> ${outPath} (documentElement theme: ${effective.documentElement})`);
    }
  }
  console.log('done');
})().catch(e => { console.error(e); process.exit(1); });
