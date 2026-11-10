// SPDX-License-Identifier: Apache-2.0
// #7431 slice 3 — the payment terms of a personal class (board EventPayTerms), REAL clicks: on step 4 «Передоплата», «Своя», 30, then publish. The address path of step 3 (slice 1).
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
  await s.shot('self-step1');

  // name + discipline
  await s.eval(`(() => { const i = document.querySelector('input[name="wzt-title"]'); i.value='Особиста практика'; i.dispatchEvent(new Event('input',{bubbles:true})); i.dispatchEvent(new Event('change',{bubbles:true})); })()`);
  await s.clickWhere(`() => [...document.querySelectorAll('.op-sheet-trigger')].find(b => b.textContent.includes('Оберіть дисципліну'))`, 'discipline');
  await s.clickWhere(`() => [...document.querySelectorAll('.op-sheet-opt button, .op-pop-opt')].find(e => e.textContent.trim()==='Віньяса')`, 'Віньяса');
  await s.clickWhere(`() => [...document.querySelectorAll('.op-sheet-bar button')].find(b => b.textContent.trim()==='Готово')`, 'Готово (discipline)');
  const next = `() => [...document.querySelectorAll('.dock-wrap button')].find(b => b.textContent.trim() === 'Далі')`;
  await s.clickWhere(next, 'Далі 1');
  await s.clickWhere(next, 'Далі 2');
  console.log('step:', await s.eval(`document.querySelector('.wiz')?.innerText.slice(0,48).replace(/\\n/g,' | ')`));
  // the personal class is held «Інше місце» at an address (no rental in this probe)
  await s.clickWhere(`() => [...document.querySelectorAll('.wzd .seg-item')].find(b => b.textContent.trim() === 'Інше місце')`, 'Інше місце');
  await s.eval(`(() => { const i = document.querySelector('input[name="wzd-address"]'); if (!i) return; i.value='вул. Тестова, 1'; i.dispatchEvent(new Event('input',{bubbles:true})); i.dispatchEvent(new Event('change',{bubbles:true})); })()`);
  await s.clickWhere(next, 'Далі 3');
  console.log('step:', await s.eval(`document.querySelector('.wiz')?.innerText.slice(0,48).replace(/\\n/g,' | ')`));
  await s.clickWhere(`() => [...document.querySelectorAll('.wzo .seg-item')].find(b => b.textContent.trim() === 'Передоплата')`, 'Передоплата');
  await s.clickWhere(`() => [...document.querySelectorAll('.wzo .seg-item')].find(b => b.textContent.trim() === 'Своя')`, 'Своя');
  await s.eval(`(() => { const i = document.querySelector('input[name="wzo-trial"]'); if (!i) return; i.value='30'; i.dispatchEvent(new Event('input',{bubbles:true})); i.dispatchEvent(new Event('change',{bubbles:true})); })()`);
  await s.sleep(500);
  console.log('terms row:', await s.eval(`(document.querySelector('.wzo-disc')||{}).innerText?.replace(/\\n/g,' ')`), '| checked:', await s.eval(`[...document.querySelectorAll('.wzo .seg-item')].filter(b => b.getAttribute('aria-checked')==='true').map(b => b.textContent.trim()).join(' · ')`));
  await s.shot('terms-who');
  await s.clickWhere(next, 'Далі 4');
  console.log('step:', await s.eval(`document.querySelector('.wiz')?.innerText.slice(0,48).replace(/\\n/g,' | ')`), '| error shown:', await s.eval(`!!document.querySelector('.wiz [role="alert"]')`));
  await s.shot('terms-review');
  console.log('dock keys at review:', await s.eval(`[...document.querySelectorAll('.dock-wrap button')].map(b => b.textContent.trim()).join(' | ')`));
  const created = await s.clickWhere(`() => [...document.querySelectorAll('.dock-wrap button')].find(b => /Створити/.test(b.textContent))`, 'Створити');
  await s.sleep(2500);
  console.log('created clicked:', created, '| url:', await s.eval('location.pathname'));
  s.close();
});
