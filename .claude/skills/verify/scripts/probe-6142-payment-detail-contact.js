// SPDX-License-Identifier: Apache-2.0
// #6142 — PaymentDetail's contact reach (tel/mailto/CRM-link), live: creates a real CRM client with
// phone+email, records a real payment for them, opens the payment, and verifies the reach row against
// a live database. Usage: node probe-6142-payment-detail-contact.js <cdpPort> <baseUrl> <email> <password> <outDir>
const { connect, setup, nav, evaluate, sleep, fillAndSubmitLogin, passDisciplinesGate,
        isDisciplinesGateActive, setDeviceMetrics } = require('./_cdp.js');
const fs = require('fs');

const [, , port, base, email, password, out] = process.argv;

const center = text => `(() => {
  const els = [...document.querySelectorAll('button,a,[role=button],span,div,.dk,.dock *,.cc-ak')]
    .filter(e => e.offsetParent !== null && e.textContent.trim() === ${JSON.stringify(text)});
  const e = els[els.length - 1]; if (!e) return null;
  const r = e.getBoundingClientRect(); return JSON.stringify({x: r.x + r.width/2, y: r.y + r.height/2});
})()`;

const byClassText = (cls, text) => `(() => {
  const els = [...document.querySelectorAll('${cls}')]
    .filter(e => e.offsetParent !== null && e.textContent.includes(${JSON.stringify(text)}));
  const e = els[0]; if (!e) return null;
  const r = e.getBoundingClientRect(); return JSON.stringify({x: r.x + r.width/2, y: r.y + r.height/2});
})()`;

async function realClick(cdp, expr) {
  const c = await evaluate(cdp, expr);
  if (!c) return false;
  const { x, y } = JSON.parse(c);
  for (const type of ['mousePressed', 'mouseReleased'])
    await cdp('Input.dispatchMouseEvent', { type, x, y, button: 'left', clickCount: 1 });
  return true;
}

async function setInput(cdp, selector, value) {
  await evaluate(cdp, `(() => {
    const el = document.querySelector(${JSON.stringify(selector)});
    if (!el) return 'MISSING';
    const proto = Object.getPrototypeOf(el);
    const setter = Object.getOwnPropertyDescriptor(proto, 'value').set;
    setter.call(el, ${JSON.stringify(value)});
    el.dispatchEvent(new Event('input', { bubbles: true }));
    el.dispatchEvent(new Event('change', { bubbles: true }));
    return 'OK';
  })()`);
}

const shot = async (cdp, name) => fs.writeFileSync(`${out}/${name}.png`,
  Buffer.from((await cdp('Page.captureScreenshot', { format: 'png' })).data, 'base64'));

(async () => {
  const { send: cdp } = await connect(port);
  await setup(cdp);
  await setDeviceMetrics(cdp, 390, 844);
  await nav(cdp, `${base}/account/sign-in`);
  await fillAndSubmitLogin(cdp, email, password);
  await sleep(1500);
  if (await isDisciplinesGateActive(cdp)) await passDisciplinesGate(cdp);

  // 1) create a CRM client with phone + email
  const stamp = Date.now();
  const firstName = 'ТестКонтакт';
  const lastName = `${stamp}`;
  const clientEmail = `contact-${stamp}@example.test`;
  const clientPhone = '+380671234567';

  await nav(cdp, `${base}/admin/crm/new`, 3000);
  console.log('create-client form present:', await evaluate(cdp, `!!document.querySelector('input[name="first-name"]')`));
  await setInput(cdp, 'input[name="first-name"]', firstName);
  await setInput(cdp, 'input[name="last-name"]', lastName);
  await setInput(cdp, 'input[name="email"]', clientEmail);
  await setInput(cdp, 'input[name="phone"]', clientPhone);
  await sleep(300);
  console.log('clicked Створити:', await realClick(cdp, center('Створити')));
  await sleep(2000);
  console.log('after-create url:', await evaluate(cdp, `location.pathname`));

  // 2) the create redirected straight into the «Клієнти» feed cell with the new client at the top —
  //    open it directly rather than resolving its id separately.
  console.log('dismissed cookie banner:', await realClick(cdp, byClassText('button', "Прийняти всі")));
  await sleep(300);
  console.log('opened client row:', await realClick(cdp, byClassText('.fc-open, .fd-item, [class*="row"]', lastName)));
  await sleep(1200);
  await shot(cdp, '01-client-card');

  // 3) «Оплата» action → RecordPaymentSheet with this client PRESET (no picker needed)
  console.log('clicked Оплата:', await realClick(cdp, center('Оплата')));
  await sleep(1200);
  await shot(cdp, '02-record-payment-sheet');

  const desc = `Тестовий платіж #6142 ${stamp}`;
  await setInput(cdp, 'input[name="pay-desc"]', desc);
  await setInput(cdp, 'input[name="pay-amount"]', '250');
  await sleep(500);
  // the passkey nudge can pop up over the sheet at this point and eat clicks meant for it — dismiss first.
  console.log('dismissed passkey nudge:', await realClick(cdp, center('Не зараз')));
  await sleep(500);
  console.log('selected cash method:', await realClick(cdp, byClassText('.rps-opt', 'Готівка')));
  await sleep(500);
  await shot(cdp, '03-record-payment-filled');
  console.log('cash method now on:', await evaluate(cdp, `!!document.querySelector('.rps-opt--on')`));

  console.log('clicked Зафіксувати:', await realClick(cdp, center('Зафіксувати')));
  await sleep(2000);
  console.log('after-record url:', await evaluate(cdp, `location.pathname + location.search`));
  await shot(cdp, '04-after-record');

  // 4) open «Оплати» group and drill into the new pending payment row
  await nav(cdp, `${base}/me/feed?group=payments`, 2500);
  console.log('opened pending payment row:', await realClick(cdp, byClassText('.fc-open, .fd-item, [class*="row"]', desc)));
  await sleep(1200);
  console.log('pd-hero present:', await evaluate(cdp, `!!document.querySelector('.pd-hero')`));
  console.log('pd-reach present:', await evaluate(cdp, `!!document.querySelector('.pd-reach')`));
  await shot(cdp, '05-payment-detail-390-light');

  const reachHrefs = await evaluate(cdp, `JSON.stringify([...document.querySelectorAll('.pd-reach-btn')].map(a => a.getAttribute('href')))`);
  console.log('pd-reach-btn hrefs:', reachHrefs);

  // desktop + dark theme
  await setDeviceMetrics(cdp, 1440, 900);
  await sleep(300);
  await shot(cdp, '06-payment-detail-1440-light');
  await evaluate(cdp, `document.documentElement.setAttribute('data-theme','dark')`);
  await sleep(300);
  await shot(cdp, '07-payment-detail-1440-dark');
  await setDeviceMetrics(cdp, 390, 844);
  await sleep(300);
  await shot(cdp, '08-payment-detail-390-dark');

  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
