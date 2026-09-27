// probe-6396-desk-remainder.js — live-drive phase 3 on a priced class, take PART of the price in cash, then the rest
// in cash again, and read the ledger rows that produced (#6396, DEC-150). Before DEC-150 the second «Готівкою» was
// not offered at all; now it must be, and the second row must carry ":desk:1" on the same order.
//
// Same stand as probe-6397-booking-phase-three.js: the phone code is read from the LOCAL dev database, and the send
// needs TurboSms__BaseUrl pointed at a local stub answering {"response_code":801}. Local only — never aim this at a
// stand holding real people.
//
// Usage: node probe-6396-desk-remainder.js <cdp-port> <base-url> <hostEmail> <hostPassword> <slotId> <phone> <firstUah>
const fs = require('fs');
const { execFileSync } = require('child_process');
const { connect, setup, setDeviceMetrics, evaluate, nav, sleep, fillAndSubmitLogin, passDisciplinesGate } = require('./_cdp');

const [,, port, base, email, pass, slotId, phone, firstUah] = process.argv;

const psql = sql => execFileSync('podman', ['exec', 'flowos_db_1', 'psql', '-U', 'flowos', '-d', 'flowos', '-Atc', sql]).toString().trim();
const latestCode = () => psql(`select code from platform.phone_verification_codes where phone = '${phone.replace(/[^+0-9]/g, '')}' and consumed_at_utc is null order by created_at_utc desc limit 1`);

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
  fs.writeFileSync(`.tmp/p6396-${name}.png`, Buffer.from(r.data, 'base64'));
}

const buttons = send => evaluate(send, `[...document.querySelectorAll('button')].filter(b => b.offsetParent !== null).map(b => b.textContent.trim() + (b.disabled ? ' (disabled)' : '')).filter(t => t).join(' | ')`);
const stepText = send => evaluate(send, `document.querySelector('.ev-step')?.innerText ?? 'NO STEP'`);
const errorText = send => evaluate(send, `document.querySelector('.ev-phone-error')?.innerText ?? '(none)'`);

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
  console.log('cookie banner:', await clickWhere(send, byText('/Відхилити необов/')));
  await sleep(600);
  console.log('add participant:', await clickWhere(send, byText('/Додати учасника/')));
  await sleep(800);
  console.log('phone line:', await clickWhere(send, `() => document.querySelector('.ev-phone-line')`));
  await sleep(1500);

  console.log('phone fill:', await fill(send, 'pa-phone', phone));
  await sleep(400);
  console.log('send code:', await clickWhere(send, byText('/Надіслати код/')));
  await sleep(2000);
  const code = latestCode();
  console.log('code read from the dev DB:', code ? 'yes' : 'NO');
  if (!code) throw new Error('no code');

  await fill(send, 'pa-name', 'Решта Готівкою');
  await fill(send, 'pa-code', code);
  await sleep(400);
  console.log('confirm:', await clickWhere(send, byText('/Підтвердити/')));
  for (let i = 0; i < 30 && !(await evaluate(send, `!!document.querySelector('input[name="wi-amount"], .ev-phone-error')`)); i++)
    await sleep(500);

  console.log('amount prefilled:', await evaluate(send, `document.querySelector('input[name="wi-amount"]')?.value ?? 'NO AMOUNT FIELD'`));
  console.log('amount fill (part):', await fill(send, 'wi-amount', firstUah));
  await sleep(400);
  console.log('buttons before 1st cash:', await buttons(send));
  console.log('1st cash:', await clickWhere(send, byText('/Готівкою/')));
  await sleep(2500);
  await shot(send, '1-after-partial-cash');
  console.log('step after 1st cash:', await stepText(send));
  console.log('error:', await errorText(send));
  console.log('amount prefilled with the rest:', await evaluate(send, `document.querySelector('input[name="wi-amount"]')?.value ?? 'NO AMOUNT FIELD'`));
  const before2nd = await buttons(send);
  console.log('buttons before 2nd cash:', before2nd);

  console.log('2nd cash:', await clickWhere(send, byText('/Готівкою/')));
  await sleep(2500);
  await shot(send, '2-after-rest-in-cash');
  console.log('step after 2nd cash:', await stepText(send));
  console.log('error:', await errorText(send));

  // The ledger, read back from the database the app wrote: the cash rows (kind 1 = SettlementKind.Cash) of the last
  // few minutes, oldest first, with the order each landed on — both must name the same order.
  console.log('ledger rows (ref | order | status | kopecks):\n' + psql(`select provider_order_ref, order_id, status, amount_kopecks
    from payments.payments where created_at > now() - interval '5 minutes' and kind = 1 order by created_at`));
  process.exit(0);
})().catch(e => { console.error('FATAL:', e.message); process.exit(1); });
