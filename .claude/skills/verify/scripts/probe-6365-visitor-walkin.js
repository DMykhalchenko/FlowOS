// probe-6365-visitor-walkin.js — live-drive «Додати гостя без даних» FROM THE START, on the conduct
// roster (#6365, DEC-057 surrogate): attaches a walk-in via AddAnonymousVisitorWalkInAsync and reads
// what phase 3 does for it. Companion to probe-6365-visitor-add.js (the before-start booking door).
//
// Usage: node probe-6365-visitor-walkin.js <cdp-port> <base-url> <hostEmail> <hostPassword> <slotId> [label]
const fs = require('fs');
const { connect, setup, setDeviceMetrics, evaluate, nav, sleep, fillAndSubmitLogin, passDisciplinesGate } = require('./_cdp');

const [,, port, base, email, pass, slotId, label] = process.argv;
const visitorLabel = label || 'Проба Гість 2';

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
  fs.writeFileSync(`.tmp/p6365-walkin-${name}.png`, Buffer.from(r.data, 'base64'));
}

const dockKeys = send => evaluate(send, `[...document.querySelectorAll('button')].filter(b => b.offsetParent !== null).map(b => b.textContent.trim() + (b.disabled ? ' (disabled)' : '')).filter(t => t).join(' | ')`);

(async () => {
  const { send } = await connect(Number(port));
  await setup(send);
  await setDeviceMetrics(send, 390, 844, { mobile: true });

  await nav(send, `${base}/me/feed`);
  await sleep(1200);
  console.log('cookie banner:', await clickWhere(send, byText('/Відхилити необов/')));
  await sleep(500);
  console.log('login:', await fillAndSubmitLogin(send, email, pass));
  await sleep(1200);
  await passDisciplinesGate(send);

  await nav(send, `${base}/me/event/${slotId}`);
  await sleep(1500);
  console.log('cookie banner 2:', await clickWhere(send, byText('/Відхилити необов/')));
  await sleep(600);
  console.log('run the class:', await clickWhere(send, byText('/Провести/')));
  await sleep(1200);
  await shot(send, '0-roster');

  console.log('phone-line count:', await evaluate(send, `document.querySelectorAll('.ev-phone-line').length`));
  console.log('visitor line:', await clickWhere(send, `() => document.querySelectorAll('.ev-phone-line')[1]`));
  await sleep(800);
  console.log('inputs on the visitor step:', await evaluate(send, `[...document.querySelectorAll('input')].map(i => i.name + ':' + i.type).join(', ')`));

  console.log('label fill:', await fill(send, 'va-label', visitorLabel));
  await sleep(300);
  console.log('confirm:', await clickWhere(send, byText('/^Додати$/')));
  await sleep(1500);
  await shot(send, '1-added');

  console.log('added name shown:', await evaluate(send, `document.querySelector('.ev-phone-done')?.innerText ?? '(none yet)'`));
  console.log('step text:', await evaluate(send, `document.querySelector('.ev-step')?.innerText ?? 'NO STEP'`));
  console.log('buttons:', await dockKeys(send));
  console.log('error:', await evaluate(send, `document.querySelector('.ev-phone-error')?.innerText ?? '(none)'`));

  console.log('back to roster:', await clickWhere(send, byText('/^Готово$/')));
  await sleep(1000);
  console.log('roster now shows:', await evaluate(send, `[...document.querySelectorAll('.ev-roster-name')].map(n=>n.textContent.trim()).join(' | ')`));
  await shot(send, '2-roster-after');
  process.exit(0);
})().catch(e => { console.error('FATAL:', e.message); process.exit(1); });
