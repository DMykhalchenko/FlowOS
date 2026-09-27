// probe-6397-booking-phase-three.js — live-drive «Додати за номером телефону» BEFORE the start on a priced
// class and read what phase 3 does for the booking it makes (#6397): the amount, the payment keys, and — when
// asked — «Готівкою» actually recorded.
//
// The code the person would say aloud is read from the LOCAL dev database (platform.phone_verification_codes, via
// `podman exec flowos_db_1 psql`). The send must still succeed: point TurboSms__BaseUrl at a local stub that answers
// {"response_code":801}. Local only — never aim this at a stand holding real people.
//
// Usage: node probe-6397-booking-phase-three.js <cdp-port> <base-url> <hostEmail> <hostPassword> <slotId> <phone> [cash]
const fs = require('fs');
const { connect, setup, setDeviceMetrics, evaluate, nav, sleep, fillAndSubmitLogin, passDisciplinesGate } = require('./_cdp');

const [,, port, base, email, pass, slotId, phone, cash] = process.argv;

const latestCode = () => require('child_process').execFileSync('podman', ['exec', 'flowos_db_1', 'psql', '-U', 'flowos', '-d', 'flowos', '-Atc',
  `select code from platform.phone_verification_codes where phone = '${phone.replace(/[^+0-9]/g, '')}' and consumed_at_utc is null order by created_at_utc desc limit 1`]).toString().trim();

async function realClick(send, x, y) {
  await send('Input.dispatchMouseEvent', { type: 'mouseMoved', x, y });
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
  await sleep(80);
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
}

async function clickWhere(send, finder) {
  const c = await evaluate(send, `(() => {
    const b = (${finder})();
    if (!b) return '';
    b.scrollIntoView({block: 'center', inline: 'center'});
    const r = b.getBoundingClientRect();
    return JSON.stringify({x: r.left+r.width/2, y: r.top+r.height/2, text: b.textContent.trim()});
  })()`);
  if (!c) return null;
  await sleep(150);
  const { x, y, text } = JSON.parse(c);
  await realClick(send, x, y);
  return text;
}

const byText = re => `() => [...document.querySelectorAll('button')].filter(b => b.offsetParent !== null && !b.disabled).find(x => ${re}.test(x.textContent))`;

async function fill(send, name, value) {
  return evaluate(send, `(() => {
    const input = document.querySelector('input[name="${name}"]');
    if (!input) return 'NO_INPUT';
    const setter = Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value').set;
    setter.call(input, ${JSON.stringify(value)});
    input.dispatchEvent(new Event('input', {bubbles:true}));
    input.dispatchEvent(new Event('change', {bubbles:true}));
    return 'OK';
  })()`);
}

async function shot(send, name) {
  const r = await send('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(`.tmp/p6397-${name}.png`, Buffer.from(r.data, 'base64'));
}

const dockKeys = send => evaluate(send, `[...document.querySelectorAll('button')].filter(b => b.offsetParent !== null).map(b => b.textContent.trim() + (b.disabled ? ' (disabled)' : '')).filter(t => t).join(' | ')`);

(async () => {
  const { send } = await connect(Number(port));
  await setup(send);
  await setDeviceMetrics(send, 390, 844, { mobile: true });

  await nav(send, `${base}/me/feed`);
  console.log('login:', await fillAndSubmitLogin(send, email, pass));
  await sleep(1200);
  await passDisciplinesGate(send);

  await nav(send, `${base}/me/event/${slotId}`);
  await sleep(1500);
  // The consent banner sits over the bottom third, where the phone line lands — decline the optional ones first.
  console.log('cookie banner:', await clickWhere(send, byText('/Відхилити необов/')));
  await sleep(600);
  console.log('add participant:', await clickWhere(send, byText('/Додати учасника/')));
  await sleep(800);
  console.log('phone line:', await clickWhere(send, `() => document.querySelector('.ev-phone-line')`));
  await sleep(1500);
  console.log('inputs:', await evaluate(send, `[...document.querySelectorAll('input')].map(i => i.name + ':' + i.type).join(', ')`));
  await shot(send, '0-phone-step');

  console.log('phone fill:', await fill(send, 'pa-phone', phone));
  await sleep(400);
  console.log('send code:', await clickWhere(send, byText('/Надіслати код/')));
  await sleep(2000);
  console.log('error after send:', await evaluate(send, `document.querySelector('.ev-phone-error')?.innerText ?? '(none)'`));
  const code = latestCode();
  console.log('code read from the dev DB:', code ? 'yes' : 'NO');
  if (!code) throw new Error('no code');

  await fill(send, 'pa-name', 'Оплата Перевірка');
  console.log('code fill:', await fill(send, 'pa-code', code));
  await sleep(400);
  console.log('confirm:', await clickWhere(send, byText('/Підтвердити/')));
  await sleep(800);
  console.log('while the order drains:', await evaluate(send, `document.querySelector('.ev-step')?.innerText ?? 'NO STEP'`));
  // The booking's order is written by the outbox (a 5 s drain), so phase 3 fills in a few seconds after the add.
  for (let i = 0; i < 30 && !(await evaluate(send, `!!document.querySelector('input[name="wi-amount"], .ev-phone-error')`)); i++)
    await sleep(500);
  await shot(send, '1-phase-three');

  const amount = await evaluate(send, `document.querySelector('input[name="wi-amount"]')?.value ?? 'NO AMOUNT FIELD'`);
  console.log('amount field:', amount);
  console.log('step text:', await evaluate(send, `document.querySelector('.ev-step')?.innerText ?? 'NO STEP'`));
  console.log('buttons:', await dockKeys(send));

  if (cash === 'cash') {
    console.log('cash:', await clickWhere(send, byText('/Готівкою/')));
    await sleep(2500);
    await shot(send, '2-after-cash');
    console.log('step text after cash:', await evaluate(send, `document.querySelector('.ev-step')?.innerText ?? 'NO STEP'`));
    console.log('error:', await evaluate(send, `document.querySelector('.ev-phone-error')?.innerText ?? '(none)'`));
  }
  process.exit(0);
})().catch(e => { console.error('FATAL:', e.message); process.exit(1); });
