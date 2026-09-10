// SPDX-License-Identifier: Apache-2.0
// #5514 — the DoD's "real click, live database" half for the practitioner's social links.
//
// Four acts against a live dev server + Postgres:
//   1. the «Соцмережі» category exists in the edit drum's ring and opens, with all seven rows.
//   2. an UNRESOLVABLE value is refused on its own row, and only that row.
//   3. a handle and a URL are committed and the dock's «Зберегти» is really clicked — the caller
//      reads the database back to see what was stored (the handle must arrive NORMALIZED).
//   4. the public /p/{slug} page then renders one BRAND KEY per configured network on the pub-plate
//      toolbar, before the emphasized «Поділитись» (owner ruling 2026-09-10), each with rel="me",
//      target=_blank and an accessible name — and no key for a network that was never set.
//
// Usage: node probe-5514-social-links.js <cdpPort> <baseUrl> <email> <password> <publicSlug>
const { connect, setup, nav, evaluate, sleep, fillAndSubmitLogin, passDisciplinesGate, isDisciplinesGateActive } =
  require('./_cdp.js');

const [, , port, base, email, password, publicSlug] = process.argv;

const EDIT = '/practitioner/profile/edit?active=social';

// A Blazor-bound input: assigning .value alone leaves the DOM and the component disagreeing, and a
// synthetic key event never reaches the binding. Set the value, then dispatch input AND change —
// FlowLineField commits on `change`, which is what the per-row validation hangs off.
const commit = (network, value) => `(() => {
  const el = document.querySelector('input[name="practitioner-social-${network}"]');
  if (!el) return 'NO FIELD ${network}';
  el.value = ${JSON.stringify(value)};
  el.dispatchEvent(new Event('input', { bubbles: true }));
  el.dispatchEvent(new Event('change', { bubbles: true }));
  return 'ok';
})()`;

const readEditor = `(() => ({
  rows: [...document.querySelectorAll('input[name^="practitioner-social-"]')].map(i => i.name.replace('practitioner-social-','')),
  // .psl-row-error, not .flow-inline-message-error: the app-wide SignalR reconnect banner carries the
  // latter too, so the broad selector reports a dropped circuit as a refused value.
  errors: [...document.querySelectorAll('.psl-row-error')].map(e => e.textContent.trim()),
  disconnected: !!document.querySelector('#components-reconnect-modal.components-reconnect-show'),
  values: Object.fromEntries([...document.querySelectorAll('input[name^="practitioner-social-"]')]
    .map(i => [i.name.replace('practitioner-social-',''), i.value])),
}))()`;

const readPublic = `(() => {
  const plate = [...document.querySelectorAll('.pub-plate > *')].map(e => e.className);
  const keys = [...document.querySelectorAll('.pub-plate .pub-ak-social')].map(a => ({
    aria: a.getAttribute('aria-label'),
    href: a.getAttribute('href'),
    rel: a.getAttribute('rel'),
    target: a.getAttribute('target'),
    glyphs: a.querySelectorAll('svg').length,
    glyphHidden: a.querySelector('svg')?.getAttribute('aria-hidden') ?? null,
  }));
  return { plate, keys,
           socialIndex: plate.findIndex(c => (c||'').includes('pub-ak-social')),
           primIndex: plate.findIndex(c => (c||'').includes('pub-ak-prim')),
           // The region this shipped as first must be gone, not merely empty.
           legacyRegion: document.querySelectorAll('.pub-social-section').length };
})()`;

