// SPDX-License-Identifier: Apache-2.0
// #7431 S6b — a REQUEST to a foreign studio, REAL clicks: the organiser sheet's «за запитом» row, the steps without a hall, the review (board EventOrgReq) and «Надіслати студії».).
// Reads back each step's state and shoots the screens named in the PR. Usage: node probe-7431-request.js <wsPort> <baseUrl> <email> <password> <outDir> <W>x<H> <light|dark>
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics, setTheme, clickSelector } = require('./_cdp');
const [port, base, email, pass, outDir, vp, theme] = process.argv.slice(2);
const [W, H] = vp.split('x').map(Number);

async function shot(send, name) {
  const r = await send('Page.captureScreenshot', { format: 'png' });
  const f = `${outDir}/${name}-${theme}-${vp}.png`;
  fs.writeFileSync(f, Buffer.from(r.data, 'base64'));
  console.log('captured', f);
}
// A real click on whatever the predicate finds: tag it, click it by selector.
async function clickWhere(send, predicateSrc, label) {
  const found = await evaluate(send, `(() => { document.querySelectorAll('[data-probe]').forEach(e => e.removeAttribute('data-probe')); const el = (${predicateSrc})(); if (!el) return ''; el.setAttribute('data-probe', '1'); el.scrollIntoView({block:'center'}); return 'ok'; })()`);
  if (!found) { console.log('NO-ELEMENT', label); return false; }
  await clickSelector(send, '[data-probe="1"]');
  await sleep(900);
  return true;
}
const dockKey = (text) => `() => [...document.querySelectorAll('.dock-wrap button')].find(b => b.textContent.trim() === ${JSON.stringify(text)})`;

async function main() {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(port);
  await setup(send);
  const readTheme = await setTheme(send, base, theme);
  await nav(send, base + '/me/feed'); await sleep(1500);
  await fillAndSubmitLogin(send, email, pass); await sleep(3500);
  await setDeviceMetrics(send, W, H, { mobile: true });
  if ((JSON.parse(await readTheme())).documentElement !== theme) { console.error('ERR theme'); process.exit(1); }

  const d = new Date(Date.now() + 12 * 864e5).toISOString().slice(0, 10);
  await nav(send, base + '/admin/schedule/new?date=' + d); await sleep(2500);
  await clickWhere(send, `() => document.querySelector('.wzr-row')`, 'organiser row');
  console.log('sheet rows:', await evaluate(send, `[...document.querySelectorAll('.wzc-item')].map(i => i.innerText.replace(/\\n/g,' ')).join(' || ')`));
  await shot(send, 'req-sheet');
  await clickWhere(send, `() => [...document.querySelectorAll('.wzc-item')].find(i => i.textContent.includes('за запитом'))`, 'request row');
  await clickWhere(send, dockKey('Обрати'), 'Обрати');
  console.log('row after:', await evaluate(send, `(document.querySelector('.wzr-row')||{}).innerText?.replace(/\\n/g,' | ')`));

  await evaluate(send, `(() => { const i = document.querySelector('input[name="wzt-title"]'); i.value='Запит на вечірню практику'; i.dispatchEvent(new Event('input',{bubbles:true})); i.dispatchEvent(new Event('change',{bubbles:true})); })()`);
  await clickWhere(send, `() => [...document.querySelectorAll('.op-sheet-trigger')].find(b => b.textContent.includes('Оберіть дисципліну'))`, 'discipline');
  await clickWhere(send, `() => [...document.querySelectorAll('.op-sheet-opt button, .op-pop-opt')].find(e => e.textContent.trim()==='Віньяса')`, 'Віньяса');
  await clickWhere(send, `() => [...document.querySelectorAll('.op-sheet-bar button')].find(b => b.textContent.trim()==='Готово')`, 'Готово (discipline)');
  const next = `() => [...document.querySelectorAll('.dock-wrap button')].find(b => b.textContent.trim() === 'Далі')`;
  await clickWhere(send, next, 'Далі 1');
  console.log('step 2 has repeat:', await evaluate(send, `document.body.innerText.includes('Повтор')`));
  await clickWhere(send, next, 'Далі 2');
  console.log('step 3 segments:', await evaluate(send, `document.querySelectorAll('.wzd .seg').length`), '| hall picker:', await evaluate(send, `!!document.querySelector('.wzd-hall')`));
  await shot(send, 'req-where');
  await clickWhere(send, next, 'Далі 3');
  console.log('step:', await evaluate(send, `document.querySelector('.wiz')?.innerText.slice(0,40).replace(/\\n/g,' | ')`));
  await evaluate(send, `(() => { const i = document.querySelector('input[name="wzo-price"]'); i.value='350'; i.dispatchEvent(new Event('input',{bubbles:true})); i.dispatchEvent(new Event('change',{bubbles:true})); })()`);
  await sleep(500);
  await shot(send, 'req-who');
  await clickWhere(send, next, 'Далі 4');
  console.log('review:', await evaluate(send, `[...document.querySelectorAll('.wzr-row')].map(r => r.innerText.replace(/\\n/g,' ')).join(' || ')`));
  console.log('note:', await evaluate(send, `(document.querySelector('.wzr-note')||{}).innerText`));
  console.log('dock keys at review:', await evaluate(send, `[...document.querySelectorAll('.dock-wrap button')].map(b => b.textContent.trim()).join(' | ')`));
  await shot(send, 'req-review');
  const sent = await clickWhere(send, `() => [...document.querySelectorAll('.dock-wrap button')].find(b => /Надіслати студії/.test(b.textContent))`, 'Надіслати студії');
  await sleep(2500);
  console.log('send clicked:', sent, '| url:', await evaluate(send, 'location.pathname'));
  ws.close(); process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
