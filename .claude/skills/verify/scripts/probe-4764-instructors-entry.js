// probe-4764-instructors-entry.js — one-off verification for #4764: instructors have their own entry point.
// Logs in as a demo host, then at 390px and 1440px, with REAL CDP mouse clicks:
//   1. /admin/settings?active=instructors — the «Інструктори» ring tab is there and ACTIVE; REAL-click its
//      AssistRow; assert it landed on /practitioner/instructors.
//   2. REAL-click «Додати» on the roster; assert /practitioner/instructors/new; REAL-click «Скасувати» in
//      the dock; assert it went back to the ROSTER (was /practitioner/venues).
//   3. /practitioner/venues — positive half: the page rendered (h1 + «Додати»); absence half: no control that
//      leads to /practitioner/instructors and no «Інструктори» text anywhere in the shell.
const { connect, setup, nav, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics, sleep } = require('./_cdp');

const port = process.argv[2] || '9222';
const base = process.argv[3] || 'http://host.containers.internal:5000';
const email = process.argv[4] || 's7.host@demo.flowos.ua';
const pass = process.argv[5] || 'Demo!S7#2026';

const fail = m => { throw new Error(m); };
const expect = (cond, m) => { if (!cond) fail(m); console.log('  ok  ', m); };
const path = send => evaluate(send, 'location.pathname');
const buttonIndex = (send, text) => evaluate(send,
  `[...document.querySelectorAll('button')].findIndex(b => b.textContent.trim() === ${JSON.stringify(text)})`);

(async () => {
  const { send } = await connect(port);
  await setup(send, { dom: false });
  await nav(send, `${base}/me/feed`);
  console.log('login:', await fillAndSubmitLogin(send, email, pass));
  await sleep(1500);

  for (const [w, h] of [[390, 844], [1440, 900]]) {
    console.log(`\n== ${w}x${h}`);
    await setDeviceMetrics(send, w, h, { mobile: w < 700 });

    await nav(send, `${base}/admin/settings?active=instructors`);
    const tab = await evaluate(send, `JSON.stringify([...document.querySelectorAll('[role=tab]')].map(t => ({t: t.textContent.trim(), sel: t.getAttribute('aria-selected')})))`);
    const tabs = JSON.parse(tab);
    console.log('  tabs:', tabs.map(x => x.t + (x.sel === 'true' ? '*' : '')).join(' | '));
    expect(tabs.some(x => x.t === 'Інструктори' && x.sel === 'true'), 'ring has «Інструктори» and it is the active tab');
    expect(tabs.findIndex(x => x.t === 'Простори') + 1 === tabs.findIndex(x => x.t === 'Інструктори'), '«Інструктори» sits directly after «Простори»');

    await clickSelector(send, 'a[href="/practitioner/instructors"]');
    await sleep(2500);
    expect(await path(send) === '/practitioner/instructors', 'REAL click on the row landed on /practitioner/instructors');

    await clickSelector(send, '.ins-add');
    await sleep(2500);
    expect(await path(send) === '/practitioner/instructors/new', 'REAL click «Додати» landed on /practitioner/instructors/new');

    const idx = await buttonIndex(send, 'Скасувати');
    expect(idx >= 0, 'dock carries a «Скасувати» key');
    await clickSelector(send, 'button', idx);
    await sleep(2500);
    expect(await path(send) === '/practitioner/instructors', 'REAL click «Скасувати» went back to the roster, not to venues');

    await nav(send, `${base}/practitioner/venues`);
    const v = JSON.parse(await evaluate(send, `JSON.stringify({
      path: location.pathname,
      h1: document.querySelector('h1')?.textContent.trim() ?? null,
      add: !!document.querySelector('.ven-add'),
      toInstructors: !!document.querySelector('a[href*="/practitioner/instructors"]'),
      mentions: document.body.innerText.includes('Інструктори'),
    })`));
    expect(v.path === '/practitioner/venues' && !!v.h1 && v.add, 'venues rendered (h1 + «Додати») — the positive half');
    expect(!v.toInstructors && !v.mentions, 'venues has no link to, and no mention of, «Інструктори»');
  }
  console.log('\nALL PASS');
  process.exit(0);
})().catch(e => { console.error('FAIL', e.message); process.exit(1); });
