// probe-5733-no-membership-chip.js — one-off shooter for FlowOS#5733: opens the CrmClientDetail sheet
// for a client with NO usable membership, at 390px/1440px, light/dark, to show the stats-strip chip
// now reads "—" instead of restating "Без членства" a second time under the Абонемент section's own
// empty state. Not a routine script (see SKILL.md's cdpshot.js/shot-all.js for those); kept as
// evidence for this task's PR.
const fs = require('fs');
const path = require('path');
const { connect, setup, setTheme, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp');

const PORT = Number(process.argv[2] || 9222);
const BASE = process.argv[3] || 'http://host.containers.internal:5000';
const OUT = process.argv[4] || '.tmp';
const EMAIL = 's9.host@demo.flowos.ua';
const PASS = 'Demo!S9#2026';
// The seeded drop-in student for this scenario (DemoMembershipConsumptionScenario) — no membership
// rows at all. Matching by name text — this probe has no DB access of its own.
const CLIENT_NAME = 's9.student.dropin';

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

  await clickByText(send, 'Прийняти всі');
  await sleep(300);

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

  const found = await evaluate(send, `(() => {
    const el = [...document.querySelectorAll('.fc-card')].find(c => c.textContent.includes(${JSON.stringify(CLIENT_NAME)}));
    return !!el;
  })()`);
  if (!found) throw new Error(`client card "${CLIENT_NAME}" not found in the «Клієнти» feed — was the s9 scenario seeded?`);
  await evaluate(send, `(() => {
    [...document.querySelectorAll('.fc-card')].find(c => c.textContent.includes(${JSON.stringify(CLIENT_NAME)})).click();
  })()`);
  await sleep(1200);

  return evaluate(send, `(() => {
    const chip = document.querySelectorAll('.cc-stat')[2];
    const empty = document.querySelector('.cc-empty');
    return JSON.stringify({
      chipValue: chip ? chip.querySelector('.cc-stat-val').textContent.trim() : null,
      emptyText: empty ? empty.textContent.trim() : null,
    });
  })()`);
}

async function shoot(send, w, h, theme, outPath) {
  const setThemeAndGetEffective = await setTheme(send, BASE, theme);
  await evaluate(send, `window.flowosTheme && window.flowosTheme.set(${JSON.stringify(theme)})`);
  await sleep(200);
  await setDeviceMetrics(send, w, h, { deviceScaleFactor: 2 });
  await sleep(400);
  await evaluate(send, `document.querySelector('.cc-stats')?.scrollIntoView({block: 'center'})`);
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

  const stateJson = await openClientDetail(send);
  const state = JSON.parse(stateJson);
  console.log(`chip value: ${JSON.stringify(state.chipValue)}   Абонемент empty-state: ${JSON.stringify(state.emptyText)}`);
  if (state.chipValue !== '—') throw new Error(`expected the chip to read "—", got ${JSON.stringify(state.chipValue)}`);
  if (!state.emptyText || !state.emptyText.length) throw new Error('Абонемент section empty-state text not found');

  fs.mkdirSync(OUT, { recursive: true });
  for (const [w, h, label] of [[390, 844, '390'], [1440, 900, '1440']]) {
    for (const theme of ['light', 'dark']) {
      const outPath = path.join(OUT, `crmclientdetail-nomembership-${label}-${theme}.png`);
      const effective = await shoot(send, w, h, theme, outPath);
      console.log(`${label}/${theme} -> ${outPath} (documentElement theme: ${effective.documentElement})`);
    }
  }
  console.log('done');
})().catch(e => { console.error(e); process.exit(1); });
