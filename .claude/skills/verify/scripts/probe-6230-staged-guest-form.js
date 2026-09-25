// SPDX-License-Identifier: Apache-2.0
// #6230 — the unauthenticated booking form, staged phone-first (flowos-ops#2085). Drives the REAL flow
// against a local dev server with real clicks, reading each OTP from the local dev DB (the dev server's
// TurboSMS BaseUrl pointed at a local stub, so the real send path runs):
//   1. new number → details step → checkbox ON → code → submit → signed in + booked (slot A)
//   2. cookies cleared, SAME number → sign-in code sent straight from the phone step, no name/checkbox
//      → submit → signed in + booked (slot B)
//   3. that account renamed to the pre-#5135 email-keyed shape (LOCAL DB) → same number is refused at
//      the phone step, and NO code row is written
// plus 390/1440 × light/dark screenshots of phone, details, sign-in code and held-elsewhere states.
//
// usage: node probe-6230-staged-guest-form.js <cdpPort> <base> <slug> <slotA> <slotB> [outDir]
const { execFileSync } = require('child_process');
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, setDeviceMetrics, setTheme, clickSelector, clearCookies } = require('./_cdp');

const [port, base, slug, slotA, slotB] = process.argv.slice(2);
const OUT = process.argv[7] || '.tmp/p6230';
fs.mkdirSync(OUT, { recursive: true });

const psql = (sql) => execFileSync('podman', ['exec', 'flowos_db_1', 'psql', '-U', 'flowos', '-d', 'flowos', '-tAc', sql])
  .toString().trim();
const codeRows = (phone) => Number(psql(`select count(*) from platform.phone_verification_codes where phone='${phone}'`));
const latestCode = (phone) => psql(`select code from platform.phone_verification_codes where phone='${phone}' and consumed_at_utc is null order by created_at_utc desc limit 1`);

let failures = 0;
function check(label, actual, expected) {
  const ok = actual === expected;
  if (!ok) failures++;
  console.log(`${ok ? '✓' : '✗'} ${label}: ${JSON.stringify(actual)}${ok ? '' : `  (expected ${JSON.stringify(expected)})`}`);
}

async function shoot(send, name) {
  for (const [w, h] of [[390, 844], [1440, 900]]) {
    await setDeviceMetrics(send, w, h, { mobile: w < 700 });
    await sleep(300);
    const shot = await send('Page.captureScreenshot', { format: 'png' });
    fs.writeFileSync(`${OUT}/${name}-${w}.png`, Buffer.from(shot.data, 'base64'));
  }
  await setDeviceMetrics(send, 390, 844, { mobile: true });
}

const count = (send, sel) => evaluate(send, `document.querySelectorAll(${JSON.stringify(sel)}).length`);
const text = (send, sel) => evaluate(send, `(document.querySelector(${JSON.stringify(sel)})?.textContent || '').trim()`);

async function type(send, sel, value) {
  await evaluate(send, `(() => {
    const el = document.querySelector(${JSON.stringify(sel)});
    el.focus(); el.value = ${JSON.stringify(value)};
    el.dispatchEvent(new Event('input', { bubbles: true }));
    el.dispatchEvent(new Event('change', { bubbles: true }));
  })()`);
  await sleep(250);
}

async function openForm(send, slot) {
  await nav(send, `${base}/s/${slug}/book/${slot}`, 3500);
  await sleep(1500); // circuit goes interactive
  // A cookie-cleared browser gets the consent banner, and at 390px it sits over the form's lower keys:
  // a real mouse click lands on the banner and reports success (measured — `elementFromPoint` at the
  // Send-code key's centre was `SECTION.cc`). Dismissed the way a visitor would, before any click.
  if (await clickSelector(send, '[data-cc-reject]')) await sleep(400);
}

async function submitPhone(send, phone) {
  await type(send, '.bk-guest-form input[name="phone"]', phone);
  check(`clicked «Далі» for ${phone}`, await clickSelector(send, '.bk-guest-form .bk-confirm-btn'), true);
  await sleep(2000);
}

async function submitCode(send, phone) {
  const code = latestCode(phone);
  check(`an unconsumed code exists for ${phone}`, /^\d{4,8}$/.test(code), true);
  await type(send, 'form[action="/public/book/register"] input[name="Code"]', code);
  check('clicked Confirm (real form POST)', await clickSelector(send, 'form[action="/public/book/register"] button[type="submit"]'), true);
  await sleep(4000);
}

