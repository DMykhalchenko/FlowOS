// probe-6132-booking-taps.js — live-drive the EventDetail booking flow and count REAL taps/scrolls
// (#6132: reported "4 taps + 2 scrolls" on mobile, read against the one-tap-plus-pay-timing intent
// recorded in docs/ui/blueprints/booking-flow-waitlist-availability.md).
//
// Measured 2026-09-24 against a live dev server (demo seed, stand.payer@demo.flowos.ua, demo-stand
// tenant), both at 390x844 and 375x667 (iPhone SE height): opening EventDetail's state action key
// ("Записатися"), picking a pay-timing option, and confirming on the dock came to 3 real taps and
// 0 scrolls — the whole sheet fit inside the viewport at both heights. A first-time visitor also
// clears a one-time cookie-consent banner (not part of the booking action itself, and not
// re-encountered on a later booking in the same session).
//
// This does NOT reproduce the reported 4 taps + 2 scrolls. Not yet measured: a REAL (non-demo)
// tenant's online-checkout redirect (LiqPay/monobank hosted page), which the demo tenant short-
// circuits with a friendly notice instead of a real provider round-trip, and an actual mobile
// browser/device rather than headless Chromium. See the #6132 comment thread for the write-up.
//
// Usage: node probe-6132-booking-taps.js <cdp-port> <base-url> <email> <password> <slotId> [width] [height]
const { connect, setup, setDeviceMetrics, evaluate, nav, sleep, fillAndSubmitLogin, passDisciplinesGate } = require('./_cdp');

const [,, port, base, email, pass, slotId, w, h] = process.argv;
const WIDTH = Number(w) || 390, HEIGHT = Number(h) || 844;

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
    const r = b.getBoundingClientRect();
    return JSON.stringify({x: r.left+r.width/2, y: r.top+r.height/2, text: b.textContent.trim()});
  })()`);
  if (!c) return null;
  const { x, y, text } = JSON.parse(c);
  await realClick(send, x, y);
  return text;
}

async function shot(send, name) {
  const r = await send('Page.captureScreenshot', { format: 'png' });
  require('fs').writeFileSync(`.tmp/tap-${name}.png`, Buffer.from(r.data, 'base64'));
}

async function scrollInfo(send) {
  return JSON.parse(await evaluate(send, `JSON.stringify({scrollHeight: document.body.scrollHeight, viewportHeight: window.innerHeight})`));
}

(async () => {
  const { send } = await connect(Number(port));
  await setup(send);
  await setDeviceMetrics(send, WIDTH, HEIGHT, { mobile: true });

  await nav(send, `${base}/me/feed`);
  console.log('login:', await fillAndSubmitLogin(send, email, pass));
  await sleep(1200);
  await passDisciplinesGate(send);

  await nav(send, `${base}/me/event/${slotId}`);
  await sleep(1500);
  await shot(send, 'open');
  console.log('scroll info at open:', await scrollInfo(send));

  let taps = 0;
  const cookieDismiss = await clickByText(send, '/Прийняти всі/');
  if (cookieDismiss) console.log('one-time cookie dismiss (not counted as a booking tap):', cookieDismiss);
  await sleep(800);

  const t1 = await clickByText(send, '/Записатися|Долучитись/');
  if (t1) console.log('tap', ++taps, ':', t1);
  await sleep(1200);
  await shot(send, 'booking-step');
  console.log('scroll info at booking step:', await scrollInfo(send));

  const t2 = await clickByText(send, '/Оплатити зараз|Оплатити пізніше|з абонемента/');
  if (t2) console.log('tap', ++taps, ':', t2);
  await sleep(800);

  const t3 = await clickByText(send, '/Записатися|Долучитись/');
  if (t3) console.log('tap', ++taps, ':', t3, '(dock confirm)');
  await sleep(1800);
  await shot(send, 'final');
  console.log('scroll info at final:', await scrollInfo(send));

  console.log('FINAL BODY:\n', await evaluate(send, `document.body.innerText.slice(0, 1200)`));
  console.log('TOTAL_TAPS (booking action only):', taps);
})().catch(e => { console.error('FATAL:', e.message); process.exit(1); });
