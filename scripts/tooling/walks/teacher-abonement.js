// SPDX-License-Identifier: Apache-2.0
// #12666 — the teacher-abonement path on a stand, one STEP per run (each step signs in as the account it needs).
// Repeatable: it uses only the seeded demo accounts (invented names, no real people) and the product's own screens.
//
//   cookie=$(pwsh scripts/tooling/stand-session.ps1 -BaseUrl <stand> -Email <account>)   # one cookie per step
//   node scripts/tooling/walks/teacher-abonement.js <step> <cdpPort> <baseUrl> '' '' <outDir> 390x844 light "$cookie"
//
// Steps (account in brackets): invite [teacher] -> accept <inviteLink> [student] -> sell [teacher] -> pay [teacher]
//   -> book [student] -> card [teacher]. Every step prints `FACT <name>: <value>` lines and shoots its screens.
// What it does NOT do: mark anybody «був» or close a class (FlowOS#12719 — a class with no studio cannot be conducted yet).
const H = require('../../../.claude/skills/verify/scripts/_harness');

const STEP = process.argv[2];
process.argv.splice(2, 1);
const fact = (name, value) => console.log(`FACT ${name}: ${value}`);
const text = (s, sel = 'body', n = 700) => s.eval(`(document.querySelector(${JSON.stringify(sel)})||document.body).innerText.replace(/\\n+/g,' | ').slice(0,${n})`);
const dock = (label) => `() => [...document.querySelectorAll('.dock-wrap button, .ar-key')].find(b => (b.getAttribute('aria-label')||b.textContent).trim() === ${JSON.stringify(label)})`;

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
};

H.run(async () => {
  const a = H.args(['port', 'base', 'email', 'pass', 'outDir', 'vp', 'theme']);
  if (!steps[STEP]) throw new Error(`unknown step "${STEP}"; steps: ${Object.keys(steps).join(', ')}`);
  const s = await H.open({ ...a, mobile: true });
  await steps[STEP](s, a);
  s.close();
});
