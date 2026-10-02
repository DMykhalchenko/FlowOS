// probe-6916-sheet-dock.js — FlowOS#6916: at 390px opens a FlowSheet (the venues edit sheet) and reports
// (a) whether the dock «Меню» key is disabled while the sheet is up, (b) a real-mouse press on it opens no
// launcher over the sheet, (c) the sheet body reserves the dock fade ramp (--dock-fade-h).
const fs = require('fs');
const path = require('path');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp');

const PORT = Number(process.argv[2] || 9222);
const BASE = process.argv[3] || 'http://host.containers.internal:5000';
const OUT = process.argv[4] || '.tmp';
const TAG = process.argv[5] || 'after';
const EMAIL = process.argv[6] || 's7.host@demo.flowos.ua';
const PASS = process.argv[7] || 'Demo!S7#2026';

(async () => {
  fs.mkdirSync(OUT, { recursive: true });
  const { send } = await connect(PORT);
  await setup(send);
  await setDeviceMetrics(send, 390, 844);
  await nav(send, `${BASE}/practitioner/venues`, 3000);
  const r = await fillAndSubmitLogin(send, EMAIL, PASS);
  if (r === 'ok') await nav(send, `${BASE}/practitioner/venues`, 3000);
  await evaluate(send, `[...document.querySelectorAll('button')].find(b => b.textContent.includes('Прийняти всі'))?.click()`);
  await sleep(500);
  const before = await evaluate(send, `document.querySelector('.dk-key--menu')?.disabled`);
  await evaluate(send, `(document.querySelector('.ven-card-btn') || document.querySelector('.ven-add, .ven-add-cta'))?.click()`);
  await sleep(900);
  const m = JSON.parse(await evaluate(send, `(() => {
    const s = document.querySelector('.fsh-sheet'); if (!s) return JSON.stringify({open:false});
    s.scrollTop = s.scrollHeight;
    const fade = document.querySelector('.dock-fade').getBoundingClientRect();
    let max = 0; s.querySelectorAll('*').forEach(e => { const b = e.getBoundingClientRect(); if (b.height > 0 && b.bottom > max) max = b.bottom; });
    const menu = document.querySelector('.dk-key--menu');
    return JSON.stringify({open:true, menuDisabled: menu.disabled, fadeTop: fade.top, lastBottom: max, clears: max <= fade.top + 1, pad: getComputedStyle(s).paddingBottom, sh: s.scrollHeight, ch: s.clientHeight});
  })()`));
  const b = JSON.parse(await evaluate(send, `(() => { const r = document.querySelector('.dk-key--menu').getBoundingClientRect(); return JSON.stringify({x:r.x+r.width/2,y:r.y+r.height/2}); })()`));
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', x: b.x, y: b.y, button: 'left', clickCount: 1 });
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x: b.x, y: b.y, button: 'left', clickCount: 1 });
  await sleep(500);
  const launcher = await evaluate(send, `document.querySelectorAll('.ls-sheet').length`);
  console.log(JSON.stringify({ menuDisabledAtRest: before, sheet: m, launcherSheetsAfterPress: launcher }));
  const shot = await send('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(path.join(OUT, `sheet6916-${TAG}.png`), Buffer.from(shot.data, 'base64'));
  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
