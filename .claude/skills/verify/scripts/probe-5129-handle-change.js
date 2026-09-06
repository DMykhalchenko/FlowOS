// SPDX-License-Identifier: Apache-2.0
// #5129 — the DoD's "real click, live database" half for the practitioner's public handle.
//
// Three acts against a live dev server + Postgres:
//   1. commit a MALFORMED handle → the invalid state, carrying the domain sentence and NOT an EF
//      internal message. This act cannot be replaced by a component test: the real repository parses
//      the slug inside its EF query predicate, and only a live database exercises that.
//   2. commit a handle ANOTHER profile already holds → the taken state appears and nothing is written.
//   3. commit a free handle → the free state AND the broken-link warning naming the OLD url appear.
//   4. press the dock's «Зберегти» → the handle is persisted (caller reads the DB back).
//
// Usage: node probe-5129-handle-change.js <cdpPort> <baseUrl> <email> <password> <takenSlug> <freeSlug>
const { connect, setup, nav, evaluate, sleep, fillAndSubmitLogin, passDisciplinesGate, isDisciplinesGateActive } =
  require('./_cdp.js');

const [, , port, base, email, password, takenSlug, freeSlug] = process.argv;

const EDIT = '/practitioner/profile/edit';
const FIELD = 'input[name="practitioner-slug"]';

// A Blazor-bound input: assigning .value alone leaves the DOM and the component disagreeing, and a
// synthetic key event never reaches the binding at all. Set the value, then dispatch input AND change
// — FlowLineField commits on `change`, which is exactly what this feature's availability check hangs off.
const commit = (slug) => `(() => {
  const el = document.querySelector('${FIELD}');
  if (!el) return 'NO FIELD';
  el.value = ${JSON.stringify(slug)};
  el.dispatchEvent(new Event('input', { bubbles: true }));
  el.dispatchEvent(new Event('change', { bubbles: true }));
  return 'ok';
})()`;

const readStates = `(() => ({
  taken: !!document.querySelector('.pbe-slug-taken'),
  statusText: document.querySelector('.pbe-slug-taken')?.textContent?.trim() ?? null,
  free: !!document.querySelector('.pbe-slug-free'),
  warning: document.querySelector('.pbe-slug-warning')?.textContent?.trim() ?? null,
  fieldValue: document.querySelector('${FIELD}')?.value ?? null,
}))()`;

(async () => {
  const { send: cdp } = await connect(port);
  await setup(cdp);

  await nav(cdp, `${base}/account/sign-in`);
  await fillAndSubmitLogin(cdp, email, password);
  await sleep(1500);
  if (await isDisciplinesGateActive(cdp)) await passDisciplinesGate(cdp);

  await nav(cdp, `${base}${EDIT}`);
  await sleep(1500);

  const loaded = JSON.parse(await evaluate(cdp, `JSON.stringify(${readStates})`));
  console.log(`loaded handle: ${loaded.fieldValue}`);
  // The positive half of every absence assertion below: the field itself must be there.
  if (!loaded.fieldValue) { console.log('FAIL — no handle field on the page'); process.exit(2); }
  console.log(`loaded states: taken=${loaded.taken} free=${loaded.free} warning=${loaded.warning !== null}`);

  // ── Act 0 — a malformed handle. The line must carry the domain sentence; an "Error: ..." prefix
  // means DomainErrorLocalizer fell through, i.e. something non-domain reached it (the EF wrap).
  console.log(await evaluate(cdp, commit('not a slug')));
  await sleep(1500);
  const afterBad = JSON.parse(await evaluate(cdp, `JSON.stringify(${readStates})`));
  console.log(`after malformed: shown=${afterBad.taken} free=${afterBad.free}`);
  console.log(`malformed message: ${afterBad.statusText}`);
  if (afterBad.statusText && /^Error: /.test(afterBad.statusText)) {
    console.log('FAIL — a raw error code reached the user; the shape was not parsed before the lookup');
    process.exit(2);
  }

  // ── Act 1 — a handle another profile holds.
  console.log(await evaluate(cdp, commit(takenSlug)));
  await sleep(1500);
  const afterTaken = JSON.parse(await evaluate(cdp, `JSON.stringify(${readStates})`));
  console.log(`after taken "${takenSlug}": taken=${afterTaken.taken} free=${afterTaken.free} warning=${afterTaken.warning !== null}`);

  // ── Act 2 — a free handle.
  console.log(await evaluate(cdp, commit(freeSlug)));
  await sleep(1500);
  const afterFree = JSON.parse(await evaluate(cdp, `JSON.stringify(${readStates})`));
  console.log(`after free "${freeSlug}": taken=${afterFree.taken} free=${afterFree.free}`);
  console.log(`warning: ${afterFree.warning}`);

  // ── Act 3 — the dock's Save. A real click on the real key, not the handler.
  const saved = await evaluate(cdp, `(() => {
    const key = document.querySelector('.dk-act--save') || [...document.querySelectorAll('button')]
      .find(b => /Зберегти|Save/.test(b.textContent));
    if (!key) return 'NO SAVE KEY';
    key.click();
    return 'clicked';
  })()`);
  console.log(`save: ${saved}`);
  await sleep(2500);
  console.log(`landed on: ${await evaluate(cdp, 'location.pathname')}`);
  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
