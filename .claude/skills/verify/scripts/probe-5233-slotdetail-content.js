// probe-5233-slotdetail-content.js — one-off shooter for FlowOS#5233: opens the SlotDetail sheet for
// a class that has an assigned teacher, hall and price, at 390px/1440px, light/dark. Not a routine
// script (see SKILL.md's cdpshot.js/shot-all.js for those); kept as evidence for this task's PR.
const fs = require('fs');
const path = require('path');
const { connect, setup, setTheme, nav, sleep, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp');

const PORT = Number(process.argv[2] || 9222);
const BASE = process.argv[3] || 'http://host.containers.internal:5000';
const OUT = process.argv[4] || '.tmp';
const EMAIL = 'flow.kyiv@demo.flowos.ua';
const PASS = 'Demo!Studio#2026';

async function openSlotDetail(send) {
  await nav(send, `${BASE}/me/feed`, 3000);
  const loginResult = await fillAndSubmitLogin(send, EMAIL, PASS);
  if (loginResult === 'ok') await sleep(2500);

  // Dismiss the cookie-consent banner (fresh cookies every run via clearCookies) so it doesn't cover
  // the very rows this probe exists to capture.
  await evaluate(send, `(() => {
    const btn = [...document.querySelectorAll('button')].find(b => b.textContent.includes('Прийняти всі'));
    btn?.click();
  })()`);
  await sleep(500);

  // Cycle the peek-ring ("Наступна стрічка") until the "Заняття" tab is one of the three visible, then
  // click it directly — same recipe verified live via claude-in-chrome earlier in this task.
  for (let i = 0; i < 8; i++) {
    const labels = JSON.parse(await evaluate(send, `JSON.stringify([...document.querySelectorAll('[role="tablist"] [role="tab"]')].map(t => t.textContent.trim()))`));
    if (labels.includes('Заняття')) break;
    await clickSelector(send, 'button[aria-label="Наступна стрічка"]');
    await sleep(400);
  }
  await evaluate(send, `(() => {
    const tabs = [...document.querySelectorAll('[role="tablist"] [role="tab"]')];
    tabs.find(t => t.textContent.trim() === 'Заняття')?.click();
  })()`);
  await sleep(1000);

  // The enriched slot (price set via a direct DB update for this probe) is the "Ранкова Хатха" row
  // whose relative-day label is "завтра" (tomorrow) at the time this ran.
  await evaluate(send, `(() => {
    const rows = [...document.querySelectorAll('.fd .fd-item')];
    const target = rows.find(r => r.textContent.includes('Ранкова Хатха') && r.textContent.includes('завтра'));
    (target?.querySelector('.fc-card') || target)?.click();
  })()`);
  await sleep(1000);

  return JSON.parse(await evaluate(send, `JSON.stringify({
    sldShell: !!document.querySelector('.sld-shell'),
    title: document.querySelector('.sld-hero-title')?.textContent?.trim(),
  })`));
}

async function shoot(send, w, h, theme, label) {
  const setter = await setTheme(send, BASE, theme);
  await setDeviceMetrics(send, w, h);
  await sleep(400);
  await setter();
  const state = await openSlotDetail(send);
  if (!state.sldShell) throw new Error(`SlotDetail did not open at ${label}: ${JSON.stringify(state)}`);
  await sleep(500);
  const shot = await send('Page.captureScreenshot', { format: 'png', captureBeyondViewport: true });
  const out = path.join(OUT, `slotdetail-${label}.png`);
  fs.writeFileSync(out, Buffer.from(shot.data, 'base64'));
  console.log(`wrote ${out} (title="${state.title}")`);
}

(async () => {
  fs.mkdirSync(OUT, { recursive: true });
  const { send } = await connect(PORT);
  await setup(send);

  // Taller viewport, same width: the detail sheet is position:fixed with its own overflow, so
  // captureBeyondViewport (which extends to document height) cannot reach below-the-fold content
  // inside it — only a genuinely taller viewport shows the capacity/price rows in the capture.
  await shoot(send, 390, 1500, 'light', '390-light');
  await shoot(send, 390, 1500, 'dark', '390-dark');
  await shoot(send, 1440, 900, 'light', '1440-light');
  await shoot(send, 1440, 900, 'dark', '1440-dark');

  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
