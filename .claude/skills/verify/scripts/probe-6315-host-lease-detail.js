// probe-6315-host-lease-detail.js — one-off shooter for FlowOS#6315: opens the host-lease detail sheet for
// an expired-but-Active paid lease (window 07.09–14.09 Kyiv, accepted 07.09, one rent charge under it) in
// the landlord's «Оренда» cell, at 390px/1440px, light/dark, and reads the record rows back as text. Not a
// routine script (see SKILL.md's cdpshot.js/shot-all.js for those); kept as evidence for this task's PR.
const fs = require('fs');
const path = require('path');
const { connect, setup, setTheme, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp');

const PORT = Number(process.argv[2] || 9222);
const BASE = process.argv[3] || 'http://host.containers.internal:5000';
const OUT = process.argv[4] || '.tmp';
const EMAIL = 's7.host@demo.flowos.ua';
const PASS = 'Demo!S7#2026';
const WINDOW = '07.09.2026 – 14.09.2026';

async function openLease(send) {
  await nav(send, `${BASE}/me/feed?group=host-leases`, 3000);
  if (await fillAndSubmitLogin(send, EMAIL, PASS) === 'ok') {
    await sleep(2500);
    await nav(send, `${BASE}/me/feed?group=host-leases`, 3000);
  }

  await evaluate(send, `(() => {
    [...document.querySelectorAll('button')].find(b => b.textContent.includes('Прийняти всі'))?.click();
  })()`);
  await sleep(500);

  const rows = JSON.parse(await evaluate(send, `JSON.stringify([...document.querySelectorAll('.fd .fd-item')].map(r => r.textContent.replace(/\\s+/g, ' ').trim()))`));
  await evaluate(send, `(() => {
    const target = [...document.querySelectorAll('.fd .fd-item')].find(r => r.textContent.includes('Строк минув'));
    (target?.querySelector('.fc-card') || target)?.click();
  })()`);
  await sleep(1500);

  return JSON.parse(await evaluate(send, `JSON.stringify({
    open: !!document.querySelector('.hld-shell'),
    feedRows: ${JSON.stringify(rows)},
    sub: document.querySelector('.hld-hero-sub')?.textContent?.trim(),
    rows: [...document.querySelectorAll('.hld-row')].map(r => [
      r.querySelector('.hld-row-tx')?.textContent.replace(/\\s+/g, ' ').trim(),
      r.querySelector('.hld-row-rt')?.textContent.trim()]),
    use: document.querySelector('.hld-use')?.textContent.replace(/\\s+/g, ' ').trim() ?? null,
  })`));
}

async function shoot(send, w, h, theme, label) {
  const setter = await setTheme(send, BASE, theme);
  await setDeviceMetrics(send, w, h);
  await sleep(400);
  await setter();
  const state = await openLease(send);
  if (!state.open) throw new Error(`HostLeaseDetail did not open at ${label}: ${JSON.stringify(state)}`);
  // Positive half of every assertion in the same run (verify gate 3): the sheet shows THIS lease.
  if (state.sub !== WINDOW) throw new Error(`wrong lease or wrong clock at ${label}: sub="${state.sub}"`);
  await sleep(500);
  const shot = await send('Page.captureScreenshot', { format: 'png' });
  const out = path.join(OUT, `hostlease-${label}.png`);
  fs.writeFileSync(out, Buffer.from(shot.data, 'base64'));
  console.log(`wrote ${out}\n${JSON.stringify(state, null, 1)}`);
}

(async () => {
  fs.mkdirSync(OUT, { recursive: true });
  const { send } = await connect(PORT);
  await setup(send);
  await shoot(send, 390, 1100, 'light', '390-light');
  await shoot(send, 390, 1100, 'dark', '390-dark');
  await shoot(send, 1440, 900, 'light', '1440-light');
  await shoot(send, 1440, 900, 'dark', '1440-dark');
  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
