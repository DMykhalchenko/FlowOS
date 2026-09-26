// probe-6170-add-participant.js — live-drive the host add-participant flow on EventDetail (#6170:
// "the app crashes when a row is clicked" in the add-participant client picker).
//
// Usage: node probe-6170-add-participant.js <cdp-port> <base-url> <hostEmail> <hostPassword> <slotId> <clientNameOrEmailFragment>
const { connect, setup, setDeviceMetrics, evaluate, nav, sleep, fillAndSubmitLogin, passDisciplinesGate } = require('./_cdp');

const [,, port, base, email, pass, slotId, clientQuery] = process.argv;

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

async function shot(send, name) {
  const r = await send('Page.captureScreenshot', { format: 'png' });
  require('fs').writeFileSync(`.tmp/ap-${name}.png`, Buffer.from(r.data, 'base64'));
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
  console.log('body at open:\n', (await evaluate(send, `document.body.innerText.slice(0,600)`)));

  const addTap = await clickByText(send, '/Додати учасника/');
  console.log('add-participant dock tap:', addTap);
  await sleep(800);
  await shot(send, '2-step-revealed');

  const addControlTap = await clickByText(send, '/^\\+$|Додати$/');
  console.log('add-control tap:', addControlTap);
  await sleep(800);
  await shot(send, '3-picker-open');
  console.log('body after picker open:\n', (await evaluate(send, `document.body.innerText.slice(0,900)`)));

  // The picker's search field is a FlowLineField named client-picker-search; search then click the
  // first result row's Select button (structural, matches FlowEntityPicker's ActionColumn button).
  const filled = await evaluate(send, `(() => {
    const input = document.querySelector('input[name="client-picker-search"]');
    if (!input) return 'NO_INPUT';
    const setter = Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value').set;
    setter.call(input, ${JSON.stringify(clientQuery)});
    input.dispatchEvent(new Event('input', {bubbles:true}));
    input.dispatchEvent(new Event('change', {bubbles:true}));
    return 'OK';
  })()`);
  console.log('search field fill:', filled);
  await sleep(400);

  const searchTap = await clickByText(send, '/Пошук/');
  console.log('search tap:', searchTap);
  await sleep(1200);
  await shot(send, '4-search-results');
  console.log('body after search:\n', (await evaluate(send, `document.body.innerText.slice(0,1200)`)));

  const rowTap = await clickByText(send, '/Вибрати/');
  console.log('ROW CLICK (the reported crash trigger):', rowTap);
  await sleep(2500);
  await shot(send, '5-after-row-click');

  const finalUrl = await evaluate(send, `location.href`);
  const finalBody = await evaluate(send, `document.body.innerText.slice(0,1500)`);
  const reconnecting = await evaluate(send, `!!document.querySelector('.components-reconnect-modal, [data-nosnippet]#components-reconnect-modal, .blazor-error-boundary')`);
  console.log('final url:', finalUrl);
  console.log('reconnect/error overlay present:', reconnecting);
  console.log('FINAL BODY:\n', finalBody);
})().catch(e => { console.error('FATAL:', e.message); process.exit(1); });
