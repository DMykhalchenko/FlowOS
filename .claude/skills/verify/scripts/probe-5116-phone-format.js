// FlowOS#5116 — does a phone field actually produce the international shape, per keystroke?
//
// A screenshot cannot answer this. The defect being fixed is that a caption ASKED for a format the
// control never enforced, so the only evidence that matters is what the box holds after real keys were
// pressed into it — typed one at a time, the way a person types, not set with .value from script.
//
// Usage: node probe-5116-phone-format.js <wsPort> <baseUrl>
const { connect, setup, nav, sleep, evaluate, clearCookies, fillAndSubmitLogin,
        isDisciplinesGateActive, passDisciplinesGate } = require('./_cdp');

const [port, base] = process.argv.slice(2);
const SEL = "document.querySelector('input[type=\"tel\"]')";

async function type(send, text) {
  for (const ch of text) {
    await send('Input.dispatchKeyEvent', { type: 'keyDown', text: ch, key: ch });
    await send('Input.dispatchKeyEvent', { type: 'keyUp', key: ch });
    await sleep(30);
  }
}

// Leave the field the way a person leaves it. A programmatic .blur() is NOT the same gesture: the
// browser fires `change` around it in a different order, and measured here it delivered an already-
// cleared value — so a probe that blurs from script silently exercises a path no user can reach, and
// reports the commit-side defect as absent. Tab is the gesture; the ordering it produces is the one
// that matters.
async function tabAway(send) {
  await send('Input.dispatchKeyEvent', { type: 'rawKeyDown', key: 'Tab', windowsVirtualKeyCode: 9, nativeVirtualKeyCode: 9 });
  await send('Input.dispatchKeyEvent', { type: 'keyUp', key: 'Tab', windowsVirtualKeyCode: 9, nativeVirtualKeyCode: 9 });
  await sleep(200);
}

async function focusField(send) {
  await evaluate(send, `${SEL}.focus()`);
  await sleep(120);
}

// Clear the way a person clears: select the box and press Backspace. Setting .value from script does
// not survive here — this page is an interactive Blazor Server component, so the commit that follows a
// blur re-renders the input and puts the committed value straight back, asynchronously, over the top of
// the assignment. Real keys keep the DOM and the circuit agreeing about what is in the box.
async function clearField(send) {
  await evaluate(send, `${SEL}.focus(); ${SEL}.setSelectionRange(0, ${SEL}.value.length);`);
  await send('Input.dispatchKeyEvent', { type: 'keyDown', key: 'Backspace', windowsVirtualKeyCode: 8, nativeVirtualKeyCode: 8 });
  await send('Input.dispatchKeyEvent', { type: 'keyUp', key: 'Backspace', windowsVirtualKeyCode: 8, nativeVirtualKeyCode: 8 });
  await sleep(150);
  await tabAway(send);
  await sleep(600);
}

async function readValue(send) {
  return evaluate(send, `${SEL}.value`);
}

let failures = 0;
function check(label, actual, expected) {
  const ok = actual === expected;
  if (!ok) failures++;
  console.log(`${ok ? '✓' : '✗'} ${label}: ${JSON.stringify(actual)}${ok ? '' : `  (expected ${JSON.stringify(expected)})`}`);
}

