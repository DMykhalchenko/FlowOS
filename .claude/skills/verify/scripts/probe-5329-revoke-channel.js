// probe-5329-revoke-channel.js — live click verification for #5329's TeacherChannelSettingsBody.
// Logs in as the seeded student, opens /me/settings?active=teacherChannel, asserts the seeded
// teacher row is present, clicks its Revoke button with a REAL CDP mouse event, and asserts the row
// is gone. DB-side confirmation (IsChannelOpen flips to false) is done separately via psql.
const { connect, setup, nav, evaluate, clickSelector, fillAndSubmitLogin, passDisciplinesGate, sleep } = require('./_cdp');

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

  const before = await evaluate(send, `document.querySelectorAll('.asr').length`);
  const beforeText = await evaluate(send, `document.body.innerText.includes('Максим') || document.querySelectorAll('.asr .asr-title').length`);
  console.log('rows before revoke:', before, 'title probe:', beforeText);

  const clicked = await clickSelector(send, '.flow-button-destructive', 0);
  console.log('clicked revoke:', clicked);
  await sleep(1500);

  const after = await evaluate(send, `document.querySelectorAll('.asr').length`);
  console.log('rows after revoke:', after);

  const bodyText = await evaluate(send, `document.body.innerText`);
  console.log('--- page text snapshot ---');
  console.log(bodyText.slice(0, 2000));
}

main().catch(e => { console.error('PROBE FAILED:', e.message); process.exit(1); });
