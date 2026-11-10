// SPDX-License-Identifier: Apache-2.0
// #7431 S6b — a REQUEST to a foreign studio, REAL clicks: the organiser sheet's «за запитом» row, the steps without a hall, the review (board EventOrgReq) and «Надіслати студії».).
// Reads back each step's state and shoots the screens named in the PR. Usage: node probe-7431-request.js <wsPort> <baseUrl> <email> <password> <outDir> <W>x<H> <light|dark>
const H = require('./_harness');
const dockKey = (text) => `() => [...document.querySelectorAll('.dock-wrap button')].find(b => b.textContent.trim() === ${JSON.stringify(text)})`;
H.run(async () => {
  const a = H.args(['port', 'base', 'email', 'pass', 'outDir', 'vp', 'theme']);
  const s = await H.open({ ...a, mobile: true });
  const d = new Date(Date.now() + 12 * 864e5).toISOString().slice(0, 10);
  await s.goto('/admin/schedule/new?date=' + d, { settle: 2500 });
  await s.clickWhere(`() => document.querySelector('.wzr-row')`, 'organiser row');
  console.log('sheet rows:', await s.eval(`[...document.querySelectorAll('.wzc-item')].map(i => i.innerText.replace(/\\n/g,' ')).join(' || ')`));
  await s.shot('req-sheet');
  await s.clickWhere(`() => [...document.querySelectorAll('.wzc-item')].find(i => i.textContent.includes('за запитом'))`, 'request row');
  await s.clickWhere(dockKey('Обрати'), 'Обрати');
  console.log('row after:', await s.eval(`(document.querySelector('.wzr-row')||{}).innerText?.replace(/\\n/g,' | ')`));

  await s.eval(`(() => { const i = document.querySelector('input[name="wzt-title"]'); i.value='Запит на вечірню практику'; i.dispatchEvent(new Event('input',{bubbles:true})); i.dispatchEvent(new Event('change',{bubbles:true})); })()`);
  await s.clickWhere(`() => [...document.querySelectorAll('.op-sheet-trigger')].find(b => b.textContent.includes('Оберіть дисципліну'))`, 'discipline');
  await s.clickWhere(`() => [...document.querySelectorAll('.op-sheet-opt button, .op-pop-opt')].find(e => e.textContent.trim()==='Віньяса')`, 'Віньяса');
  await s.clickWhere(`() => [...document.querySelectorAll('.op-sheet-bar button')].find(b => b.textContent.trim()==='Готово')`, 'Готово (discipline)');
  const next = `() => [...document.querySelectorAll('.dock-wrap button')].find(b => b.textContent.trim() === 'Далі')`;
  await s.clickWhere(next, 'Далі 1');
  console.log('step 2 has repeat:', await s.eval(`document.body.innerText.includes('Повтор')`));
  await s.clickWhere(next, 'Далі 2');
  console.log('step 3 segments:', await s.eval(`document.querySelectorAll('.wzd .seg').length`), '| hall picker:', await s.eval(`!!document.querySelector('.wzd-hall')`));
  await s.shot('req-where');
  await s.clickWhere(next, 'Далі 3');
  console.log('step:', await s.eval(`document.querySelector('.wiz')?.innerText.slice(0,40).replace(/\\n/g,' | ')`));
  await s.eval(`(() => { const i = document.querySelector('input[name="wzo-price"]'); i.value='350'; i.dispatchEvent(new Event('input',{bubbles:true})); i.dispatchEvent(new Event('change',{bubbles:true})); })()`);
  await s.sleep(500);
  await s.shot('req-who');
  await s.clickWhere(next, 'Далі 4');
  console.log('review:', await s.eval(`[...document.querySelectorAll('.wzr-row')].map(r => r.innerText.replace(/\\n/g,' ')).join(' || ')`));
  console.log('note:', await s.eval(`(document.querySelector('.wzr-note')||{}).innerText`));
  console.log('dock keys at review:', await s.eval(`[...document.querySelectorAll('.dock-wrap button')].map(b => b.textContent.trim()).join(' | ')`));
  await s.shot('req-review');
  const sent = await s.clickWhere(`() => [...document.querySelectorAll('.dock-wrap button')].find(b => /Надіслати студії/.test(b.textContent))`, 'Надіслати студії');
  await s.sleep(2500);
  console.log('send clicked:', sent, '| url:', await s.eval('location.pathname'));
  s.close();
});
