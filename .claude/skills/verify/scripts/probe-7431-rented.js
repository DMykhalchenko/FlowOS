// SPDX-License-Identifier: Apache-2.0
// #7431 slice 2 — «особисто» in a RENTED hall (board EventWherePersonal / Empty), driven with REAL clicks: choose «особисто», on step 3 read the rentals and choose one, publish.
// MODE=empty only shoots step 3 and stops (no rental to choose). Needs an active lease for the signed-in teacher.
// Reads back each step's state and shoots the screens named in the PR. Usage: node probe-7431-self.js <wsPort> <baseUrl> <email> <password> <outDir> <W>x<H> <light|dark>
const H = require('./_harness');
const dockKey = (text) => `() => [...document.querySelectorAll('.dock-wrap button')].find(b => b.textContent.trim() === ${JSON.stringify(text)})`;
H.run(async () => {
  const a = H.args(['port', 'base', 'email', 'pass', 'outDir', 'vp', 'theme']);
  const s = await H.open({ ...a, mobile: true });
  const d = new Date(Date.now() + 12 * 864e5).toISOString().slice(0, 10);
  await s.goto('/admin/schedule/new?date=' + d, { settle: 2500 });
  console.log('row before:', await s.eval(`(document.querySelector('.wzr-row')||{}).innerText?.replace(/\\n/g,' | ')`));

  // step 1: «особисто» through the sheet and «Обрати»
  await s.clickWhere(`() => document.querySelector('.wzr-row')`, 'organiser row');
  await s.clickWhere(`() => document.querySelectorAll('.wzc-item')[0]`, 'особисто item');
  await s.clickWhere(dockKey('Обрати'), 'Обрати');
  console.log('url after choose:', await s.eval('location.pathname + location.search'));
  console.log('row after:', await s.eval(`(document.querySelector('.wzr-row')||{}).innerText?.replace(/\\n/g,' | ')`), 'person mark:', await s.eval(`!!document.querySelector('.wzr-row .wza--person')`));
  await s.shot('rent-step1');

  // name + discipline
  await s.eval(`(() => { const i = document.querySelector('input[name="wzt-title"]'); i.value='Особиста практика'; i.dispatchEvent(new Event('input',{bubbles:true})); i.dispatchEvent(new Event('change',{bubbles:true})); })()`);
  await s.clickWhere(`() => [...document.querySelectorAll('.op-sheet-trigger')].find(b => b.textContent.includes('Оберіть дисципліну'))`, 'discipline');
  await s.clickWhere(`() => [...document.querySelectorAll('.op-sheet-opt button, .op-pop-opt')].find(e => e.textContent.trim()==='Віньяса')`, 'Віньяса');
  await s.clickWhere(`() => [...document.querySelectorAll('.op-sheet-bar button')].find(b => b.textContent.trim()==='Готово')`, 'Готово (discipline)');
  const next = `() => [...document.querySelectorAll('.dock-wrap button')].find(b => b.textContent.trim() === 'Далі')`;
  await s.clickWhere(next, 'Далі 1');
  await s.clickWhere(next, 'Далі 2');
  console.log('step:', await s.eval(`document.querySelector('.wiz')?.innerText.slice(0,48).replace(/\\n/g,' | ')`));
  console.log('place segment present:', await s.eval(`[...document.querySelectorAll('.wzd .wzd-group')].some(g => g.innerText.includes('Місце'))`), '| address field:', await s.eval(`!!document.querySelector('input[name="wzd-address"]')`));
  console.log('rows:', await s.eval(`[...document.querySelectorAll('.wzd-rent-row')].map(r => r.innerText.replace(/\\n/g,' | ') + (r.disabled ? ' [dim]' : '')).join(' || ')`), '| empty state:', await s.eval(`(document.querySelector('.wzd-rent-title')||{}).innerText || ''`));
  await s.shot('rent-where');
  if (process.env.MODE === 'empty') { s.close(); return; }
  await s.clickWhere(`() => document.querySelector('.wzd-rent-row:not([disabled])')`, 'rental row');
  console.log('chosen:', await s.eval(`[...document.querySelectorAll('.wzd-rent-row')].map(r => r.getAttribute('aria-checked')).join(',')`));
  await s.shot('rent-chosen');
  await s.clickWhere(next, 'Далі 3');
  console.log('step:', await s.eval(`document.querySelector('.wiz')?.innerText.slice(0,48).replace(/\\n/g,' | ')`));
  await s.shot('rent-who');
  await s.clickWhere(next, 'Далі 4');
  console.log('step:', await s.eval(`document.querySelector('.wiz')?.innerText.slice(0,48).replace(/\\n/g,' | ')`), '| error shown:', await s.eval(`!!document.querySelector('.wiz [role="alert"]')`));
  await s.shot('rent-review');
  console.log('dock keys at review:', await s.eval(`[...document.querySelectorAll('.dock-wrap button')].map(b => b.textContent.trim()).join(' | ')`));
  if (process.env.NOPUBLISH) { s.close(); return; }
  const created = await s.clickWhere(`() => [...document.querySelectorAll('.dock-wrap button')].find(b => /Створити/.test(b.textContent))`, 'Створити');
  await s.sleep(2500);
  console.log('created clicked:', created, '| url:', await s.eval('location.pathname'), '| alerts:', await s.eval(`[...document.querySelectorAll('[role="alert"], .msg, .flow-msg, .create-msg')].map(e => e.innerText.trim()).filter(Boolean).join(' || ')`));
  s.close();
});
