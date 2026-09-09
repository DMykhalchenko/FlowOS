// SPDX-License-Identifier: Apache-2.0
//
// #5448 — the sign-in wall reached FROM a booking names the class, driven by a real click.
//
// What no component test can measure: the line is produced by the returnUrl the booking page itself
// composes, carried through a real navigation, and resolved against real Postgres rows. The bunit suite
// proves the page renders the line for a lookup it was handed; only this proves the two halves meet.
//
// Three observations in ONE run, so no single one can pass for the wrong reason:
//   1. the booking page's sign-in state exists and its key is CLICKED (not synthesised)
//   2. the door that click lands on carries .auth-context naming the class, its hour and the studio
//   3. the same door, reached with an unrelated returnUrl, carries NO .auth-context
// (3) is (2)'s control: without it, a page that printed the line unconditionally — or a selector that
// matched something structural — would read exactly like a pass.
const { connect, setup, nav, evaluate, sleep } = require('./_cdp');

const PORT = process.argv[2] || 9222;
const BASE = process.argv[3] || 'http://host.containers.internal:5000';
const SLUG = process.argv[4];
const SLOT = process.argv[5];
const TITLE = process.argv[6];   // what the class is actually called, from the DB — not guessed here

if (!SLUG || !SLOT || !TITLE) {
  console.error('usage: probe-5448 <port> <base> <slug> <slotId> <title>');
  process.exit(2);
}

(async () => {
  const { send } = await connect(PORT);
  await setup(send, {});

  // Anonymous, deliberately: this whole surface only exists for a visitor with no account.
  await nav(send, `${BASE}/s/${SLUG}/book/${SLOT}`, 3000);

  const cardTitle = await evaluate(send, `document.querySelector('.bk-slot-title')?.innerText || ''`);
  const studio = await evaluate(send, `document.querySelector('.bk-slot-studio')?.innerText || ''`);
  console.log(`booking page: title=${JSON.stringify(cardTitle)} studio=${JSON.stringify(studio)}`);
  if (!cardTitle.includes(TITLE)) throw new Error(`booking page did not render the class — got ${JSON.stringify(cardTitle)}`);

  // The real key, hit with a real CDP mouse event at its own coordinates.
  const box = await evaluate(send, `(() => {
    const a = document.querySelector('a.bk-confirm-btn');
    if (!a) return null;
    const r = a.getBoundingClientRect();
    return JSON.stringify({ x: r.x + r.width / 2, y: r.y + r.height / 2, text: a.innerText });
  })()`);
  if (!box) throw new Error('no sign-in key on the booking page — the anonymous state did not render');
  const { x, y, text } = JSON.parse(box);
  console.log(`clicking ${JSON.stringify(text)} at ${Math.round(x)},${Math.round(y)}`);
  for (const type of ['mousePressed', 'mouseReleased'])
    await send('Input.dispatchMouseEvent', { type, x, y, button: 'left', clickCount: 1 });
  await sleep(2500);

  const url = await evaluate(send, `location.href`);
  if (!/\/account\/sign-in/.test(url)) throw new Error(`the key did not reach the door — landed on ${url}`);
  console.log(`landed: ${url}`);

  const line = await evaluate(send, `document.querySelector('.auth-context')?.innerText || ''`);
  console.log(`context line: ${JSON.stringify(line)}`);
  if (!line) throw new Error('the door carries no .auth-context — #5448 not reached');
  for (const needle of [TITLE, studio.trim()])
    if (!line.includes(needle)) throw new Error(`the line does not name ${JSON.stringify(needle)}`);
  if (!/\d{1,2}:\d{2}/.test(line)) throw new Error('the line names no time');

  // Same door, same run, unrelated returnUrl: the line must be absent.
  await nav(send, `${BASE}/account/sign-in?returnUrl=%2Fme%2Ffeed`, 2500);
  const controlLine = await evaluate(send, `document.querySelector('.auth-context') ? 'present' : 'absent'`);
  const controlField = await evaluate(send, `document.querySelector('input[name="PhoneNumber"]') ? 'present' : 'absent'`);
  console.log(`control: .auth-context=${controlLine}, phone field=${controlField}`);
  if (controlField !== 'present') throw new Error('the control did not render the door at all — the absence above proves nothing');
  if (controlLine !== 'absent') throw new Error('the line is rendered for a non-booking returnUrl');

  console.log('PASS #5448 — the wall names the class, and only when it should');
  process.exit(0);
})().catch(e => { console.error('FAIL', e.message); process.exit(1); });
