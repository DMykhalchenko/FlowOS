// probe-4614-shop-pro-gate.js — FlowOS#4614: does a NON-Pro studio actually reach Shop product
// management? The issue reports the full create form loading and working on a Free plan. This drives
// the three doors #3181/#3183 claim are shut, as a host of a demo studio with no subscription:
//
//   1. the RING       — «Товари» absent, «Розблокувати Pro» present (the #3183 upgrade affordance)
//   2. the ROUTE      — /admin/shop/products/new redirects to /me/feed, form never renders
//   3. the FOLD       — /me/feed?group=products lands on «Розблокувати Pro», not «Актуальне»
//
// Every assertion above is an ABSENCE, so each is paired with a positive control in the same run
// (SKILL.md gate 3): the ring must be non-empty, and the create form's own selector must be one that
// DOES match when the tenant is Pro. Run with --expect-pro after granting the tenant a subscription
// to see the probe report the opposite verdict — that is what proves it can say "no".
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp');

const PORT = Number(process.argv[2] || 9222);
const BASE = process.argv[3] || 'http://host.containers.internal:5000';
const EXPECT_PRO = process.argv.includes('--expect-pro');
const EMAIL = process.env.PROBE_EMAIL || 'flow.kyiv@demo.flowos.ua';
const PASS = process.env.PROBE_PASS || 'Demo!Studio#2026';

const RING_TABS = `[...document.querySelectorAll('[role="tablist"] [role="tab"]')].map(t => t.textContent.trim())`;

async function ringTabs(send) {
  // The ring is a peek-ring: only three cells are in the DOM at a time, so read the labels while
  // stepping it all the way round rather than trusting one snapshot.
  const seen = new Set();
  for (let i = 0; i < 14; i++) {
    for (const t of JSON.parse(await evaluate(send, `JSON.stringify(${RING_TABS})`))) seen.add(t);
    await evaluate(send, `document.querySelector('button[aria-label="Наступна стрічка"]')?.click()`);
    await sleep(350);
  }
  return [...seen];
}

(async () => {
  const { send, ws } = await connect(PORT);
  try {
    await setup(send);
    await setDeviceMetrics(send, 1440, 900);
    await nav(send, `${BASE}/account/sign-in`, 2500);
    if (await fillAndSubmitLogin(send, EMAIL, PASS) === 'already-signed-in')
      throw new Error('no sign-in door — this probe must run as a known account, not as whoever the session already is');
    // The Shop cells belong to the HOST facet, so a run left in the default student facet would find
    // «Товари» absent for a reason that has nothing to do with Pro — the wrong-facet false positive
    // claims.js warns about. An /admin/* route reconciles the facet to Host; do that first.
    await nav(send, `${BASE}/admin/settings`, 3000);
    await sleep(1500);
    await nav(send, `${BASE}/me/feed`, 3000);
    await sleep(2000);

    await evaluate(send, `(() => {
      const b = [...document.querySelectorAll('button')].find(x => x.textContent.includes('Прийняти всі'));
      b?.click();
    })()`);
    await sleep(400);

    const tabs = await ringTabs(send);

    // Door 2 — the route. Read where the browser ENDED UP, not where it was sent.
    await nav(send, `${BASE}/admin/shop/products/new`, 3500);
    await sleep(1500);
    const route = JSON.parse(await evaluate(send, `JSON.stringify({
      url: location.pathname + location.search,
      // the create form's own field — the positive half of "the form never renders"
      form: !!document.querySelector('form input[type="text"], form input[type="number"]'),
      heading: document.querySelector('h1, h2')?.textContent?.trim() ?? null
    })`));

    // Door 3 — the folded legacy route.
    await nav(send, `${BASE}/me/feed?group=products`, 3500);
    await sleep(2000);
    // The ring's [role=tab] elements are the §6a SECTIONS, not the cells, so the active CELL is read
    // from what the surface actually says. «Гроші» is the section that owns products AND pro-upgrade,
    // so the section alone cannot tell the two apart.
    const folded = JSON.parse(await evaluate(send, `JSON.stringify({
      section: document.querySelector('[role="tablist"] [role="tab"][aria-selected="true"]')?.textContent?.trim() ?? null,
      body: (document.querySelector('main')?.innerText || '').slice(0, 400)
    })`));

    const result = {
      account: EMAIL,
      expecting: EXPECT_PRO ? 'PRO (control run)' : 'NOT Pro',
      ringControl_nonEmpty: tabs.length > 0,
      ring_hasProducts: tabs.includes('Товари'),
      // Feed.GroupProUpgrade is «Pro» — the cell's LABEL. «Розблокувати Pro» is its body copy.
      ring_hasProUpgrade: tabs.includes('Pro'),
      ringTabs: tabs,
      route,
      folded,
    };

    const pass = EXPECT_PRO
      ? result.ringControl_nonEmpty && result.ring_hasProducts && route.form
        && route.url.startsWith('/admin/shop/products/new') && !folded.body.includes('Розблокувати Pro')
      : result.ringControl_nonEmpty && !result.ring_hasProducts && result.ring_hasProUpgrade
        && !route.form && route.url.startsWith('/me/feed')
        && folded.body.includes('Розблокувати Pro');

    console.log(JSON.stringify(result, null, 2));
    console.log(pass ? '\nVERDICT: PASS — behaviour matches the expectation above.'
                     : '\nVERDICT: FAIL — see the fields above.');
    process.exitCode = pass ? 0 : 2;
  } finally {
    ws.close();
  }
})();
