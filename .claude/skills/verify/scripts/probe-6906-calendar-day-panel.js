// probe-6906-calendar-day-panel.js — FlowOS#6906: at 390px opens a calendar day that has events, scrolls
// the day panel to its end and reports whether its last row clears the dock fade (.dock-fade top).
const fs = require('fs');
const path = require('path');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp');

const PORT = Number(process.argv[2] || 9222);
const BASE = process.argv[3] || 'http://host.containers.internal:5000';
const OUT = process.argv[4] || '.tmp';
const TAG = process.argv[5] || 'before';
const EMAIL = process.argv[6] || 's2.student@demo.flowos.ua';
const PASS = process.argv[7] || 'Demo!S2#2026';

(async () => {
  fs.mkdirSync(OUT, { recursive: true });
  const { send } = await connect(PORT);
  await setup(send);
  await setDeviceMetrics(send, 390, 844);
  await nav(send, `${BASE}/calendar`, 3000);
  const r = await fillAndSubmitLogin(send, EMAIL, PASS);
  if (r === 'ok') { await nav(send, `${BASE}/calendar`, 3000); }
  await evaluate(send, `[...document.querySelectorAll('button')].find(b => b.textContent.includes('Прийняти всі'))?.click()`);
  await sleep(500);
  const days = JSON.parse(await evaluate(send, `JSON.stringify([...document.querySelectorAll('.fcal-grid .fcal-cell:not(.fcal-cell--skel)')].map((e,i)=>({i, t:e.textContent.trim().slice(0,12)})).slice(0,45))`));
  console.log('cells', days.length);
  const n = Number(await evaluate(send, `document.querySelectorAll('.fcal-grid .fcal-cell:not(.fcal-cell--skel)').length`));
  let best = null;
  for (let i = 0; i < n; i++) {
    await evaluate(send, `document.querySelectorAll('.fcal-grid .fcal-cell:not(.fcal-cell--skel)')[${i}].click()`);
    await sleep(500);
    const m = JSON.parse(await evaluate(send, `(() => {
      const p = document.querySelector('.fcal-shell--has-panel:not(.fcal-shell--panel-default) .fcal-panel');
      if (!p) return JSON.stringify({open:false});
      p.scrollTop = p.scrollHeight;
      const fade = document.querySelector('.dock-fade').getBoundingClientRect();
      let max = 0, who = '';
      p.querySelectorAll('*').forEach(e => { const b = e.getBoundingClientRect(); if (b.height > 0 && b.bottom > max) { max = b.bottom; who = e.className || e.tagName; } });
      return JSON.stringify({open:true, rows: p.querySelectorAll('[class*="row"]').length, fadeTop: fade.top, lastBottom: max, who: String(who).slice(0,50), clears: max <= fade.top + 1, pad: getComputedStyle(p).paddingBottom, sh: p.scrollHeight, ch: p.clientHeight});
    })()`));
    if (m.open && m.sh > m.ch - 1 && (!best || m.sh > best.m.sh)) best = { i, m };
  }
  console.log('best', JSON.stringify(best));
  if (best) {
    await evaluate(send, `document.querySelectorAll('.fcal-grid .fcal-cell:not(.fcal-cell--skel)')[${best.i}].click()`);
    await sleep(500);
    await evaluate(send, `(() => { const p = document.querySelector('.fcal-panel'); p.scrollTop = p.scrollHeight; })()`);
    await sleep(300);
    const shot = await send('Page.captureScreenshot', { format: 'png' });
    fs.writeFileSync(path.join(OUT, `cal6906-${TAG}.png`), Buffer.from(shot.data, 'base64'));
  }
  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
