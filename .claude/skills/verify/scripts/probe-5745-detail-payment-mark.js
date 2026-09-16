// FlowOS#5745 — does the event-detail price row now name how a membership-covered booking is
// covered, in the same terms as the feed card (#5622)? Read as a PAIR against the S9 seed's own
// membership-consumption booking: the card's own «Абонемент» mark is the positive control that the
// booking actually exists and is membership-drawn, and the detail's mark (the fix) is read alongside
// it in the SAME run — an absent card mark would mean the seed changed, not that the fix failed.
//
// Usage: node probe-5745-detail-payment-mark.js <wsPort> <baseUrl>
const { connect, setup, nav, sleep, evaluate, clickSelector, fillAndSubmitLogin,
        isDisciplinesGateActive, passDisciplinesGate, setDeviceMetrics, clearCookies } = require('./_cdp');

const [port, base] = process.argv.slice(2);
const MEMBER = { email: 's9.student.member@demo.flowos.ua', pass: 'Demo!S9#2026' };

async function login(send, acc) {
  await clearCookies(send);
  await nav(send, `${base}/account/sign-in`, 2500);
  console.log(`login ${acc.email}: ${await fillAndSubmitLogin(send, acc.email, acc.pass)}`);
  await sleep(3000);
  if (await isDisciplinesGateActive(send)) {
    await passDisciplinesGate(send);
    await sleep(2500);
  }
}

(async () => {
  const { send } = await connect(port);
  await setup(send);
  await setDeviceMetrics(send, 390, 844);
  await login(send, MEMBER);

  await nav(send, `${base}/me/feed`, 3500);
  await sleep(2500);

  const cardRows = await evaluate(send, `document.querySelectorAll('.fd .fd-item').length`);
  const cardMembershipMarks = await evaluate(send,
    `document.querySelectorAll('.fd .fd-item .fc-payment-label--membership').length`);
  console.log(`CONTROL — feed rows=${cardRows} card membership-marks=${cardMembershipMarks}`);
  if (cardMembershipMarks === 0) {
    console.log('CONTROL INCONCLUSIVE — no card carries the membership mark; cannot measure the detail fix from here');
    process.exit(1);
  }

  // A real CDP click on the clickable card carrying the membership mark, not a synthetic navigation —
  // the DoD's "actual action taken" half. FlowCard's clickable root is `.fc-card--clickable`.
  const clicked = await clickSelector(send, '.fc-card--clickable:has(.fc-payment-label--membership)');
  console.log(`clicked card: ${clicked}`);
  await sleep(2500);

  const detailMark = await evaluate(send,
    `document.querySelector('.ev-payment-label--membership') ? document.querySelector('.ev-payment-label--membership').textContent.trim() : null`);
  const priceRowText = await evaluate(send,
    `document.querySelector('.ev-row--price') ? document.querySelector('.ev-row--price').textContent.trim() : null`);
  console.log(`detail price row: ${JSON.stringify(priceRowText)}`);
  console.log(`detail membership mark: ${JSON.stringify(detailMark)}`);
  console.log(detailMark ? 'PASS — detail now states the membership coverage' : 'FAIL — detail still silent');
})().catch(e => { console.error(e); process.exit(1); });
