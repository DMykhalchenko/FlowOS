// probe-6315-end-lease-action.js — FlowOS#6315 DoD action check: on the expired-but-Active lease, taps the
// dock's «Завершити», types a free-text reason, confirms, and reads back the sheet + the database-backed row.
// The reason must render AS TYPED — before #6315 it rendered «Error: <reason>».
const { connect, setup, nav, sleep, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp');

const PORT = Number(process.argv[2] || 9222);
const BASE = process.argv[3] || 'http://host.containers.internal:5000';
const REASON = 'зал на ремонті';

async function tapDockKey(send, label) {
  const nth = Number(await evaluate(send, `(() => {
    const keys = [...document.querySelectorAll('.dk-act')].filter(e => e.offsetParent !== null);
    return String(keys.findIndex(k => k.textContent.trim().includes(${JSON.stringify(label)})));
  })()`));
  if (nth < 0) throw new Error(`no visible dock key «${label}»`);
  await clickSelector(send, '.dk-act', nth);
  await sleep(1200);
}

(async () => {
  const { send } = await connect(PORT);
  await setup(send);
  await setDeviceMetrics(send, 390, 1100);
  await nav(send, `${BASE}/me/feed?group=host-leases`, 3000);
  if (await fillAndSubmitLogin(send, 's7.host@demo.flowos.ua', 'Demo!S7#2026') === 'ok') {
    await sleep(2500);
    await nav(send, `${BASE}/me/feed?group=host-leases`, 3000);
  }
  await evaluate(send, `(() => {
    const t = [...document.querySelectorAll('.fd .fd-item')].find(r => r.textContent.includes('07.09.2026'));
    (t?.querySelector('.fc-card') || t)?.click();
  })()`);
  await sleep(1500);

  await tapDockKey(send, 'Завершити');
  const fieldOpen = await evaluate(send, `String(!!document.querySelector('#host-lease-end-reason'))`);
  await evaluate(send, `(() => {
    const i = document.querySelector('#host-lease-end-reason');
    i.value = ${JSON.stringify(REASON)};
    i.dispatchEvent(new Event('input', { bubbles: true }));
    i.dispatchEvent(new Event('change', { bubbles: true }));
  })()`);
  await sleep(800);
  await tapDockKey(send, 'Завершити');
  await sleep(1500);

  const after = await evaluate(send, `JSON.stringify({
    sheetOpen: !!document.querySelector('.hld-shell'),
    feedRow: [...document.querySelectorAll('.fd .fd-item')].map(r => r.textContent.replace(/\\s+/g, ' ').trim()).find(t => t.includes('07.09.2026')),
    error: document.querySelector('.flow-inline-message-error')?.textContent?.trim() ?? null,
  })`);
  console.log(JSON.stringify({ fieldOpen, after: JSON.parse(after) }, null, 1));

  // Re-open the now-Ended lease: the terminal row must carry the reason as typed.
  await evaluate(send, `(() => {
    const t = [...document.querySelectorAll('.fd .fd-item')].find(r => r.textContent.includes('07.09.2026'));
    (t?.querySelector('.fc-card') || t)?.click();
  })()`);
  await sleep(1500);
  console.log(await evaluate(send, `JSON.stringify([...document.querySelectorAll('.hld-row')].map(r => r.textContent.replace(/\\s+/g, ' ').trim()))`));
  const shot = await send('Page.captureScreenshot', { format: 'png' });
  require('fs').writeFileSync('.tmp/6315/hostlease-ended-390.png', Buffer.from(shot.data, 'base64'));
  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
