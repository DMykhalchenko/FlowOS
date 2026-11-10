// SPDX-License-Identifier: Apache-2.0
// #7431 S6d — the STUDIO's answer to a teacher's request, REAL clicks: «Потребує дії» → the «Підтвердити» row → the sheet (who asks, the class, the hall and its state) → «Підтвердити» (or «Відхилити»).
// Usage: node probe-7431-studio-answer.js <wsPort> <baseUrl> <email> <password> <outDir> <confirm|decline> [WxH]
const H = require('./_harness');
H.run(async () => {
  const a = H.args(['port', 'base', 'email', 'pass', 'outDir', 'answer', 'vp'], { vp: '390x844' });
  const { answer } = a;
  const s = await H.open({ ...a, mobile: true });
  await s.goto('/me/feed', { settle: 3500 });
  console.log('needs-action rows:', await s.eval(`[...document.querySelectorAll('.na-row')].map(r => r.getAttribute('data-action-type') + ': ' + r.innerText.replace(/\\n/g,' | ')).join(' || ')`));
  await s.shot('needs-action');
  await s.clickWhere(`() => document.querySelector('.na-row[data-action-type="SlotHostingRequest"]')`, 'the request row');
  console.log('sheet:', await s.eval(`(document.querySelector('.hrs')||{}).innerText?.replace(/\\n/g,' | ')`));
  console.log('dock keys:', await s.eval(`[...document.querySelectorAll('.dock-wrap button')].map(b => b.textContent.trim() + (b.disabled ? ' (disabled)' : '')).join(' | ')`));
  await s.shot('sheet');
  const key = answer === 'decline' ? 'Відхилити' : 'Підтвердити';
  await s.clickWhere(`() => [...document.querySelectorAll('.dock-wrap button')].find(b => b.textContent.trim() === ${JSON.stringify(key)})`, key);
  await s.sleep(1500);
  console.log('after:', await s.eval(`[...document.querySelectorAll('.na-row')].map(r => r.getAttribute('data-action-type')).join(',') || '(no rows)'`), '| sheet open:', await s.eval(`!!document.querySelector('.hrs')`));
  await s.shot('after');
  s.close();
});
