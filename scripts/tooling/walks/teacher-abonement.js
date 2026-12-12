// SPDX-License-Identifier: Apache-2.0
// #12666 — the teacher-abonement path on a stand, one STEP per run (each step signs in as the account it needs).
// Repeatable: it uses only the seeded demo accounts (invented names, no real people) and the product's own screens.
//
//   cookie=$(pwsh scripts/tooling/stand-session.ps1 -BaseUrl <stand> -Email <account>)   # one cookie per step
//   node scripts/tooling/walks/teacher-abonement.js <step> <cdpPort> <baseUrl> '' '' <outDir> 390x844 light "$cookie"
//
// Steps (account in brackets): invite [teacher] -> accept [student] -> sell [teacher] -> pay [teacher] -> class [teacher]
//   -> book [student] -> card [teacher]. Every step prints `FACT <name>: <value>` lines and shoots its screens.
// What it does NOT do: mark anybody «був» or close a class (FlowOS#12719 — a class with no studio cannot be conducted yet).
const H = require('../../../.claude/skills/verify/scripts/_harness');

const STEP = process.argv[2];
const CARD_INDEX = 2; // the student the sale is made to: the third row of «Мої учні» on the demo seed
const DAY_AHEAD = 14; // the day of the month the class is put on; change it when the walk runs in another week
process.argv.splice(2, 1);
const fact = (name, value) => console.log(`FACT ${name}: ${value}`);
const text = (s, sel = 'body', n = 700) => s.eval(`(document.querySelector(${JSON.stringify(sel)})||document.body).innerText.replace(/\\n+/g,' | ').slice(0,${n})`);

