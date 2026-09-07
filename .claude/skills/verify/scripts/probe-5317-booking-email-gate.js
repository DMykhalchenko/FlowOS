// SPDX-License-Identifier: Apache-2.0
//
// #5317 — the booking email gate, driven for real against a live database.
//
// What this measures that no unit test can: the refusal (or the booking) is produced by a REAL click on
// «Записатися» in a real browser, against real Postgres rows, through the whole Web→Application→Domain
// stack the person actually traverses. The aggregate tests prove the guard; only this proves the guard is
// the one the button reaches.
//
// It is run TWICE, and the pair is the point — a single run of the admit case would pass just as well
// against a gate that was simply deleted:
//   control  EmailConfirmed=f, PhoneNumberConfirmed=f  → must REFUSE (booking.email_not_confirmed)
//   fix      EmailConfirmed=f, PhoneNumberConfirmed=t  → must BOOK
// The caller sets the row between runs and passes the expectation as argv[4], so the script cannot
// quietly agree with whatever it happens to find.
const { connect, setup, nav, evaluate, sleep, clickSelector, fillAndSubmitLogin,
        isDisciplinesGateActive, passDisciplinesGate } = require('./_cdp');

const PORT = process.argv[2] || 9222;
const BASE = process.argv[3] || 'http://host.containers.internal:5000';
const EXPECT = process.argv[4] || 'book';           // 'book' | 'refuse'
const SLOT = process.argv[5];                        // the slot to open — required, no guessing
const EMAIL = process.argv[6] || 's2.student@demo.flowos.ua';
const PASS = process.argv[7] || 'Demo!S2#2026';

// The gate's own copy, and the only string on the page that can only come from this refusal.
const REFUSAL = 'Підтвердьте email перед записом';

(async () => {
  const { ws, send } = await connect(PORT);
  await setup(send, {});

  await nav(send, `${BASE}/me/feed`, 2000);
  const signedIn = await fillAndSubmitLogin(send, EMAIL, PASS);
  await sleep(2000);

  if (await isDisciplinesGateActive(send)) {
    await passDisciplinesGate(send);
    await sleep(1500);
  }

  // Straight to the class, rather than hunting it in a feed whose contents depend on which disciplines
  // the gate-pass happened to tick. The route is [Authorize]-only, which is the whole reason #3745 had to
  // put a gate on it — so it is the honest surface to drive.
  await nav(send, `${BASE}/me/event/${SLOT}`, 3000);

  // The premise, asserted before anything is clicked. Without it, "no refusal text" and "no page at all"
  // are the same observation — and the second one would read as a pass.
  const url = await evaluate(send, `location.href`);
  if (/\/account\/sign-in/.test(url)) throw new Error(`Not signed in — landed on ${url}`);

  const before = await evaluate(send, `document.body.innerText.includes(${JSON.stringify(REFUSAL)})`);

  // The booking key, found by the text a person reads rather than by a class name that may be shared with
  // «Назад». A REAL CDP mouse event: a synthetic el.click() is ignored by the Blazor Server handler, which
  // is exactly the failure mode that makes a dead button look like a working one.
  const keyIndex = await evaluate(send, `(() => {
    const keys = [...document.querySelectorAll('.dk-key, .dk-act, button')].filter(e => e.offsetParent !== null);
    return keys.findIndex(e => /Записатися|Долучитись/.test(e.innerText || ''));
  })()`);
  if (keyIndex < 0) throw new Error('No «Записатися»/«Долучитись» key on the class page — nothing to click');

  const clicked = await evaluate(send, `(() => {
    const keys = [...document.querySelectorAll('.dk-key, .dk-act, button')].filter(e => e.offsetParent !== null);
    const el = keys[${keyIndex}];
    const b = el.getBoundingClientRect();
    return JSON.stringify({ x: b.left + b.width / 2, y: b.top + b.height / 2, label: el.innerText.trim() });
  })()`);
  const { x, y, label } = JSON.parse(clicked);
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
  await sleep(3000);

  const text = await evaluate(send, `document.body.innerText`);
  const refused = text.includes(REFUSAL);

  const result = {
    expect: EXPECT,
    signedIn,
    slot: SLOT,
    clickedKey: label,
    refusalVisibleBeforeClick: before,
    refusalVisibleAfterClick: refused,
  };
  console.log(JSON.stringify(result, null, 2));

  if (EXPECT === 'refuse' && !refused)
    console.log('\nFAIL — expected the email-gate refusal and it did not appear.');
  else if (EXPECT === 'book' && refused)
    console.log('\nFAIL — the email-gate refusal appeared for an account whose phone is verified.');
  else
    console.log(`\nOK — matches the expectation (${EXPECT}). Confirm the booking ROW in Postgres; the screen is not the record.`);

  ws.close();
})().catch(e => { console.error('PROBE ERROR:', e.message); process.exit(1); });
