// FlowOS#6696 — public ↔ app navigation, live, with REAL clicks (CDP mouse events, not el.click()).
// Positive controls sit in the same run as every absence assertion.
//
// Usage: node probe-6696-public-app-navigation.js <wsPort> <baseUrl> <outDir> <ownSlotId> <studioSlug> <venuelessSlotId>
const fs = require('fs');
const { connect, setup, setTheme, nav, sleep, evaluate, fillAndSubmitLogin, clickSelector,
        isDisciplinesGateActive, passDisciplinesGate, setDeviceMetrics, clearCookies } = require('./_cdp');

const [port, base, out, ownSlot, studioSlug, venuelessSlot] = process.argv.slice(2);
const HOST = { email: 'stand.host@demo.flowos.ua', pass: 'Demo!Stand#2026' };
const STUDENT = { email: 's2.student@demo.flowos.ua', pass: 'Demo!S2#2026' };

let failed = 0;
const check = (name, ok, detail = '') => { console.log(`${ok ? 'PASS' : 'FAIL'}  ${name}${detail ? '  — ' + detail : ''}`); if (!ok) failed++; };
const where = send => evaluate(send, 'location.pathname + location.search');
const shot = async (send, name) => {
  const r = await send('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(`${out}/${name}.png`, Buffer.from(r.data, 'base64'));
};

async function login(send, acc) {
  await clearCookies(send);
  await nav(send, `${base}/account/sign-in`, 7000);
  console.log('login', acc.email, await fillAndSubmitLogin(send, acc.email, acc.pass));
  await sleep(3000);
  if (await isDisciplinesGateActive(send)) { console.log('gate passed:', await passDisciplinesGate(send)); await sleep(2500); }
}

(async () => {
  fs.mkdirSync(out, { recursive: true });
  const { send } = await connect(port);
  await setup(send);

  // ── A. The class's owner (stand.host is the instructor of every class on the stand).
  await setDeviceMetrics(send, 390, 844);
  await login(send, HOST);
  await nav(send, `${base}/me/event/${ownSlot}`, 3500);
  const href = await evaluate(send, `document.querySelector('a.ev-public-link')?.getAttribute('href') ?? ''`);
  check('A1 owner sees «Переглянути публічно» on own class', href === `/s/${studioSlug}/book/${ownSlot}`, href);
  check('A2 positive control: the dock is rendered (page is not blank)', await evaluate(send, `!!document.querySelector('.dock, .dk-key, .ev-hero')`));
  for (const theme of ['light', 'dark']) {
    await setTheme(send, base, theme);
    await nav(send, `${base}/me/event/${ownSlot}`, 3000);
    await shot(send, `A-m-${theme}-eventdetail-owner`);
  }
  await setTheme(send, base, 'light');
  await nav(send, `${base}/me/event/${ownSlot}`, 3000);
  check('A3 real click lands on the public page', await clickSelector(send, 'a.ev-public-link'));
  await sleep(3500);
  const p1 = await where(send);
  check('A4 landed on /s/{slug}/book/{id}', p1 === `/s/${studioSlug}/book/${ownSlot}`, p1);
  check('A5 public page is on LandingLayout (header + main)', await evaluate(send, `!!document.querySelector('header.lp-nav') && !!document.querySelector('main#lp-main')`));
  check('A6 signed-in header shows «У застосунок», not sign-in/register',
    await evaluate(send, `!!document.querySelector('header.lp-nav a.lp-nav-app[href="/me/feed"]') && !document.querySelector('header.lp-nav a[href^="/account/sign-in"]')`));
  await shot(send, 'A-m-light-public-booking-signedin');
  check('A7 real click «У застосунок» goes back into the app', await clickSelector(send, 'header.lp-nav a.lp-nav-app'));
  await sleep(3500);
  const p2 = await where(send);
  check('A8 landed on /me/feed', p2.startsWith('/me/feed'), p2);

  // 1440 + both themes of the header on a public page while signed in.
  await setDeviceMetrics(send, 1440, 900);
  for (const theme of ['light', 'dark']) {
    await setTheme(send, base, theme);
    await nav(send, `${base}/practitioners`, 3000);
    check(`A9 ${theme} 1440: «У застосунок» on /practitioners`, await evaluate(send, `!!document.querySelector('header.lp-nav a.lp-nav-app')`));
    await shot(send, `A-d-${theme}-practitioners-signedin`);
  }
  await setTheme(send, base, 'light');
  await setDeviceMetrics(send, 390, 844);
  await nav(send, `${base}/practitioners`, 3000);
  const overflow = await evaluate(send, `document.documentElement.scrollWidth > document.documentElement.clientWidth`);
  check('A10 390: no horizontal overflow on the public header with the app key', overflow === false);
  await shot(send, 'A-m-light-practitioners-signedin');

  // Venue-less: the owner-less path — stand.host does not own it, so NO link (negative control with its positive above).
  if (venuelessSlot) {
    await nav(send, `${base}/me/event/${venuelessSlot}`, 3500);
    const vh = await evaluate(send, `document.querySelector('a.ev-public-link')?.getAttribute('href') ?? ''`);
    check('A11 non-owner of a venue-less slot sees no link', vh === '', vh || '(absent)');
  }

  // ── B. A student: launcher → «Викладачі» → public directory.
  await setDeviceMetrics(send, 390, 844);
  await login(send, STUDENT);
  await nav(send, `${base}/me/feed`, 3500);
  // A fresh browser profile shows the cookie-consent banner, and it sits OVER the launcher's tiles: measured
  // with elementFromPoint at the «Викладачі» tile's centre, the element hit was .cc-keys, not the tile. A real
  // click there lands on the banner, so accept it the way a visitor would before driving the sheet.
  check('B0 real click «Прийняти всі» on the consent banner', await clickSelector(send, 'button[data-cc-accept-all]'));
  await sleep(800);
  check('B1 real click on dock «Меню»', await clickSelector(send, 'button.dk-key--menu'));
  await sleep(1500);
  const tiles = JSON.parse(await evaluate(send, `JSON.stringify([...document.querySelectorAll('a.ws-tile')].map(a => a.getAttribute('href') + '|' + a.textContent.trim()))`));
  console.log('tiles:', tiles);
  check('B2 student sheet has «Викладачі» → /practitioners', tiles.some(t => t.startsWith('/practitioners|')), tiles.join(' ; '));
  check('B3 student sheet has no «Дисципліни» tile any more', !tiles.some(t => t.includes('active=disciplines')));
  check('B4 still four tiles', tiles.length === 4, String(tiles.length));
  const rows = await evaluate(send, `document.querySelectorAll('div.ws-row').length`);
  check('B5 one row at 390 (no lone 5th tile)', rows === 1, String(rows));
  for (const theme of ['light', 'dark']) {
    await setTheme(send, base, theme);
    await nav(send, `${base}/me/feed`, 3000);
    await clickSelector(send, 'button.dk-key--menu');
    await sleep(1500);
    await shot(send, `B-m-${theme}-launcher-student`);
  }
  await setTheme(send, base, 'light');
  await nav(send, `${base}/me/feed`, 3000);
  await clickSelector(send, 'button.dk-key--menu');
  await sleep(1500);
  const hitEl = await evaluate(send, `(() => { const a = document.querySelector('a.ws-tile[href="/practitioners"]'); const b = a.getBoundingClientRect(); const e = document.elementFromPoint(b.left + b.width / 2, b.top + b.height / 2); return a.contains(e); })()`);
  check('B5b the tile is what is under the pointer (nothing overlays it)', hitEl === true);
  check('B6 real click on the «Викладачі» tile', await clickSelector(send, 'a.ws-tile[href="/practitioners"]'));
  await sleep(3500);
  const p3 = await where(send);
  check('B7 landed on /practitioners', p3 === '/practitioners', p3);
  check('B8 the directory lists at least one teacher (positive control)', await evaluate(send, `document.querySelectorAll('main#lp-main a[href^="/p/"]').length > 0`));
  const teacher = await evaluate(send, `document.querySelector('main#lp-main a[href^="/p/"]')?.getAttribute('href') ?? ''`);
  check('B9 real click on a teacher → public profile', teacher !== '' && await clickSelector(send, 'main#lp-main a[href^="/p/"]'));
  await sleep(3500);
  const p4 = await where(send);
  check('B10 landed on /p/{slug}', p4.startsWith('/p/'), p4);
  check('B11 «У застосунок» is offered there too', await evaluate(send, `!!document.querySelector('header.lp-nav a.lp-nav-app')`));

  // ── C. Anonymous control: same pages, unchanged auth keys, no app key.
  await clearCookies(send);
  await nav(send, `${base}/practitioners`, 3000);
  check('C1 anonymous sees sign-in + register', await evaluate(send, `!!document.querySelector('header.lp-nav a[href="/account/sign-in"]') && !!document.querySelector('header.lp-nav a[href="/account/sign-in?mode=register"]')`));
  check('C2 anonymous does NOT see «У застосунок»', await evaluate(send, `!document.querySelector('header.lp-nav a.lp-nav-app')`));
  await shot(send, 'C-m-light-practitioners-anon');

  console.log(failed === 0 ? '\nALL PASS' : `\n${failed} FAILED`);
  process.exit(failed === 0 ? 0 : 1);
})().catch(e => { console.error(e); process.exit(1); });
