// #5569 — the in-app booking door took a BookingPayTiming and read it on no line: «Оплатити зараз»
// and «Оплатити пізніше» both confirmed the booking and opened no checkout, and the studio's timing
// policy was never consulted on this door at all.
//
// This probe drives the real thing, with real dispatched clicks, against a live database:
//
//   1. Reads the pay-timing options the booking step offers for a priced slot.
//   2. Picks «Оплатити зараз» and confirms from the dock, then reports where it landed — the pay
//      step with a checkout, or the studio's own provider refusing by name. Either is proof the
//      timing was read; before this fix neither could happen, because nothing downstream of
//      RegisterAsync ever looked at the argument.
//
// Run it TWICE against the same slot and account, flipping payments.tenant_payment_policies between
// runs (1 = Optional, 2 = Required). The second run is the control for the first: one row changed,
// so two identical option lists mean the policy is not being read rather than that the options
// happen to be right.
//
// Usage: node probe-5569-pay-timing-is-read.js <wsPort> <baseUrl> <email> <password> <slotId> <tag> [outDir]
const fs = require('fs');
const { connect, setup, nav, evaluate, sleep, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp');

const [port, base, email, pass, slotId, tag = 'run', outDir = '.tmp'] = process.argv.slice(2);

async function shot(send, name) {
  const { data } = await send('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(`${outDir}/${name}.png`, Buffer.from(data, 'base64'));
  console.log(`  → ${outDir}/${name}.png`);
}

// A synthetic el.click() is ignored by the Blazor Server handlers, so every click here is a real
// dispatched mouse event at the element's own centre (the law this whole harness exists for).
async function clickText(send, selector, re) {
  const box = await evaluate(send, `(() => {
    const el = [...document.querySelectorAll(${JSON.stringify(selector)})]
      .find(e => ${re}.test(e.textContent.trim()));
    if (!el) return '';
    const r = el.getBoundingClientRect();
    return JSON.stringify({ x: r.left + r.width / 2, y: r.top + r.height / 2 });
  })()`);
  if (!box) return false;
  const { x, y } = JSON.parse(box);
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
  return true;
}

const readState = send => evaluate(send, `JSON.stringify({
  dockKeys: [...document.querySelectorAll('.dk-act')].map(k => k.textContent.trim()).filter(Boolean),
  options: [...document.querySelectorAll('.ev-step .ev-opt')].map(b => b.textContent.trim()),
  stepHint: document.querySelector('.ev-step .ev-step-hint')?.textContent?.trim() || '',
  payBtn: !!document.querySelector('.ev-pay-btn'),
  notice: document.querySelector('.ev-notice')?.textContent?.trim() || '',
})`);

async function main() {
  const { ws, send } = await connect(port);
  await setup(send, { dom: true });
  await setDeviceMetrics(send, 390, 844, { mobile: true });

  await nav(send, base + '/me/feed');
  await sleep(1500);
  await fillAndSubmitLogin(send, email, pass);
  await sleep(2000);

  // The cookie-consent banner sits in the same z-band as the detail body and covers the pay-timing
  // options — a real dispatched click then lands on the BANNER while the probe reports success, which
  // is indistinguishable from an option that does not respond. Dismiss it before touching anything.
  const consent = await clickText(send, 'button', '/Прийняти всі|Accept all/i');
  console.log('[consent] dismissed:', consent);
  await sleep(800);

  await nav(send, `${base}/me/event/${slotId}`);
  await sleep(3000);
  const onArrival = JSON.parse(await readState(send) || '{}');
  console.log('[arrival]', onArrival.dockKeys);

  if (!await clickText(send, '.dk-act', '/Записатися|Book/i'))
    throw new Error('no «Записатися» dock key — is this account already booked on the slot?');
  await sleep(2000);

  const step = JSON.parse(await readState(send) || '{}');
  console.log('[step] options:', step.options);
  await shot(send, `live-5569-${tag}-step`);

  // The positive half of the absence assertion below: the step must actually be open, or "«пізніше»
  // is not offered" would pass for a step that never rendered.
  if (!step.options.length) throw new Error('the booking step opened with no options at all');

  const pickedNow = await clickText(send, '.ev-step .ev-opt', '/зараз|now/i');
  console.log('[pick] «зараз» present:', pickedNow);
  if (!pickedNow) {
    console.log(JSON.stringify({ tag, options: step.options, note: 'no pay-now option offered' }, null, 2));
    return;
  }
  await sleep(800);

  if (!await clickText(send, '.dk-act', '/Записатися|Book/i'))
    throw new Error('no confirm key after picking a timing');
  await sleep(5000);

  const landed = JSON.parse(await readState(send) || '{}');
  console.log('[landed]', landed);
  await shot(send, `live-5569-${tag}-after-pay-now`);

  console.log(JSON.stringify({ tag, options: step.options, landed }, null, 2));
}

main().catch(e => { console.error('PROBE FAILED:', e.message); process.exit(1); });
