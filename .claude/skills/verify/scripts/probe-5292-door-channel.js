// SPDX-License-Identifier: Apache-2.0
//
// #5292 — the door's channel choice, driven for real against a live database.
//
// What this measures that a unit test cannot: the branch is taken by a real POST from a real browser,
// against real Postgres rows, on a server configured the way every stand actually is — a platform bot
// present, no TurboSMS credential (#5284). That configuration is the enumeration scenario itself: the
// SMS branch can only fail, so if the two branches answered differently the difference would be
// visible right here, in the two Location headers this prints.
//
// Three numbers, one request each:
//   A +380671111111 — an account WITH an active PlatformTelegramBinding  → the Telegram branch
//   B +380672222222 — an account with NO binding                         → the SMS branch, which refuses
//   C +380679999999 — no account at all                                  → the SMS branch, which refuses
// All three must produce the same answer, differing only in the number the caller itself typed.
const { connect, setup, nav, evaluate, sleep } = require('./_cdp');

const PORT = process.argv[2] || 9222;
const BASE = process.argv[3] || 'http://host.containers.internal:5000';
const NUMBERS = ['+380671111111', '+380672222222', '+380679999999'];

(async () => {
  const { send, close } = await connect(PORT);
  await setup(send, {});

  const results = [];
  for (const number of NUMBERS) {
    await nav(send, `${BASE}/account/sign-in`, 1500);

    // The premise, asserted before anything is typed: this really is the one-field door, and the
    // field really is on the page. Without it a probe that found nothing to type into would go on to
    // report three identical answers — three failures to submit anything, which look the same.
    const hasField = await evaluate(send, `!!document.querySelector('input[name="PhoneNumber"]')`);
    if (!hasField) throw new Error('No PhoneNumber field on /account/sign-in — the door is not what this probe assumes');

    // Typed the way a person types: focus the real field, dispatch real key events, then press the
    // real submit key. `form.submit()` would bypass the browser entirely and prove nothing about the
    // door — it is the POST this handler answers that is under test, not the handler in isolation.
    await evaluate(send, `document.querySelector('input[name="PhoneNumber"]').focus()`);
    for (const ch of number) {
      await send('Input.dispatchKeyEvent', { type: 'keyDown', text: ch });
      await send('Input.dispatchKeyEvent', { type: 'keyUp' });
    }

    const typed = await evaluate(send, `document.querySelector('input[name="PhoneNumber"]').value`);
    if (typed !== number) throw new Error(`Field holds "${typed}", expected "${number}" — the typing did not land`);

    await evaluate(send, `document.querySelector('form.auth-fields button[type="submit"], form.auth-fields input[type="submit"], .adk-confirm')?.click()`);
    await sleep(2000);

    const landed = await evaluate(send, `location.href`);
    results.push({ number, landed: landed.replace(encodeURIComponent(number), '<the number typed>').replace(number, '<the number typed>') });
  }

  console.log(JSON.stringify(results, null, 2));

  const distinct = new Set(results.map(r => r.landed));
  console.log(distinct.size === 1
    ? `\nIDENTICAL — all three answers are ${[...distinct][0]}`
    : `\nDIFFERENT — ${distinct.size} distinct answers, the door is an oracle:\n${[...distinct].join('\n')}`);

  close?.();
})().catch(e => { console.error('PROBE FAILED:', e.message); process.exit(1); });