(async () => {
  const { send: cdp } = await connect(port);
  await setup(cdp);

  await nav(cdp, `${base}/account/sign-in`);
  await fillAndSubmitLogin(cdp, email, password);
  await sleep(1500);
  if (await isDisciplinesGateActive(cdp)) await passDisciplinesGate(cdp);

  // ── Act 1 — the category opens and carries every network.
  await nav(cdp, `${base}${EDIT}`);
  await sleep(2000);
  const loaded = JSON.parse(await evaluate(cdp, `JSON.stringify(${readEditor})`));
  console.log(`rows: ${loaded.rows.join(', ')}`);
  if (loaded.rows.length !== 7) { console.log(`FAIL — expected 7 rows, got ${loaded.rows.length}`); process.exit(2); }
  if (loaded.errors.length) { console.log(`FAIL — errors on a freshly loaded editor: ${loaded.errors}`); process.exit(2); }

  // ── Act 2 — an unresolvable value is refused, on ITS row only. The positive half of the absence
  // assertion is in the same read: the OTHER six rows must still be error-free.
  console.log(await evaluate(cdp, commit('instagram', 'maria savchenko')));
  await sleep(1200);
  const afterBad = JSON.parse(await evaluate(cdp, `JSON.stringify(${readEditor})`));
  console.log(`after unresolvable: errors=${afterBad.errors.length} → ${JSON.stringify(afterBad.errors)}`);
  if (afterBad.errors.length !== 1) { console.log('FAIL — expected exactly one row to be refused'); process.exit(2); }
  if (/^Error: /.test(afterBad.errors[0])) { console.log('FAIL — a raw code reached the user'); process.exit(2); }

  // ── Act 3 — a handle and a URL, then the dock's real Save key.
  console.log(await evaluate(cdp, commit('instagram', '@maria')));
  await sleep(600);
  console.log(await evaluate(cdp, commit('telegram', 'https://t.me/maria')));
  await sleep(600);
  console.log(await evaluate(cdp, commit('website', 'https://maria.example/practice')));
  await sleep(900);
  const beforeSave = JSON.parse(await evaluate(cdp, `JSON.stringify(${readEditor})`));
  console.log(`before save: errors=${beforeSave.errors.length}`);
  if (beforeSave.errors.length) { console.log('FAIL — a valid value is still being refused'); process.exit(2); }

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

  // ── Act 4 — the public page. Anonymous is the real audience, so cookies are irrelevant here: the
  // page is [AllowAnonymous] and this session simply navigates to it.
  await nav(cdp, `${base}/p/${publicSlug}`);
  await sleep(2000);
  const pub = JSON.parse(await evaluate(cdp, `JSON.stringify(${readPublic})`));
  console.log(`plate: ${JSON.stringify(pub.plate)}`);
  console.log(`keys: ${JSON.stringify(pub.keys, null, 1)}`);

  if (pub.keys.length !== 3) { console.log(`FAIL — expected 3 brand keys on the plate, got ${pub.keys.length}`); process.exit(2); }
  if (pub.legacyRegion !== 0) { console.log('FAIL — the retired foot region still renders'); process.exit(2); }
  if (!(pub.socialIndex >= 0 && pub.primIndex >= 0 && pub.socialIndex < pub.primIndex)) {
    console.log('FAIL — the social keys do not sit before the emphasized Share key'); process.exit(2);
  }
  for (const k of pub.keys) {
    if (!k.rel?.split(' ').includes('me')) { console.log(`FAIL — ${k.aria} has no rel="me"`); process.exit(2); }
    if (k.target !== '_blank') { console.log(`FAIL — ${k.aria} does not open off-platform`); process.exit(2); }
    if (k.glyphs !== 1) { console.log(`FAIL — ${k.aria} carries ${k.glyphs} glyphs, expected 1`); process.exit(2); }
    // Icon-only: the name must be on the key, and the glyph must not announce it a second time.
    if (!k.aria) { console.log('FAIL — a brand key with no accessible name'); process.exit(2); }
    if (k.glyphHidden !== 'true') { console.log(`FAIL — ${k.aria}'s glyph is not aria-hidden`); process.exit(2); }
  }
  const named = pub.keys.map(k => k.aria).join(' | ');
  for (const absent of ['Facebook', 'TikTok', 'YouTube', 'Viber']) {
    if (named.includes(absent)) { console.log(`FAIL — ${absent} was never set but renders`); process.exit(2); }
  }
  console.log('PASS — all four acts');
  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
