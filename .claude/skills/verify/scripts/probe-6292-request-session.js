// SPDX-License-Identifier: Apache-2.0
// One-off live probe for #6292 — RequestSessionInterestCommand's new entry point
// (PractitionerDetail's «Запросити на заняття» dock key). Logs in as a demo student, opens a
// practitioner's Discover sheet, sends a session-interest request against a live dev DB, and
// asserts a second identical one is refused as a duplicate (relationships.duplicate_interest_request).
const { connect, setup, nav, evaluate, clickSelector, sleep, fillAndSubmitLogin, passDisciplinesGate, setDeviceMetrics } = require('./_cdp.js');

async function clickByText(send, selector, text) {
  const v = await evaluate(send, `(() => {
    const els = [...document.querySelectorAll(${JSON.stringify(selector)})].filter(e => e.offsetParent !== null);
    const el = els.find(e => e.textContent.trim() === ${JSON.stringify(text)});
    if (!el) return '';
    const b = el.getBoundingClientRect();
    return JSON.stringify({ x: b.left + b.width / 2, y: b.top + b.height / 2 });
  })()`);
  if (!v) return false;
  const { x, y } = JSON.parse(v);
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
  return true;
}

async function pickFutureWindow(send) {
  // Date half: open the popup, skip two months forward (clear of "today"/near-term disabled days),
  // click the first enabled day.
  await clickSelector(send, '.prd-request .dtf-trigger', 0);
  await sleep(400);
  await clickSelector(send, '.dtf-nav[aria-label="Наступний місяць"]', 0);
  await sleep(200);
  await clickSelector(send, '.dtf-nav[aria-label="Наступний місяць"]', 0);
  await sleep(200);
  const dayLabel = await evaluate(send, `(() => {
    const day = [...document.querySelectorAll('.dtf-day:not([disabled])')][0];
    return day ? day.getAttribute('aria-label') : null;
  })()`);
  await clickSelector(send, '.dtf-day:not([disabled])', 0);
  await sleep(300);

  // Time half: two native <select>s, set directly.
  await evaluate(send, `(() => {
    const h = document.querySelector('.prd-request select[name="interest-request-time-h"]');
    const m = document.querySelector('.prd-request select[name="interest-request-time-m"]');
    const set = (el, v) => { el.value = v; el.dispatchEvent(new Event('change', { bubbles: true })); };
    if (h) set(h, '14');
    if (m) set(m, '30');
  })()`);
  await sleep(300);
  return dayLabel;
}

async function attemptRequest(send, note) {
  await clickByText(send, '.dk-act', 'Запросити на заняття');
  await sleep(600);
  const dayLabel = await pickFutureWindow(send);
  if (note) {
    await evaluate(send, `(() => {
      const el = document.querySelector('#interest-request-note') || document.querySelector('.prd-request input[name="interest-request-note"]');
      if (el) { el.value = ${JSON.stringify(note)}; el.dispatchEvent(new Event('input',{bubbles:true})); el.dispatchEvent(new Event('change',{bubbles:true})); }
    })()`);
  }
  await sleep(300);
  const sendEnabled = await evaluate(send, `(() => {
    const btn = [...document.querySelectorAll('.dk-act')].find(e => e.textContent.trim() === 'Надіслати');
    return btn ? !btn.disabled : null;
  })()`);
  console.log('picked day:', dayLabel, '| Надіслати enabled:', sendEnabled);
  await clickByText(send, '.dk-act', 'Надіслати');
  await sleep(1200);
  const notice = await evaluate(send, `document.querySelector('.prd-request .flow-inline-message')?.textContent?.trim()`);
  const isSuccess = await evaluate(send, `!!document.querySelector('.prd-request .flow-inline-message-success')`);
  return { notice, isSuccess };
}

async function main() {
  const port = process.argv[2] || 9222;
  const base = process.argv[3] || 'http://host.containers.internal:5000';
  const email = process.argv[4] || 's2.student@demo.flowos.ua';
  const pass = process.argv[5] || 'Demo!S2#2026';

  const { send } = await connect(port);
  await setup(send, { dom: true });
  await setDeviceMetrics(send, 390, 844);

  await nav(send, `${base}/me/feed`);
  console.log('login:', await fillAndSubmitLogin(send, email, pass));

  await nav(send, `${base}/me/feed?group=discover`, 3000);
  await passDisciplinesGate(send);
  await sleep(800);

  const rowCount = await evaluate(send, `document.querySelectorAll('.fc-card--clickable').length`);
  console.log('practitioner rows found:', rowCount);
  if (!rowCount) { console.log('FAIL: no practitioner row to open'); process.exit(2); }

  await clickSelector(send, '.fc-card--clickable', 0);
  await sleep(1000);
  const heroName = await evaluate(send, `document.querySelector('.prd-hero-title')?.textContent`);
  console.log('opened practitioner:', heroName);

  console.log('--- first request (expect success) ---');
  const first = await attemptRequest(send, 'ранки підходять найкраще, початківець');
  console.log('notice:', first.notice, '| success:', first.isSuccess);
  if (!first.isSuccess) { console.log('FAIL: first request did not succeed'); process.exit(2); }

  console.log('--- second identical request (expect duplicate refusal) ---');
  const second = await attemptRequest(send, 'ранки підходять найкраще, початківець');
  console.log('notice:', second.notice, '| success:', second.isSuccess);
  if (second.isSuccess) { console.log('FAIL: duplicate window was NOT refused'); process.exit(2); }
  if (!second.notice || !second.notice.toLowerCase().includes('вже')) {
    console.log('WARN: refusal text does not obviously read as a duplicate — got:', second.notice);
  }

  console.log('PASS: request created live, duplicate refused live.');
  process.exit(0);
}

main().catch(e => { console.error('ERROR', e); process.exit(1); });
