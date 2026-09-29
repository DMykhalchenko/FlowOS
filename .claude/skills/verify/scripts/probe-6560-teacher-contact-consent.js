// probe-6560-teacher-contact-consent.js — live click verification for #6560's contact-disclosure
// consent control on TeacherChannelSettingsBody (DEC-153 piece 1). Logs in as the seeded student,
// opens /me/settings?active=teacherChannel, switches the segmented control to Phone with a REAL CDP
// mouse event, commits a phone value, asserts the inline success/error states, then repeats for an
// invalid value. DB-side confirmation is done separately via psql.
const { connect, setup, nav, evaluate, clickSelector, fillAndSubmitLogin, passDisciplinesGate, sleep } = require('./_cdp');

async function setFieldValue(send, selector, value) {
  return evaluate(send, `(() => {
    const el = document.querySelector(${JSON.stringify(selector)});
    if (!el) return 'missing';
    el.value = ${JSON.stringify(value)};
    el.dispatchEvent(new Event('input', { bubbles: true }));
    el.dispatchEvent(new Event('change', { bubbles: true }));
    return 'set';
  })()`);
}

async function main() {
  const port = process.argv[2] || '9222';
  const base = process.argv[3] || 'http://host.containers.internal:5000';
  const email = process.argv[4] || 's2.student@demo.flowos.ua';
  const pass = process.argv[5] || 'Demo!S2#2026';

  const { send } = await connect(port);
  await setup(send);

  await nav(send, `${base}/account/sign-in`);
  const loginResult = await fillAndSubmitLogin(send, email, pass);
  console.log('login:', loginResult);
  await sleep(1000);
  const gatePassed = await passDisciplinesGate(send);
  console.log('disciplines gate passed/absent:', gatePassed);

  await nav(send, `${base}/me/settings?active=teacherChannel`, 3000);

  const initial = await evaluate(send, `JSON.stringify({
    segCount: document.querySelectorAll('.tcs-consent .seg-item').length,
    activeSeg: document.querySelector('.tcs-consent .seg-on')?.textContent?.trim(),
    hasError: !!document.querySelector('.tcs-consent .tcs-message--error'),
  })`);
  console.log('initial consent state:', initial);

  // Switch to «Телефон» (index 1: Немає, Телефон, Email).
  const clickedPhone = await clickSelector(send, '.tcs-consent .seg-item', 1);
  console.log('clicked Телефон segment:', clickedPhone);
  await sleep(600);

  const phoneFieldSet = await setFieldValue(send, '.tcs-consent-field input[name="TeacherContactPhone"]', '+380501234567');
  console.log('set phone field:', phoneFieldSet);
  await sleep(1200);

  const afterPhoneSave = await evaluate(send, `JSON.stringify({
    activeSeg: document.querySelector('.tcs-consent .seg-on')?.textContent?.trim(),
    hasError: !!document.querySelector('.tcs-consent .tcs-message--error'),
    fieldValue: document.querySelector('.tcs-consent-field input[name="TeacherContactPhone"]')?.value,
  })`);
  console.log('after phone save:', afterPhoneSave);

  // Switch to «Email» and commit an INVALID value — expect a refusal, inline error.
  const clickedEmail = await clickSelector(send, '.tcs-consent .seg-item', 2);
  console.log('clicked Email segment:', clickedEmail);
  await sleep(600);

  const emailFieldSet = await setFieldValue(send, '.tcs-consent-field input[name="TeacherContactEmail"]', 'not-an-email');
  console.log('set INVALID email field:', emailFieldSet);
  await sleep(1200);

  const afterInvalidEmail = await evaluate(send, `JSON.stringify({
    activeSeg: document.querySelector('.tcs-consent .seg-on')?.textContent?.trim(),
    errorText: document.querySelector('.tcs-consent .tcs-message--error')?.textContent?.trim() || null,
  })`);
  console.log('after INVALID email save attempt:', afterInvalidEmail);

  const bodyText = await evaluate(send, `document.body.innerText`);
  console.log('--- page text snapshot (first 1500 chars) ---');
  console.log(bodyText.slice(0, 1500));
}

main().catch(e => { console.error('PROBE FAILED:', e.message); process.exit(1); });
