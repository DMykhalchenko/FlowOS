// probe-6365-visitor-add.js — live-drive «Додати гостя без даних» BEFORE the start on a priced class
// (#6365, DEC-057 surrogate) and read what phase 3 does for the booking it makes: the amount and the
// payment keys, exactly as #6397 already proved for the phone door. Modeled on
// probe-6397-booking-phase-three.js, minus the phone/OTP phases this door skips entirely.
//
// Usage: node probe-6365-visitor-add.js <cdp-port> <base-url> <hostEmail> <hostPassword> <slotId> [label]
const fs = require('fs');
const { connect, setup, setDeviceMetrics, evaluate, nav, sleep, fillAndSubmitLogin, passDisciplinesGate } = require('./_cdp');

const [,, port, base, email, pass, slotId, label] = process.argv;
const visitorLabel = label || 'Проба Гість';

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
  fs.writeFileSync(`.tmp/p6365-${name}.png`, Buffer.from(r.data, 'base64'));
}

const dockKeys = send => evaluate(send, `[...document.querySelectorAll('button')].filter(b => b.offsetParent !== null).map(b => b.textContent.trim() + (b.disabled ? ' (disabled)' : '')).filter(t => t).join(' | ')`);

(async () => {
  const { send } = await connect(Number(port));
  await setup(send);
  await setDeviceMetrics(send, 390, 844, { mobile: true });

  await nav(send, `${base}/me/feed`);
  await sleep(1200);
  // The cookie banner overlays the sign-in dock's key at this viewport — dismiss it BEFORE the real
  // click fillAndSubmitLogin makes on the dock, or the click lands on the banner instead.
  console.log('cookie banner:', await clickWhere(send, byText('/Відхилити необов/')));
  await sleep(500);
  console.log('login:', await fillAndSubmitLogin(send, email, pass));
  await sleep(1200);
  await passDisciplinesGate(send);

  await nav(send, `${base}/me/event/${slotId}`);
  await sleep(1500);
  console.log('cookie banner:', await clickWhere(send, byText('/Відхилити необов/')));
  await sleep(600);
  console.log('add participant:', await clickWhere(send, byText('/Додати учасника/')));
  await sleep(800);

  // Both doors render in the step body; the visitor door is the SECOND .ev-phone-line, below the phone one.
  console.log('phone-line count:', await evaluate(send, `document.querySelectorAll('.ev-phone-line').length`));
  console.log('visitor line:', await clickWhere(send, `() => document.querySelectorAll('.ev-phone-line')[1]`));
  await sleep(800);

  // Nothing personal is asked — only the optional label field, no phone/name/code input anywhere.
  console.log('inputs on the visitor step:', await evaluate(send, `[...document.querySelectorAll('input')].map(i => i.name + ':' + i.type).join(', ')`));
  await shot(send, '0-visitor-step');

  console.log('label fill:', await fill(send, 'va-label', visitorLabel));
  await sleep(300);
  console.log('confirm:', await clickWhere(send, byText('/^Додати$/')));

  // The booking's order is written by the outbox (a few-second drain), so phase 3 fills in shortly after the add.
  for (let i = 0; i < 30 && !(await evaluate(send, `!!document.querySelector('input[name="wi-amount"], .ev-phone-error')`)); i++)
    await sleep(500);
  await shot(send, '1-phase-three');

  console.log('added name shown:', await evaluate(send, `document.querySelector('.ev-phone-done')?.innerText ?? '(none yet)'`));
  console.log('amount field:', await evaluate(send, `document.querySelector('input[name="wi-amount"]')?.value ?? 'NO AMOUNT FIELD'`));
  console.log('step text:', await evaluate(send, `document.querySelector('.ev-step')?.innerText ?? 'NO STEP'`));
  console.log('buttons:', await dockKeys(send));
  process.exit(0);
})().catch(e => { console.error('FATAL:', e.message); process.exit(1); });
