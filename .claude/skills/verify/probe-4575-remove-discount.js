// SPDX-License-Identifier: Apache-2.0
// #4575 — proves the removal key WORKS, not that it exists (DoD 7; a screenshot shows a key, never
// that pressing it does anything). Drives a real CDP click through the confirm on /platform/subscriptions
// and asserts the row loses its discount line. The persisted half is checked by the caller against the
// database — this probe reports the subject id it acted on so that check can be aimed.
//
// Run it against the UNFIXED build before trusting it: `.sb-key-danger` does not exist there, so the
// probe must report NO-REMOVE-KEY rather than pass.
//
//   node probe-4575-remove-discount.js 9222 http://host.containers.internal:5000 <email> '<password>'
const { connect, setup, nav, evaluate, clickSelector, fillAndSubmitLogin, sleep } = require('./_cdp');

const [port, baseUrl, email, pass] = process.argv.slice(2);
const ROUTE = '/platform/subscriptions';

// One row's state, read structurally — never by localized key text.
const READ = `(() => {
  const rows = [...document.querySelectorAll('.sb-row-item')].map(r => ({
    label: (r.querySelector('.sb-who')||{}).textContent || '',
    discount: (r.querySelector('.sb-disc')||{}).textContent || null,
    keys: [...r.querySelectorAll('button.sb-act')].map(b => b.textContent.trim()),
    hasConfirm: !!r.querySelector('.sb-key-danger'),
    confirmText: (r.querySelector('.sb-form')||{}).textContent || null,
    error: (r.querySelector('.flow-inline-message-error')||{}).textContent || null,
  }));
  return JSON.stringify({ denied: !!document.querySelector('.sb-state'), rows });
})()`;

(async () => {
  const { ws, send } = await connect(port);
  const fail = async (why, extra) => {
    console.log(`RESULT: ${why}`, extra ? JSON.stringify(extra, null, 2) : '');
    ws.close();
    process.exit(1);
  };

  await setup(send, {});

  await nav(send, baseUrl + '/account/sign-in', 2500);
  await fillAndSubmitLogin(send, email, pass);
  await sleep(3000);
  await nav(send, baseUrl + ROUTE, 4000);

  // The cookie-consent banner is FIXED to the foot of the viewport and covered this page's confirm dock
  // at 800x600 — measured, not guessed: elementFromPoint at the key's centre returned `section.cc`, and
  // the CDP click was swallowed with no error anywhere, which reads exactly like a dead button.
  // Dismissing it is what a real operator's session looks like; CLEARING the stored consent does the
  // opposite and makes the banner appear (#3623/#3624 is about a DISMISSED banner faking a 0x0
  // "not occluded" — the mirror image of this). The reachability assert below is what keeps either
  // mistake from being read as a verdict about the feature.
  await clickSelector(send, '[data-cc-accept-all]');
  await sleep(600);

  // The ledger loads over the circuit, so the first read can land on the skeleton — and an empty
  // `rows` then reads exactly like «no subscriptions», which is a different claim. Wait for the page
  // to reach a state it can actually be asked about.
  for (let i = 0; i < 20; i++) {
    const settled = await evaluate(send, `!!document.querySelector('.sb-row-item, .sb-state')`);
    if (settled) break;
    await sleep(500);
  }

  // Assert WHERE we are before reading anything off it. Without this the probe happily reported
  // «nothing to remove» about the sign-in page — a true statement about the wrong object.
  const where = await evaluate(send, `document.location.pathname`);
  console.log(`landed: ${where}`);
  if (where !== ROUTE) return fail(`WRONG-PAGE — expected ${ROUTE}, landed on ${where} (login did not take?)`);

  let state = JSON.parse(await evaluate(send, READ));
  if (state.denied && state.rows.length === 0) return fail('DENIED-OR-EMPTY — not a platform admin, or no subscriptions', state);

  // The subject to act on: a row that HAS a discount and therefore must carry the key.
  const idx = state.rows.findIndex(r => r.discount);
  if (idx < 0) return fail('NO-DISCOUNTED-ROW — nothing to remove; grant one first', state);
  const before = state.rows[idx];
  console.log(`subject: ${before.label.trim()} | discount: ${before.discount.trim()} | keys: ${JSON.stringify(before.keys)}`);

  // The positive half of the absence assertion below: the key must be THERE before it can be pressed.
  if (before.keys.length === 0) return fail('NO-REMOVE-KEY — the discounted row offers nothing', before);

  // «Зняти» is first on the row (spec: the take-weighted key stays rightmost).
  const removeNth = [...state.rows.slice(0, idx)].reduce((n, r) => n + r.keys.length, 0);
  if (!await clickSelector(send, 'button.sb-act', removeNth)) return fail('CLICK-FAILED (remove key)');
  await sleep(1200);

  state = JSON.parse(await evaluate(send, READ));
  const opened = state.rows[idx];
  if (!opened.hasConfirm) return fail('NO-CONFIRM — the key did nothing', opened);
  console.log(`confirm: ${opened.confirmText.replace(/\s+/g, ' ').trim()}`);

  // Nothing may be gone yet — a confirm that has already acted is not a confirm.
  if (!opened.discount) return fail('ACTED-BEFORE-CONFIRM', opened);

  // Assert the key is REACHABLE before pressing it. A click dispatched at coordinates another element
  // owns is swallowed silently, and «the discount survived» is then a verdict about an overlay.
  const reach = JSON.parse(await evaluate(send, `(() => {
    const e = document.querySelector('button.sb-key-danger');
    const b = e.getBoundingClientRect();
    const top = document.elementFromPoint(b.left + b.width / 2, b.top + b.height / 2);
    return JSON.stringify({ w: b.width, h: b.height, reached: e === top || e.contains(top), by: top ? top.tagName + '.' + top.className : null });
  })()`));
  if (!reach.w || !reach.h) return fail('CONFIRM-KEY-COLLAPSED — a 0x0 key is an untested state, not a tested one', reach);
  if (!reach.reached) return fail(`CONFIRM-KEY-OCCLUDED by ${reach.by}`, reach);

  if (!await clickSelector(send, 'button.sb-key-danger')) return fail('CLICK-FAILED (confirm)');

  // Poll rather than sleep a fixed amount: the mutation is followed by a full re-read of the ledger,
  // and a read taken mid-flight shows the discount still there — indistinguishable from a click that
  // did nothing, which is the verdict this probe exists to get right.
  for (let i = 0; i < 24; i++) {
    state = JSON.parse(await evaluate(send, READ));
    const r = state.rows.find(x => x.label === before.label);
    if (r && (!r.discount || r.error)) break;
    await sleep(500);
  }
  const after = state.rows.find(r => r.label === before.label);
  if (!after) return fail('ROW-VANISHED — a removal must not drop the subscription', state);
  if (after.discount) return fail('DISCOUNT-SURVIVED — the confirm reported nothing', after);
  if (after.keys.some(k => k === before.keys[0])) return fail('REMOVE-KEY-SURVIVED — the row still offers it', after);

  console.log(`after:   ${after.label.trim()} | discount: ${after.discount} | keys: ${JSON.stringify(after.keys)}`);
  console.log('RESULT: PASS — the discount was lifted through a real click, and the key went with it');
  ws.close();
  process.exit(0);
})().catch(e => { console.error('RESULT: ERROR', e); process.exit(1); });
