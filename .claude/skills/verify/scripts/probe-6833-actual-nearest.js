// #6833 — what «Актуальне» actually returns for one account: rows, repeats, «ще N», order; shots at 390/1440.
const fs = require('fs');
const { connect, setup, nav, evaluate, fillAndSubmitLogin, passDisciplinesGate, setDeviceMetrics, sleep } = require('./_cdp.js');
const port = Number(process.argv[2] || 9222);
const base = process.argv[3];
const email = process.argv[4];
const pass = process.argv[5];
const out = process.argv[6] || '.tmp/v6833';
const tag = process.argv[7] || email.split('@')[0];

const ROWS = `(() => JSON.stringify([...document.querySelectorAll('.fd-item')].map(e => ({
  title: e.querySelector('.fc-title')?.textContent.trim(), text: e.innerText.replace(/\\s+/g,' ').slice(0,160), id: e.querySelector('[data-id],[id]')?.id ?? null,
  time: e.querySelector('.fc-time, .fc-when, time')?.textContent.trim() ?? null,
  more: e.querySelector('.fc-series-more')?.textContent.trim() ?? null,
  booked: !!e.querySelector('.fc-booked-label'),
  trust: !!e.querySelector('.fc-trust-label'),
}))))()`;

(async () => {
  const { send } = await connect(port);
  await setup(send, {});
  await setDeviceMetrics(send, 390, 844);
  await nav(send, base + '/me/feed', 2500);
  await fillAndSubmitLogin(send, email, pass);
  await sleep(1500);
  await passDisciplinesGate(send);
  await nav(send, base + '/me/feed', 3500);
  const rows = JSON.parse(await evaluate(send, ROWS));
  console.log(`== ${tag}: ${rows.length} rows`);
  const seen = {};
  for (const r of rows) { seen[r.title] = (seen[r.title] || 0) + 1; console.log(JSON.stringify(r)); }
  console.log('repeated titles:', JSON.stringify(Object.entries(seen).filter(([, n]) => n > 1)));
  fs.mkdirSync(out, { recursive: true });
  for (const [w, h] of [[390, 844], [1440, 900]]) {
    await setDeviceMetrics(send, w, h);
    await sleep(1200);
    const s = await send('Page.captureScreenshot', { format: 'png' });
    fs.writeFileSync(`${out}/${tag}-${w}.png`, Buffer.from(s.data, 'base64'));
  }
  process.exit(0);
})().catch(e => { console.error('PROBE FAILED', e); process.exit(1); });
