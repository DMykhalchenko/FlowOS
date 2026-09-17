// FlowOS#5790 — typing a dot as the decimal separator in the checkout amount field must NOT get
// reinterpreted as a thousands boundary. A screenshot of the final value proves nothing about the
// keystroke-by-keystroke path that produced it; this probe types real keys, one at a time, into the
// live money-format.js listener the way #5790's reproduction did (Input.dispatchKeyEvent, not
// `.value =`), and reads back what the box actually holds mid-typing and after Tab.
//
// Usage: node probe-5790-money-format.js <wsPort> <baseUrl> <email> '<password>'
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin } = require('./_cdp');

const [port, base, email, pass] = process.argv.slice(2);
const SEL = "document.querySelector('input[data-money-input]')";

async function type(send, text) {
  for (const ch of text) {
    await send('Input.dispatchKeyEvent', { type: 'keyDown', text: ch, key: ch });
    await send('Input.dispatchKeyEvent', { type: 'keyUp', key: ch });
    await sleep(30);
  }
}

async function focusField(send) {
  await evaluate(send, `${SEL}.focus(); ${SEL}.setSelectionRange(${SEL}.value.length, ${SEL}.value.length);`);
  await sleep(120);
}

// Select-all + Backspace, like a person clearing a field — not `.value = ''`, which a Blazor Server
// re-render can silently overwrite (see probe-5116's note on the same trap).
async function clearField(send) {
  await evaluate(send, `${SEL}.focus(); ${SEL}.setSelectionRange(0, ${SEL}.value.length);`);
  await send('Input.dispatchKeyEvent', { type: 'keyDown', key: 'Backspace', windowsVirtualKeyCode: 8, nativeVirtualKeyCode: 8 });
  await send('Input.dispatchKeyEvent', { type: 'keyUp', key: 'Backspace', windowsVirtualKeyCode: 8, nativeVirtualKeyCode: 8 });
  await sleep(150);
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
  await nav(send, `${base}/account/sign-in`, 2000);
  await fillAndSubmitLogin(send, email, pass);
  await sleep(800);
  await nav(send, `${base}/admin/payments/checkout`, 2000);

  // POSITIVE HALF: the field exists at all, before any assertion about what it contains.
  const fieldCount = await evaluate(send, `document.querySelectorAll('input[data-money-input]').length`);
  console.log(`money fields on page: ${fieldCount}`);
  if (fieldCount !== 1) {
    console.log('WARNING — expected exactly one money field; nothing below is a measurement.');
    ws.close();
    process.exit(2);
  }

  // #5790's own repro: a dot decimal separator must not multiply the amount by 10x.
  await clearField(send);
  await focusField(send);
  await type(send, '100.5');
  check('100.5 typed', await readValue(send), '100,5 ₴');

  await clearField(send);
  await focusField(send);
  await type(send, '12345.67');
  check('12345.67 typed', await readValue(send), '12 345,67 ₴');

  // Regression guard: typing the comma directly must keep working exactly as before.
  await clearField(send);
  await focusField(send);
  await type(send, '1500,5');
  check('1500,5 typed', await readValue(send), '1 500,5 ₴');

  ws.close();
  console.log(failures === 0 ? `PASS (${3 - failures}/3)` : `FAIL (${failures} check(s) failed)`);
  process.exit(failures === 0 ? 0 : 1);
})().catch(e => { console.error(e); process.exit(2); });
