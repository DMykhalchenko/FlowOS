// SPDX-License-Identifier: Apache-2.0
//
// #5322 point 1 — the door remembers the number this browser last submitted, driven for real in a
// real browser against a live server.
//
// What this measures that a unit test cannot: `auth-phone-memory.js` and `phone-format.js` both listen
// for `focusin` on the SAME autofocused field, and which one wins is decided by script order in
// App.razor — a fact about the shipped page, not about either module. A test of the module alone would
// pass while the formatter's '+380' overwrote every remembered number on the real door.
//
// Four steps, and step 4 is the control:
//   1 fresh browser, nothing remembered  → the box is empty (the premise)
//   2 type a number and submit           → the memory is written
//   3 come back to the door              → the box holds the NUMBER
//   4 clear the memory, come back again  → the box is empty again
//   5 clear the BOX by hand               → it stays empty (the fill must not fight the person)
//
// Note step 1: on a real browser the autofocused field would hold phone-format.js's '+380', which is
// what a person sees. headless-shell does not focus an autofocused field in a backgrounded page, so it
// stays empty here — the ordering between the two modules is asserted by step 3 instead, where a '+380'
// would mean the formatter had overwritten the memory.
// Without step 4, step 3 passes for every reason a box could hold that number, including a browser
// that simply never navigated.
const { connect, setup, nav, evaluate, sleep } = require('./_cdp');

const PORT = process.argv[2] || 9222;
const BASE = process.argv[3] || 'http://host.containers.internal:5000';
const NUMBER = '+380671234567';
const EMPTY = '';

const FIELD = `document.querySelector('form#af input[name="PhoneNumber"]')`;

async function fieldValue(send) {
  return evaluate(send, `${FIELD} ? ${FIELD}.value : null`);
}

(async () => {
  const { send, close } = await connect(PORT);
  await setup(send, {});

  const report = [];
  const fail = [];

  // 1 — the premise. A probe that found no field would go on to report three nulls, which look like
  // three consistent answers rather than three failures to measure anything.
  await nav(send, `${BASE}/account/sign-in`, 2000);
  await evaluate(send, `try { localStorage.removeItem('flowos-last-phone'); } catch (e) {}`);
  await nav(send, `${BASE}/account/sign-in`, 2000);

  const fresh = await fieldValue(send);
  if (fresh === null) throw new Error('No PhoneNumber field on /account/sign-in — the door is not what this probe assumes');
  report.push({ step: '1 fresh browser', value: fresh });
  if (fresh !== EMPTY) fail.push(`step 1: expected an empty box with nothing remembered, got "${fresh}"`);

  // 2 — typed and submitted the way a person does: real key events into the real field, then the real
  // submit. `form.submit()` does not fire the `submit` EVENT the memory listens for, so it would prove
  // the opposite of what it looked like it proved.
  await evaluate(send, `${FIELD}.focus(); ${FIELD}.setSelectionRange(${FIELD}.value.length, ${FIELD}.value.length)`);
  for (const ch of NUMBER.slice('+380'.length)) {
    await send('Input.dispatchKeyEvent', { type: 'keyDown', text: ch });
    await send('Input.dispatchKeyEvent', { type: 'keyUp' });
  }

  const typed = await fieldValue(send);
  report.push({ step: '2 typed', value: typed });
  if (typed !== NUMBER) fail.push(`step 2: the typing did not land — box holds "${typed}", expected "${NUMBER}"`);

  await evaluate(send, `document.querySelector('form#af button[type="submit"]').click()`);
  await sleep(2500);

  const stored = await evaluate(send, `try { localStorage.getItem('flowos-last-phone') } catch (e) { 'THREW' }`);
  report.push({ step: '2 stored', value: stored });
  if (stored !== NUMBER) fail.push(`step 2: localStorage holds "${stored}", expected "${NUMBER}"`);

  // 3 — the thing the issue asked for. A NAVIGATION, not a back-button: this is the returning visit.
  await nav(send, `${BASE}/account/sign-in`, 2500);
  const remembered = await fieldValue(send);
  report.push({ step: '3 returning visit', value: remembered });
  if (remembered !== NUMBER) fail.push(`step 3: box holds "${remembered}", expected the remembered "${NUMBER}"`);

  // 4 — the control. The assertion in step 3 must be able to say NO.
  await evaluate(send, `try { localStorage.removeItem('flowos-last-phone'); } catch (e) {}`);
  await nav(send, `${BASE}/account/sign-in`, 2500);
  const forgotten = await fieldValue(send);
  report.push({ step: '4 memory cleared (control)', value: forgotten });
  if (forgotten !== EMPTY) fail.push(`step 4: with nothing remembered the box holds "${forgotten}", expected an empty box — step 3 proves nothing`);

  // 5 — the box is the person's the moment they touch it. The fill is kept alive across Blazor's
  // re-renders (see the module), so the ONE behaviour that would make it hostile is refilling a number
  // somebody just deleted in order to type a different one.
  await evaluate(send, `try { localStorage.setItem('flowos-last-phone', '${NUMBER}'); } catch (e) {}`);
  await nav(send, `${BASE}/account/sign-in`, 2500);
  const beforeClear = await fieldValue(send);
  if (beforeClear !== NUMBER) fail.push(`step 5: setup failed — box holds "${beforeClear}" before the clear`);

  await evaluate(send, `${FIELD}.focus(); ${FIELD}.setSelectionRange(0, ${FIELD}.value.length)`);
  for (let i = 0; i < NUMBER.length; i++) {
    await send('Input.dispatchKeyEvent', { type: 'rawKeyDown', windowsVirtualKeyCode: 8, key: 'Backspace' });
    await send('Input.dispatchKeyEvent', { type: 'keyUp', windowsVirtualKeyCode: 8, key: 'Backspace' });
  }
  await sleep(2000);

  const afterClear = await fieldValue(send);
  report.push({ step: '5 cleared by hand', value: afterClear });
  if (afterClear !== EMPTY) fail.push(`step 5: the box refilled itself with "${afterClear}" after the person cleared it`);

  console.log(JSON.stringify(report, null, 2));
  console.log(fail.length === 0
    ? '\nPASS — the door remembers the submitted number and forgets it when the memory is cleared'
    : `\nFAIL\n${fail.map(f => '  - ' + f).join('\n')}`);

  process.exit(fail.length === 0 ? 0 : 2);
})().catch(e => { console.error(e); process.exit(1); });
