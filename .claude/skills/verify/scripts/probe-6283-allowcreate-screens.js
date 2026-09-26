// probe-6283-allowcreate-screens.js — self-review screenshot for #6283's fix (AllowCreate gate on
// FlowClientPicker): drives EventDetail's add-participant picker to the inline create-form state
// and shoots ONE viewport/theme combination (call once per combination, fresh CDP target each time
// — mirrors cdpshot.js's own single-shot-per-process model rather than looping in one connection).
// Usage: node probe-6283-allowcreate-screens.js <cdp-port> <base-url> <hostEmail> <hostPassword> <slotId> <outPath> <W>x<H> <light|dark>
const fs = require('fs');
const { connect, setup, setDeviceMetrics, evaluate, nav, sleep, fillAndSubmitLogin, passDisciplinesGate, setTheme } = require('./_cdp');

const [,, port, base, email, pass, slotId, outPath, vp, theme] = process.argv;
const [W, H] = vp.split('x').map(Number);

async function realClick(send, x, y) {
  await send('Input.dispatchMouseEvent', { type: 'mouseMoved', x, y });
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
  await sleep(80);
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
}

async function clickByText(send, re) {
  const c = await evaluate(send, `(() => {
    const btns = [...document.querySelectorAll('button')].filter(b => b.offsetParent !== null);
    const b = btns.find(x => ${re}.test(x.textContent));
    if (!b) return '';
    b.scrollIntoView({block: 'center', inline: 'center'});
    const r = b.getBoundingClientRect();
    return JSON.stringify({x: r.left+r.width/2, y: r.top+r.height/2});
  })()`);
  if (!c) return false;
  await sleep(150);
  const { x, y } = JSON.parse(c);
  await realClick(send, x, y);
  return true;
}

async function clickBySelector(send, selector) {
  const c = await evaluate(send, `(() => {
    const b = document.querySelector(${JSON.stringify(selector)});
    if (!b || b.offsetParent === null) return '';
    b.scrollIntoView({block: 'center', inline: 'center'});
    const r = b.getBoundingClientRect();
    return JSON.stringify({x: r.left+r.width/2, y: r.top+r.height/2});
  })()`);
  if (!c) return false;
  await sleep(150);
  const { x, y } = JSON.parse(c);
  await realClick(send, x, y);
  return true;
}

async function clickByDkAct(send, re) {
  const c = await evaluate(send, `(() => {
    const b = [...document.querySelectorAll('button.dk-act')].find(x => ${re}.test(x.textContent));
    if (!b) return '';
    b.scrollIntoView({block: 'center', inline: 'center'});
    const r = b.getBoundingClientRect();
    return JSON.stringify({x: r.left+r.width/2, y: r.top+r.height/2});
  })()`);
  if (!c) return false;
  await sleep(150);
  const { x, y } = JSON.parse(c);
  await realClick(send, x, y);
  return true;
}

async function fillInput(send, name, value) {
  return evaluate(send, `(() => {
    const input = document.querySelector('input[name="${name}"]');
    if (!input) return 'NO_INPUT';
    const setter = Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value').set;
    setter.call(input, ${JSON.stringify(value)});
    input.dispatchEvent(new Event('input', {bubbles:true}));
    return 'OK';
  })()`);
}

(async () => {
  const { send } = await connect(Number(port));
  await setup(send);
  await setDeviceMetrics(send, W, H, { mobile: W < 700 });
  await setTheme(send, base, theme);

  await nav(send, `${base}/me/feed`);
  console.log('login:', await fillAndSubmitLogin(send, email, pass));
  await sleep(800);
  await passDisciplinesGate(send);

  await nav(send, `${base}/me/event/${slotId}`);
  await sleep(1200);
  console.log('cookie accept:', await clickByText(send, '/Прийняти всі/'));
  await sleep(300);
  // Desktop renders the trigger as a dock key (button.dk-act); mobile as the inline .fp-add — try
  // both, whichever exists at this viewport.
  const addTapped = (await clickBySelector(send, '.fp-add'))
    || (await clickByDkAct(send, '/Додати учасника/'));
  console.log('add-participant tap:', addTapped);
  await sleep(600);
  console.log('search fill:', await fillInput(send, 'client-picker-search', 'zzz-no-such-client-zzz'));
  await sleep(300);
  console.log('search tap:', await clickByText(send, '/Пошук/'));
  await sleep(1800);
  console.log('body has no-match:', await evaluate(send, `document.body.innerText.includes('Клієнтів не знайдено')`));
  console.log('create trigger tap:', await clickByText(send, '/Створити нову людину/'));
  await sleep(500);
  console.log('first name fill:', await fillInput(send, 'client-picker-create-first-name', 'Тарас'));
  console.log('last name fill:', await fillInput(send, 'client-picker-create-last-name', 'Бульба'));
  await sleep(300);

  const r = await send('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(outPath, Buffer.from(r.data, 'base64'));
  console.log('captured', outPath);
})().catch(e => { console.error('FATAL:', e.message); process.exit(1); });