(async () => {
  const { send, ws } = await connect(port);
  await setup(send);
  await nav(send, `${base}/account/sign-in?Mode=register`, 3000);
  await sleep(1500);

  // POSITIVE HALF, in the same run: the page is the register form and the field exists at all. Without
  // this every assertion below passes identically against a page that never rendered a phone field.
  const where = await evaluate(send, 'location.pathname + location.search');
  const fieldCount = await evaluate(send, `document.querySelectorAll('input[type="tel"]').length`);
  console.log(`at: ${where}   tel fields: ${fieldCount}`);
  if (fieldCount !== 1) {
    console.log('WARNING — expected exactly one tel field; nothing below is a measurement.');
    ws.close();
    process.exit(2);
  }

  // The caption this change removes must be gone, and the assertion needs its positive half too:
  // some muted caption still renders on this page (the theme/lang chrome), just not that one.
  const captionGone = await evaluate(send,
    `!Array.from(document.querySelectorAll('p')).some(p => /380XXXXXXXXX/.test(p.textContent))`);
  check('format caption removed', captionGone, true);

  await clearField(send);
  await focusField(send);
  check('focus on empty field inserts the country code', await readValue(send), '+380');

  await type(send, '671234567');
  check('typing the national body after the prefix', await readValue(send), '+380671234567');

  // The two ways a person contradicts the prefix the field already showed them: typing the number the
  // way they say it (0 67 …) and the way they read it off a card (380 67 …). Both used to produce a
  // longer number that PhoneNumber still accepts.
  await clearField(send);
  await focusField(send);
  await type(send, '0671234567');
  check('national trunk 0 typed after the prefix', await readValue(send), '+380671234567');

  await clearField(send);
  await focusField(send);
  await type(send, '380671234567');
  check('country code typed again after the prefix', await readValue(send), '+380671234567');

  // Pasted/autofilled into an empty field. Input.insertText is a REAL edit — a value assigned from
  // script plus a synthetic Event('input') reaches the same listener but skips the browser's own edit
  // path, so it cannot tell these two cases apart and would pass either way.
  await clearField(send);
  await focusField(send);
  await evaluate(send, `${SEL}.setSelectionRange(0, ${SEL}.value.length)`);
  await send('Input.insertText', { text: '380 67 123-45-67' });
  await sleep(200);
  check('pasted national-with-code, separators and all', await readValue(send), '+380671234567');

  // A foreign number pasted without its plus — the case that must NOT be given a Ukrainian country code.
  await clearField(send);
  await focusField(send);
  await evaluate(send, `${SEL}.setSelectionRange(0, ${SEL}.value.length)`);
  await send('Input.insertText', { text: '44 7700 900123' });
  await sleep(200);
  check('a too-long number keeps its own code, gains only the plus', await readValue(send), '+447700900123');

  // A person with a foreign number sees '+380' and types over it — select-all, then type. The first
  // keystroke replaces the selection, so the substitution never sees a Ukrainian prefix to defend.
  await clearField(send);
  await focusField(send);
  await evaluate(send, `${SEL}.setSelectionRange(0, ${SEL}.value.length)`);
  await type(send, '+12025550123');
  check('another country code is left alone', await readValue(send), '+12025550123');

  await clearField(send);
  await focusField(send);
  await tabAway(send);
  check('prefix-only field clears on blur (optional stays optional)', await readValue(send), '');

  // ── Phase 2 — the value the SERVER receives, not just the one the box shows ───────────────────────
  // The substitution above happens in the browser. What #5116 is actually about is what ends up stored,
  // so this types a national number into a field that saves itself (settings, @bind through the circuit)
  // and leaves the result in the database for a SQL read to confirm from outside the browser entirely.
  console.log('\n=== phase 2 — commit through the circuit ===');
  await clearCookies(send);
  await nav(send, `${base}/account/sign-in`, 2500);
  console.log(`login: ${await fillAndSubmitLogin(send, 's2.student@demo.flowos.ua', 'Demo!S2#2026')}`);
  await sleep(3000);
  if (await isDisciplinesGateActive(send)) {
    await passDisciplinesGate(send);
    await sleep(2500);
  }

  await nav(send, `${base}/me/settings`, 3500);
  await sleep(2000);
  const settingsFields = await evaluate(send, `document.querySelectorAll('input[type="tel"]').length`);
  console.log(`at: ${await evaluate(send, 'location.pathname')}   tel fields: ${settingsFields}`);
  if (settingsFields !== 1) {
    console.log('WARNING — the settings phone row did not render; phase 2 measured nothing.');
    failures++;
  } else {
    await clearField(send);
    await focusField(send);
    await type(send, '0671234567');
    check('settings box after typing the national form', await readValue(send), '+380671234567');
    await tabAway(send);
    await sleep(2500);

    // What the CIRCUIT holds, not what the box shows. A reload re-renders the field from the committed
    // value, so a divergence between the two — the whole of finding 1 — shows up here and nowhere else.
    await nav(send, `${base}/me/settings`, 3500);
    await sleep(2000);
    check('committed value survives a reload', await readValue(send), '+380671234567');

    // The prefix-only commit — finding 1's actual subject, and it needs the field to ALREADY hold a
    // number when it gains focus. `change` fires only when the value at blur differs from the value at
    // focus, so clearing the field first (or focusing an empty one, which the script prefills to '+380')
    // means no change event fires at all and the component hears nothing. An earlier version of this
    // block did exactly that and then read a stale message left by the previous step — it passed
    // identically with the fix removed, which is how it was caught.
    //
    // We are here straight off the reload above, so the box holds +380671234567.
    check('precondition — the field opens holding the saved number', await readValue(send), '+380671234567');
    const changes = 'window.__p5116 = []';
    await evaluate(send, `${changes}; document.querySelector('input[type="tel"]').addEventListener('change', e => window.__p5116.push(e.target.value));`);

    await focusField(send);
    await evaluate(send, `${SEL}.setSelectionRange(0, ${SEL}.value.length)`);
    await type(send, '0');
    check('typing over the number back to a bare prefix', await readValue(send), '+380');
    await tabAway(send);
    await sleep(2500);

    // The value the CHANGE event actually carried. Without the normalizer fix this is the '+380' that
    // reaches the component from a box the person is now looking at as empty.
    const seen = await evaluate(send, 'JSON.stringify(window.__p5116)');
    console.log(`change events seen: ${seen}`);
    check('the change event fired at all (else nothing below is a measurement)', seen !== '[]', true);

    // The status line itself, not any ancestor that happens to contain it: querying 'p,span,div' matches
    // the page wrapper first and returns the whole document's text, which tests nothing.
    const message = await evaluate(send,
      `(document.querySelector('.flow-inline-message')?.textContent || '').trim()`);
    console.log(`message on screen: ${JSON.stringify(message)}`);
    check('a bare prefix reads as NOTHING ENTERED, not as an invalid number', /Введіть номер телефону/.test(message), true);
    check('it is not reported as a malformed number', /Це не схоже/.test(message), false);

    await nav(send, `${base}/me/settings`, 3500);
    await sleep(2000);
    const committed = await readValue(send);
    check('a bare prefix is never what gets stored', committed !== '+380', true);
  }

  console.log(failures === 0 ? '\nALL CHECKS PASSED' : `\n${failures} CHECK(S) FAILED`);
  ws.close();
  process.exit(failures === 0 ? 0 : 1);
})();