const steps = {
  // The teacher invites a demo student: a contact name only; FlowOS sends nothing, the link is the invitation.
  async invite(s, a) {
    await s.goto('/practitioner/students?add=true', { settle: 3500 });
    await s.eval(`(() => { const set = (n, v) => { const i = document.querySelector('input[name="' + n + '"]'); i.value = v; i.dispatchEvent(new Event('input', { bubbles: true })); i.dispatchEvent(new Event('change', { bubbles: true })); };
      set('student-first-name', 'Демо'); set('student-last-name', 'Учениця'); set('student-contact', 'demo.abonement@example.invalid'); })()`);
    await s.shot('invite-1-filled');
    const keys = await s.eval(`[...document.querySelectorAll('.dock-wrap button')].map(b => b.textContent.trim()).join(' | ')`);
    fact('dock keys before sending', keys);
    const sent = await s.clickWhere(`() => [...document.querySelectorAll('.dock-wrap button')].find(b => /Запросити|Додати/.test(b.textContent))`, 'send the invitation', 3500,
      `() => !!document.querySelector('[data-testid=add-student-link]')`);
    fact('invitation sent (click moved the state)', `${sent} via ${s.lastClick}`);
    fact('link line', await s.eval(`(document.querySelector('[data-testid=add-student-link]')||{}).innerText`));
    const path = await s.eval(`(document.documentElement.outerHTML.match(/\\/invite\\/[A-Za-z0-9_-]{8,}/) || ['none'])[0]`);
    fact('invite path found', path !== 'none');
    // The path is a credential for the invitation: it goes to a file the next step reads, never to the log.
    require('fs').mkdirSync(a.outDir, { recursive: true });
    require('fs').writeFileSync(require('path').join(a.outDir, 'invite-path.txt'), path);
    await s.shot('invite-2-link');
  },

  // The invited demo student opens the link signed in and accepts: the teacher then has a student in «Мої учні».
  async accept(s, a) {
    const path = require('fs').readFileSync(require('path').join(a.outDir, 'invite-path.txt'), 'utf8').trim();
    await s.goto(path, { settle: 3500 });
    fact('invite page', await text(s, 'body', 420));
    await s.shot('accept-1-invite');
    const done = await s.clickWhere(`() => [...document.querySelectorAll('button, a, input[type=submit]')].find(b => /Прийняти|Приєднатися|Продовжити|Прийняти запрошення/.test((b.value||b.textContent).trim()) && b.offsetParent !== null)`, 'accept the invitation', 3500,
      `() => !location.pathname.startsWith('/invite/')`);
    fact('accepted (page left the invitation)', `${done} via ${s.lastClick}; now at ${await s.eval('location.pathname')}`);
    await s.shot('accept-2-after');
  },
  // The teacher sells the plan to a student of theirs (the third card of «Мої учні») and sees the sale wait in «Оплати».
  async sell(s) {
    await s.goto('/practitioner/students', { settle: 4000 });
    const card = await s.eval(`[...new Set([...document.querySelectorAll('a')].map(x => x.getAttribute('href')).filter(h => h && /\\/practitioner\\/students\\/[0-9a-f-]{36}$/.test(h)))][${CARD_INDEX}]`);
    await s.goto(card, { settle: 3500 });
    await s.clickWhere(`() => document.querySelector('[data-testid=my-student-card-sell]')`, 'open the sell sheet', 2500, `() => !!document.querySelector('[data-testid=teacher-sell-plan]')`);
    fact('sell sheet', await text(s, 'body', 900));
    await s.shot('sell-1-sheet');
    await s.clickWhere(`() => [...document.querySelectorAll('button')].find(b => b.textContent.trim() === 'Продати' && b.getBoundingClientRect().width > 0)`, 'sell (the dock key)', 4000, `() => !document.querySelector('[data-testid=teacher-sell-student]')`);
    await s.goto('/me/feed?group=payments', { settle: 4500 });
    fact('«Оплати» after the sale', await text(s, 'body', 400));
    await s.shot('sell-2-payments');
  },

  // The teacher takes the sale's money on the spot: the sale leaves «Потребує дії» and the student holds the abonement.
  async pay(s) {
    await s.goto('/me/feed?group=payments', { settle: 4500 });
    await s.clickWhere(`() => [...document.querySelectorAll('button, a')].find(b => b.textContent.trim() === 'Прийняти' && b.getBoundingClientRect().width > 0)`, 'open the sale', 3000, `() => !!document.querySelector('[data-testid=teacher-sale-method]')`);
    fact('sale sheet', await text(s, 'body', 600));
    await s.shot('pay-1-sheet');
    await s.clickWhere(`() => [...document.querySelectorAll('[data-testid=teacher-sale-method]')].find(b => b.textContent.trim() === 'Готівка')`, 'method: cash', 1200, `() => true`);
    await s.clickWhere(`() => [...document.querySelectorAll('button')].filter(b => b.textContent.trim() === 'Прийняти' && b.getBoundingClientRect().width > 0).pop()`, 'accept the payment', 4000, `() => !document.querySelector('[data-testid=teacher-sale-method]')`);
    await s.goto('/me/feed?group=payments', { settle: 4500 });
    fact('«Оплати» after accepting', await text(s, 'body', 300));
    await s.shot('pay-2-after');
  },

  // A class of the teacher's own on a date ahead (the five-step wizard, offline, 200 ₴ is NOT set: the wizard's first number field is the price), its edit path kept for the next step.
  async class(s, a) {
    await s.goto('/admin/schedule/new', { settle: 4500 });
    await s.clickWhere(`() => document.querySelector('[name=wzt-discipline]') || [...document.querySelectorAll('button,[role=button]')].find(b => /Оберіть дисципліну/.test(b.textContent))`, 'open the discipline picker', 1500, `() => document.querySelectorAll('[role=option],[role=radio]').length > 3`);
    await s.clickWhere(`() => [...document.querySelectorAll('[role=option],[role=radio],li,button')].find(e => e.textContent.trim() === 'Хатха' && e.getBoundingClientRect().width > 0)`, 'discipline: Хатха', 1200, `() => true`);
    await s.eval(`(() => { const i = document.querySelector('input[name=wzt-title]'); i.value = 'Хатха для абонемента (демо)'; i.dispatchEvent(new Event('input', { bubbles: true })); i.dispatchEvent(new Event('change', { bubbles: true })); })()`);
    const next = `() => [...document.querySelectorAll('button')].find(b => /^(Далі|Продовжити)$/.test(b.textContent.trim()) && b.getBoundingClientRect().width > 0)`;
    await s.clickWhere(next, 'next: when', 2500, `() => !document.querySelector('input[name=wzt-title]')`);
    const day = (n) => `() => [...document.querySelectorAll('button')].find(b => b.textContent.trim() === '${n}' && b.getBoundingClientRect().width > 0 && !b.disabled)`;
    await s.clickWhere(day(DAY_AHEAD), `add day ${DAY_AHEAD}`, 800, `() => true`);
    await s.clickWhere(next, 'next: where', 2500, `() => !/крок 2 з 5/.test(document.body.innerText)`);
    await s.clickWhere(`() => [...document.querySelectorAll('button,[role=radio]')].find(b => b.textContent.trim() === 'Офлайн' && b.getBoundingClientRect().width > 0)`, 'format: offline', 800, `() => true`);
    await s.eval(`(() => { const i = [...document.querySelectorAll('input[type=text],input:not([type])')].find(e => e.getBoundingClientRect().width > 0); i.value = 'Демо-зал, Київ'; i.dispatchEvent(new Event('input', { bubbles: true })); i.dispatchEvent(new Event('change', { bubbles: true })); })()`);
    await s.clickWhere(next, 'next: who', 2500, `() => !/крок 3 з 5/.test(document.body.innerText)`);
    await s.clickWhere(next, 'next: review', 2500, `() => !/крок 4 з 5/.test(document.body.innerText)`);
    fact('review', await text(s, 'body', 520));
    await s.clickWhere(`() => [...document.querySelectorAll('button')].find(b => b.textContent.trim() === 'Створити заняття' && b.getBoundingClientRect().width > 0)`, 'create the class', 4500, `() => !/крок 5 з 5/.test(document.body.innerText)`);
    await s.clickWhere(`() => [...document.querySelectorAll('a,button,[role=button],li,div')].filter(e => e.children.length < 6 && /Хатха для абонемента/.test(e.textContent) && e.getBoundingClientRect().width > 0).pop()`, 'open the class', 2500, `() => true`);
    await s.clickWhere(`() => [...document.querySelectorAll('button,a')].find(b => b.textContent.trim() === 'Змінити' && b.getBoundingClientRect().width > 0)`, 'open its edit page', 3000, `() => /edit/.test(location.pathname)`);
    const id = (await s.eval('location.pathname')).match(/events\/([0-9a-f-]{36})\/edit/);
    fact('class id found', !!id);
    require('fs').writeFileSync(require('path').join(a.outDir, 'slot-id.txt'), id ? id[1] : '');
  },

  // The student books it from the class page. The abonement is drawn at attendance (DEC-417 point 4), so the booking itself shows the class price on the spot.
  async book(s, a) {
    const id = require('fs').readFileSync(require('path').join(a.outDir, 'slot-id.txt'), 'utf8').trim();
    await s.goto(`/events/${id}/book`, { settle: 5000 });
    fact('class page', await text(s, 'body', 300));
    await s.clickWhere(`() => [...document.querySelectorAll('button,a')].find(b => b.textContent.trim() === 'Записатися' && b.getBoundingClientRect().width > 0)`, 'book', 4000, `() => !/^Записатися/.test(document.body.innerText.slice(0, 5))`);
    fact('after booking', await text(s, 'body', 200));
    await s.shot('book-1-done');
  },

  // The student's card at the teacher: «Наступне» is the booking, «Абонемент · лишилось N» is the abonement. Visits are drawn only when the class is marked «був» (FlowOS#12719).
  async card(s) {
    await s.goto('/practitioner/students', { settle: 4000 });
    const card = await s.eval(`[...new Set([...document.querySelectorAll('a')].map(x => x.getAttribute('href')).filter(h => h && /\\/practitioner\\/students\\/[0-9a-f-]{36}$/.test(h)))][${CARD_INDEX}]`);
    await s.goto(card, { settle: 3500 });
    fact('card', await text(s, 'body', 500));
    await s.shot('card-abonement-row');
  },
};

H.run(async () => {
  const a = H.args(['port', 'base', 'email', 'pass', 'outDir', 'vp', 'theme']);
  if (!steps[STEP]) throw new Error(`unknown step "${STEP}"; steps: ${Object.keys(steps).join(', ')}`);
  const s = await H.open({ ...a, mobile: true });
  await steps[STEP](s, a);
  s.close();
});
