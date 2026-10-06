// probe-6956-shop-settings.js — FlowOS#6956 (epic #6941): the «Товари» shop CATALOGUE left the feed and
// now lives in the `shop` settings category (page-canon §6 rule C). This drives the three behaviour
// changes against a live server, as a host of a demo studio:
//
//   1. REDIRECT (route) — /admin/shop/products          → /settings?active=shop
//   2. REDIRECT (fold)  — /me/feed?group=products        → /settings?active=shop
//   3. DISPATCH + resx  — /settings?active=shop renders ShopSettingsBody with REAL localized copy
//                         (locked «Магазин доступний у тарифі Pro» for a Free studio, or «Новий товар»
//                         for a Pro one) and NO raw resx keys ("Shop.Settings." / "Feed.Products") — the
//                         live proof of the added resx keys. «Товари» is absent from the feed ring.
//
// Each assertion is paired with a positive control in the same run (SKILL.md gate 3): the settings main
// must be non-empty, and the feed ring must be non-empty when we check «Товари» is not in it.
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp');

const PORT = Number(process.argv[2] || 9222);
const BASE = process.argv[3] || 'http://host.containers.internal:5000';
const EMAIL = process.env.PROBE_EMAIL || 'flow.kyiv@demo.flowos.ua';
const PASS = process.env.PROBE_PASS || 'Demo!Studio#2026';

const RING_TABS = `[...document.querySelectorAll('[role="tablist"] [role="tab"]')].map(t => t.textContent.trim())`;

async function ringTabs(send) {
  const seen = new Set();
  for (let i = 0; i < 14; i++) {
    for (const t of JSON.parse(await evaluate(send, `JSON.stringify(${RING_TABS})`))) seen.add(t);
    await evaluate(send, `document.querySelector('button[aria-label="Наступна стрічка"]')?.click()`);
    await sleep(350);
  }
  return [...seen];
}

async function urlAfter(send, path) {
  await nav(send, `${BASE}${path}`, 3500);
  await sleep(1800); // let the client-side replace-redirect settle
  return JSON.parse(await evaluate(send, `JSON.stringify(location.pathname + location.search)`));
}

(async () => {
  const { send, ws } = await connect(PORT);
  try {
    await setup(send);
    await setDeviceMetrics(send, 1440, 900);
    await nav(send, `${BASE}/account/sign-in`, 2500);
    if (await fillAndSubmitLogin(send, EMAIL, PASS) === 'already-signed-in')
      throw new Error('no sign-in door — run as a known account, not as whoever the session already is');

    // Shop is a HOST-facet surface; an /admin/* route reconciles the facet to Host first.
    await nav(send, `${BASE}/admin/settings`, 3000);
    await sleep(1200);
    await nav(send, `${BASE}/me/feed`, 3000);
    await sleep(1500);
    await evaluate(send, `(() => { [...document.querySelectorAll('button')].find(x => x.textContent.includes('Прийняти всі'))?.click(); })()`);
    await sleep(400);

    const tabs = await ringTabs(send);

    const routeRedirect = await urlAfter(send, '/admin/shop/products');
    const foldRedirect = await urlAfter(send, '/me/feed?group=products');

    // Door 3 — dispatch + resx on the settings body itself.
    await nav(send, `${BASE}/settings?active=shop`, 3500);
    await sleep(2000);
    const body = JSON.parse(await evaluate(send, `JSON.stringify({
      url: location.pathname + location.search,
      main: (document.querySelector('main')?.innerText || '').slice(0, 600)
    })`));

    // Catches BOTH classes of missing key this task hit: the body's own `Shop.Settings.*` copy AND the
    // settings-tree NODE label `Settings.Section.Shop` (which renders in the nav list, not the body).
    const rawKeyLeak = /Shop\.Settings\.|Feed\.Products|Feed\.GroupProducts|Settings\.Section\.Shop/.test(body.main);
    const localizedCopy = body.main.includes('Магазин доступний у тарифі Pro') // locked (Free)
      || body.main.includes('Новий товар');                                    // catalogue (Pro)

    const result = {
      account: EMAIL,
      ringControl_nonEmpty: tabs.length > 0,
      ring_hasProducts: tabs.includes('Товари'),
      redirect_route_adminShopProducts: routeRedirect,
      redirect_fold_feedGroupProducts: foldRedirect,
      settingsBody_url: body.url,
      settingsBody_hasLocalizedCopy: localizedCopy,
      settingsBody_rawKeyLeak: rawKeyLeak,
      settingsBody_mainHead: body.main.slice(0, 200),
    };

    const redirectsOk = routeRedirect.includes('/settings') && routeRedirect.includes('active=shop')
      && foldRedirect.includes('/settings') && foldRedirect.includes('active=shop');
    const pass = result.ringControl_nonEmpty && !result.ring_hasProducts
      && redirectsOk && localizedCopy && !rawKeyLeak;

    console.log(JSON.stringify(result, null, 2));
    console.log(pass ? '\nVERDICT: PASS — «Товари» left the feed for settings/shop; redirects + resx live-verified.'
                     : '\nVERDICT: FAIL — see the fields above.');
    process.exitCode = pass ? 0 : 2;
  } finally {
    ws.close();
  }
})();
