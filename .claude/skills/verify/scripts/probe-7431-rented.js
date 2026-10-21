// SPDX-License-Identifier: Apache-2.0
// #7431 slice 2 — «особисто» in a RENTED hall (board EventWherePersonal / Empty), driven with REAL clicks: choose «особисто», on step 3 read the rentals and choose one, publish.
// MODE=empty only shoots step 3 and stops (no rental to choose). Needs an active lease for the signed-in teacher.
// Reads back each step's state and shoots the screens named in the PR. Usage: node probe-7431-self.js <wsPort> <baseUrl> <email> <password> <outDir> <W>x<H> <light|dark>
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
  console.log('row before:', await evaluate(send, `(document.querySelector('.wzr-row')||{}).innerText?.replace(/\\n/g,' | ')`));

  // step 1: «особисто» through the sheet and «Обрати»
  await clickWhere(send, `() => document.querySelector('.wzr-row')`, 'organiser row');
  await clickWhere(send, `() => document.querySelectorAll('.wzc-item')[0]`, 'особисто item');
  await clickWhere(send, dockKey('Обрати'), 'Обрати');
  console.log('url after choose:', await evaluate(send, 'location.pathname + location.search'));
  console.log('row after:', await evaluate(send, `(document.querySelector('.wzr-row')||{}).innerText?.replace(/\\n/g,' | ')`), 'person mark:', await evaluate(send, `!!document.querySelector('.wzr-row .wza--person')`));
  await shot(send, 'rent-step1');

  // name + discipline
  await evaluate(send, `(() => { const i = document.querySelector('input[name="wzt-title"]'); i.value='Особиста практика'; i.dispatchEvent(new Event('input',{bubbles:true})); i.dispatchEvent(new Event('change',{bubbles:true})); })()`);
  await clickWhere(send, `() => [...document.querySelectorAll('.op-sheet-trigger')].find(b => b.textContent.includes('Оберіть дисципліну'))`, 'discipline');
  await clickWhere(send, `() => [...document.querySelectorAll('.op-sheet-opt button, .op-pop-opt')].find(e => e.textContent.trim()==='Віньяса')`, 'Віньяса');
  await clickWhere(send, `() => [...document.querySelectorAll('.op-sheet-bar button')].find(b => b.textContent.trim()==='Готово')`, 'Готово (discipline)');
  const next = `() => [...document.querySelectorAll('.dock-wrap button')].find(b => b.textContent.trim() === 'Далі')`;
  await clickWhere(send, next, 'Далі 1');
  await clickWhere(send, next, 'Далі 2');
  console.log('step:', await evaluate(send, `document.querySelector('.wiz')?.innerText.slice(0,48).replace(/\\n/g,' | ')`));
  console.log('place segment present:', await evaluate(send, `[...document.querySelectorAll('.wzd .wzd-group')].some(g => g.innerText.includes('Місце'))`), '| address field:', await evaluate(send, `!!document.querySelector('input[name="wzd-address"]')`));
  console.log('rows:', await evaluate(send, `[...document.querySelectorAll('.wzd-rent-row')].map(r => r.innerText.replace(/\\n/g,' | ') + (r.disabled ? ' [dim]' : '')).join(' || ')`), '| empty state:', await evaluate(send, `(document.querySelector('.wzd-rent-title')||{}).innerText || ''`));
  await shot(send, 'rent-where');
  if (process.env.MODE === 'empty') { ws.close(); process.exit(0); }
  await clickWhere(send, `() => document.querySelector('.wzd-rent-row:not([disabled])')`, 'rental row');
  console.log('chosen:', await evaluate(send, `[...document.querySelectorAll('.wzd-rent-row')].map(r => r.getAttribute('aria-checked')).join(',')`));
  await shot(send, 'rent-chosen');
  await clickWhere(send, next, 'Далі 3');
  console.log('step:', await evaluate(send, `document.querySelector('.wiz')?.innerText.slice(0,48).replace(/\\n/g,' | ')`));
  await shot(send, 'rent-who');
  await clickWhere(send, next, 'Далі 4');
  console.log('step:', await evaluate(send, `document.querySelector('.wiz')?.innerText.slice(0,48).replace(/\\n/g,' | ')`), '| error shown:', await evaluate(send, `!!document.querySelector('.wiz [role="alert"]')`));
  await shot(send, 'rent-review');
  console.log('dock keys at review:', await evaluate(send, `[...document.querySelectorAll('.dock-wrap button')].map(b => b.textContent.trim()).join(' | ')`));
  if (process.env.NOPUBLISH) { ws.close(); process.exit(0); }
  const created = await clickWhere(send, `() => [...document.querySelectorAll('.dock-wrap button')].find(b => /Створити/.test(b.textContent))`, 'Створити');
  await sleep(2500);
  console.log('created clicked:', created, '| url:', await evaluate(send, 'location.pathname'), '| alerts:', await evaluate(send, `[...document.querySelectorAll('[role="alert"], .msg, .flow-msg, .create-msg')].map(e => e.innerText.trim()).filter(Boolean).join(' || ')`));
  ws.close(); process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