(async () => {
  const { send } = await connect(port);
  await setup(send);
  await setDeviceMetrics(send, 390, 844, { mobile: true });
  const stamp = Date.now().toString().slice(-6);
  const phoneA = `+38067${stamp}1`.slice(0, 13);
  const phoneFresh = `+38050${stamp}2`.slice(0, 13);
  console.log(`phoneA=${phoneA} phoneFresh=${phoneFresh}`);

  // ── 1. new number, checkbox ON, full registration + booking ──
  await setTheme(send, base, 'light');
  await openForm(send, slotA);
  check('phase 1: phone field only', await count(send, '.bk-guest-form input[name="phone"]'), 1);
  check('phase 1: no name field yet', await count(send, 'input[name="fullname"]'), 0);
  check('phase 1: no checkbox yet', await count(send, '.bk-guest-register'), 0);
  await submitPhone(send, phoneA);
  check('new number → details step (name field)', await count(send, 'input[name="fullname"]'), 1);
  check('new number → checkbox shown, checked', await evaluate(send, `!!document.querySelector('.bk-guest-register input')?.checked`), true);
  check('new number → no code sent yet', codeRows(phoneA), 0);
  await type(send, 'input[name="fullname"]', 'Ада Лавлейс');
  check('clicked «Надіслати код»', await clickSelector(send, '.bk-guest-form .bk-confirm-btn'), true);
  await sleep(2500);
  check('details → code step (register-door form)', await count(send, 'form[action="/public/book/register"] input[name="Code"]'), 1);
  await submitCode(send, phoneA);
  const landed1 = await evaluate(send, 'location.pathname + location.search');
  console.log(`run 1 landed at: ${landed1}`);
  check('run 1 redirected with ?booked=', landed1.includes('booked='), true);
  check('run 1 account created, phone-keyed', psql(`select count(*) from public."AspNetUsers" where "UserName"='${phoneA}'`), '1');

  // ── 2. same number, fresh browser session → SIGN-IN branch ──
  await clearCookies(send);
  await openForm(send, slotB);
  await submitPhone(send, phoneA);
  check('existing account → code step straight away', await count(send, 'form[action="/public/book/register"] input[name="Code"]'), 1);
  check('existing account → no name field', await count(send, 'input[name="fullname"]'), 0);
  check('existing account → no checkbox', await count(send, '.bk-guest-register'), 0);
  console.log(`sign-in prompt: ${JSON.stringify(await text(send, '.bk-guest-form .bk-pay-prompt'))}`);
  await submitCode(send, phoneA);
  const landed2 = await evaluate(send, 'location.pathname + location.search');
  console.log(`run 2 landed at: ${landed2}`);
  check('run 2 redirected with ?booked= (signed into the SAME account)', landed2.includes('booked='), true);
  check('run 2 created no second account', psql(`select count(*) from public."AspNetUsers" where "PhoneNumber"='${phoneA}' or "UserName"='${phoneA}'`), '1');

  // ── screenshots: phone / details / sign-in code, both themes ──
  for (const theme of ['light', 'dark']) {
    await clearCookies(send);
    await setTheme(send, base, theme);
    await openForm(send, slotA);
    await shoot(send, `phone-${theme}`);
    await submitPhone(send, phoneFresh);
    await shoot(send, `details-${theme}`);
    await openForm(send, slotA);
    await submitPhone(send, phoneA);
    await shoot(send, `signin-code-${theme}`);
  }
  check('screenshot pass sent no code to the fresh number', codeRows(phoneFresh), 0);

  // ── 3. the incident's shape: the number is held by an EMAIL-keyed account (local DB rename) ──
  const email = `legacy-${stamp}@example.com`;
  psql(`update public."AspNetUsers" set "UserName"='${email}', "NormalizedUserName"='${email.toUpperCase()}' where "UserName"='${phoneA}'`);
  const rowsBefore = codeRows(phoneA);
  for (const theme of ['light', 'dark']) {
    await clearCookies(send);
    await setTheme(send, base, theme);
    await openForm(send, slotA);
    await submitPhone(send, phoneA);
    check(`held elsewhere (${theme}) → still on the phone step`, await count(send, '.bk-guest-form input[name="phone"]'), 1);
    check(`held elsewhere (${theme}) → no code field`, await count(send, 'input[name="Code"], input[name="code"]'), 0);
    const href = await evaluate(send, `document.querySelector('.bk-error-box a')?.getAttribute('href') || ''`);
    check(`held elsewhere (${theme}) → sign-in link names the refusal`, href.includes('error=phone_held_by_another_sign_in'), true);
    check(`held elsewhere (${theme}) → sign-in link keeps this booking`, href.includes(encodeURIComponent(`/s/${slug}/book/${slotA}`)), true);
    await shoot(send, `held-${theme}`);
  }
  check('held elsewhere → NO code row written', codeRows(phoneA), rowsBefore);

  // Follow the link: the sign-in page must open its email sheet for this error.
  const href = await evaluate(send, `document.querySelector('.bk-error-box a').getAttribute('href')`);
  await nav(send, `${base}${href}`, 3000);
  await sleep(1200);
  check('sign-in page opened the email sheet', await count(send, '.auth-sheet input[name="Email"]') > 0, true);

  console.log(failures === 0 ? '\nALL CHECKS PASSED' : `\n${failures} CHECK(S) FAILED`);
  process.exit(failures === 0 ? 0 : 1);
})().catch(e => { console.error(e); process.exit(1); });
