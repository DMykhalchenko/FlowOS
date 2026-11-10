// SPDX-License-Identifier: Apache-2.0
// #7431 — shoots the wizard's two choice sheets (organiser on step 1, «Хто веде» on step 4) for comparison with boards EventOrg / EventTeach.
// Usage: node probe-7431-choice-sheets.js <wsPort> <baseUrl> <email> <password> <outDir> <W>x<H> <light|dark>
const H = require('./_harness');
H.run(async () => {
  const a = H.args(['port', 'base', 'email', 'pass', 'outDir', 'vp', 'theme']);
  const s = await H.open({ ...a, mobile: true });
  const click = expr => s.eval(`(() => { const e = ${expr}; if (!e) return 'MISSING'; e.click(); return 'ok'; })()`);
  await s.goto('/admin/schedule/new?date=2026-10-24', { settle: 2500 });
  console.log('organiser row:', await s.eval(`(() => { const r = document.querySelector('.wzr-row'); return r ? r.innerText.replace(/\\n/g,' | ') : 'MISSING'; })()`));
  await s.shot('org-row');
  await s.click('.wzr-row'); await s.sleep(1200);
  console.log('organiser sheet items:', await s.eval(`[...document.querySelectorAll('.wzc-item')].map(i => i.innerText.replace(/\\n/g,' | ')).join(' || ')`));
  await s.shot('org-sheet');

  // step 4: reload, name + discipline, Next x3
  await s.goto('/admin/schedule/new?date=2026-10-24', { settle: 2500 });
  await s.eval(`(() => { const i = document.querySelector('input[name="wzt-title"]'); i.value='Board check'; i.dispatchEvent(new Event('input',{bubbles:true})); i.dispatchEvent(new Event('change',{bubbles:true})); })()`);
  await click(`[...document.querySelectorAll('.op-sheet-trigger')].find(b => b.textContent.includes('Оберіть дисципліну'))`); await s.sleep(900);
  await click(`[...document.querySelectorAll('.op-pop-opt')].find(e => e.textContent.trim()==='Віньяса')`); await s.sleep(700);
  for (let i = 0; i < 3; i++) { await click(`[...document.querySelectorAll('button')].filter(b => (b.getAttribute('aria-label')||b.textContent.trim())==='Далі').pop()`); await s.sleep(900); }
  console.log('step title:', await s.eval(`document.querySelector('.wiz')?.innerText.slice(0,40).replace(/\\n/g,' | ')`));
  await s.shot('lead-row');
  await s.click('.wzr-row'); await s.sleep(1200);
  console.log('leader sheet items:', await s.eval(`[...document.querySelectorAll('.wzc-item')].map(i => i.innerText.replace(/\\n/g,' | ')).join(' || ')`));
  await s.shot('lead-sheet');
  s.close();
});
