// probe-6245-inline-create.js — live-drive the EventDetail add-participant picker's inline
// create-new-person affordance (#6245): search for a nonexistent client, click «Створити нову
// людину», fill first/last name only (per #6123's minimal-contact rule), submit, confirm the new
// participant is booked, then remove the row and confirm the booking is cancelled.
//
// Usage: node probe-6245-inline-create.js <cdp-port> <base-url> <hostEmail> <hostPassword> <slotId>
const { connect, setup, setDeviceMetrics, evaluate, nav, sleep, fillAndSubmitLogin, passDisciplinesGate } = require('./_cdp');

const [,, port, base, email, pass, slotId] = process.argv;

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
    return JSON.stringify({x: r.left+r.width/2, y: r.top+r.height/2, text: b.textContent.trim()});
  })()`);
  if (!c) return null;
  await sleep(150);
  const { x, y, text } = JSON.parse(c);
  await realClick(send, x, y);
  return text;
}

async function fillInput(send, name, value) {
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
  require('fs').writeFileSync(`.tmp/ic-${name}.png`, Buffer.from(r.data, 'base64'));
}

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
  await shot(send, '1-open');

  // The cookie-consent banner sits fixed over the bottom of the viewport and INTERCEPTS a real CDP
  // mouse click at the coordinates of whatever it overlaps — every later click below still "finds"
  // its button by text and reports a tap, but the physical click lands on the banner instead, so
  // nothing downstream ever fires. Dismiss it before touching anything else.
  const cookieTap = await clickByText(send, '/Прийняти всі/');
  console.log('cookie-consent accept tap:', cookieTap);
  await sleep(400);

  const addTap = await clickByText(send, '/Додати учасника/');
  console.log('add-participant dock tap:', addTap);
  await sleep(800);
  await shot(send, '2-picker-open');
  // EventDetail's OpenAddParticipantFromDock sets _addParticipantPickerOpen=true directly — the
  // picker is already visible from the dock tap, unlike CreateSlotPage's own toggled trigger.

  // Search a query that matches nobody — the no-match branch is what carries EmptyActions.
  console.log('search field fill:', await fillInput(send, 'client-picker-search', 'zzz-no-such-client-zzz'));
  await sleep(400);
  const searchTap = await clickByText(send, '/Пошук/');
  console.log('search tap:', searchTap);
  await sleep(1200);
  await shot(send, '3-no-match');
  console.log('body after search:\n', (await evaluate(send, `document.body.innerText.slice(0,1200)`)));

  const createTap = await clickByText(send, '/Створити нову людину/');
  console.log('create-new-person trigger tap:', createTap);
  await sleep(600);
  await shot(send, '4-create-form');

  console.log('first-name fill:', await fillInput(send, 'client-picker-create-first-name', 'Тарас'));
  console.log('last-name fill:', await fillInput(send, 'client-picker-create-last-name', 'Бульба'));
  await sleep(300);
  await shot(send, '5-form-filled');

  // Submit via the form's own submit button (ButtonType.Submit) — first/last name only, no
  // email/phone, proving #6123's name-only floor end to end against the live domain command.
  const submitTap = await clickByText(send, '/Створити нову людину/');
  console.log('create submit tap:', submitTap);
  await sleep(2000);
  await shot(send, '6-after-create');

  const afterCreateBody = await evaluate(send, `document.body.innerText.slice(0,1500)`);
  console.log('body after create:\n', afterCreateBody);
  console.log('BOOKED CHECK (Тарас present):', afterCreateBody.includes('Тарас'));

  const reconnecting = await evaluate(send, `!!document.querySelector('.components-reconnect-modal, .blazor-error-boundary')`);
  console.log('error/reconnect overlay after create:', reconnecting);

  // .fp-remove has no text content (icon button) — click by selector, not by text.
  const removeClick = await evaluate(send, `(() => {
    const btn = document.querySelector('.fp-remove');
    if (!btn) return 'NO_REMOVE_BUTTON';
    btn.scrollIntoView({block:'center'});
    const r = btn.getBoundingClientRect();
    return JSON.stringify({x: r.left+r.width/2, y: r.top+r.height/2});
  })()`);
  console.log('remove button locate:', removeClick);
  if (removeClick && removeClick !== 'NO_REMOVE_BUTTON') {
    const { x, y } = JSON.parse(removeClick);
    await realClick(send, x, y);
  }
  await sleep(1500);
  await shot(send, '7-after-remove');

  const afterRemoveBody = await evaluate(send, `document.body.innerText.slice(0,1500)`);
  console.log('body after remove:\n', afterRemoveBody);
  console.log('REMOVED CHECK (Тарас absent):', !afterRemoveBody.includes('Тарас'));

  const finalReconnecting = await evaluate(send, `!!document.querySelector('.components-reconnect-modal, .blazor-error-boundary')`);
  console.log('error/reconnect overlay after remove:', finalReconnecting);
})().catch(e => { console.error('FATAL:', e.message); process.exit(1); });
