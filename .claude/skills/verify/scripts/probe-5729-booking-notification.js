// #5729 — real booking, real click, verified against the live DB and the rendered card: a booking's
// own notification must TargetRoute to /me/event/{slotId}, not /me/feed, and the in-app card must name
// the class + time instead of the static "Бронювання підтверджено".
//
// setDeviceMetrics is NOT cosmetic here (#2794's sibling trap): the default headless-shell viewport is
// short enough that the confirm button's real screen coordinates fall below it, so
// Input.dispatchMouseEvent lands outside the window and the click is silently a no-op — no error, no
// server-side log line, "confirmation banner: NEVER APPEARED" as the only symptom. Measured live before
// this fix: identical script, default viewport, zero bookings created. Always set a real viewport before
// clicking anything below the fold.
const { connect, setup, nav, evaluate, clickSelector, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp.js');

const port = Number(process.argv[2] || 9222);
const base = process.argv[3] || 'http://host.containers.internal:5000';
const slug = process.argv[4];
const slotId = process.argv[5];
const email = process.argv[6];
const loginPassword = process.argv[7];

(async () => {
  const { send } = await connect(port);
  await setup(send, {});
  await setDeviceMetrics(send, 390, 1600);

  await nav(send, `${base}/account/sign-in`, 1500);
  await fillAndSubmitLogin(send, email, loginPassword);

  let failures = 0;

  await nav(send, `${base}/s/${slug}/book/${slotId}`, 3000);
  const slotTitle = await evaluate(send, "document.querySelector('.bk-slot-title')?.textContent?.trim() ?? 'NO SLOT CARD'");
  console.log('slot card before confirm:', slotTitle);

  await clickSelector(send, '.bk-confirm-btn');
  let confirmed = '';
  for (let i = 0; i < 20; i++) {
    confirmed = await evaluate(send, "document.querySelector('.bk-success-title')?.textContent?.trim() ?? ''");
    if (confirmed) break;
    await new Promise(r => setTimeout(r, 500));
  }
  console.log('confirmation banner:', confirmed || 'NEVER APPEARED');
  if (!confirmed) { console.log('✗ booking never confirmed — nothing downstream can be verified'); failures++; }

  await nav(send, `${base}/me/notifications`, 2500);
  const cardText = await evaluate(send, "document.querySelector('.mn-card-open')?.textContent?.trim()?.slice(0, 200) ?? 'NO CARD'");
  console.log('first notification card text:', cardText);
  if (/^Бронювання підтверджено/.test(cardText)) { console.log('✗ card still shows the static label, not ClassName/When'); failures++; }

  await clickSelector(send, '.mn-card-open', 0);
  let landed = '';
  for (let i = 0; i < 10; i++) {
    landed = await evaluate(send, 'location.pathname');
    if (landed !== '/me/notifications') break;
    await new Promise(r => setTimeout(r, 500));
  }
  console.log('card click landed on:', landed);
  if (landed !== `/me/event/${slotId}`) { console.log('✗ card did not open the booked event'); failures++; }

  console.log(failures === 0 ? '\nPASS' : `\nFAIL (${failures})`);
  process.exit(failures === 0 ? 0 : 2);
})().catch(e => { console.error(e); process.exit(1); });
