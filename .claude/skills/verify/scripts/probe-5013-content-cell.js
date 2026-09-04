// FlowOS#5013 — does the «Сторінки» cell actually reach the Practitioner Content Hub?
//
// A screenshot cannot answer this: the cell LOOKS identical whichever editor its rows lead to, and the
// failure being fixed is precisely a route, not a rendering. So this probe CLICKS a row and reads the
// URL the click produced, for both facets in one run.
//
// Usage: node probe-5013-content-cell.js <wsPort> <baseUrl>
const { connect, setup, nav, sleep, evaluate, clickSelector, fillAndSubmitLogin,
        isDisciplinesGateActive, passDisciplinesGate, setDeviceMetrics, clearCookies } = require('./_cdp');

const [port, base] = process.argv.slice(2);

const ACCOUNTS = [
  { email: 's6.teacher@demo.flowos.ua', pass: 'Demo!S6#2026', label: 'TEACHER', expect: '/practitioner/content/', forbid: '/admin/content/' },
  { email: 's7.host@demo.flowos.ua',    pass: 'Demo!S7#2026', label: 'HOST',    expect: '/admin/content/',        forbid: '/practitioner/content/' },
];

async function run(send, acc) {
  console.log(`\n=== ${acc.label} (${acc.email}) ===`);
  await clearCookies(send);
  await nav(send, `${base}/account/sign-in`, 2500);
  const login = await fillAndSubmitLogin(send, acc.email, acc.pass);
  console.log(`login: ${login}`);
  await sleep(3000);

  if (await isDisciplinesGateActive(send)) {
    console.log('disciplines gate active — attempting pass');
    await passDisciplinesGate(send);
    await sleep(2500);
    console.log(`gate still active after pass: ${await isDisciplinesGateActive(send)}`);
  }

  // ?group=content pre-activates the cell (#1986/#2479) instead of driving the ring by hand.
  await nav(send, `${base}/me/feed?group=content`, 3500);
  await sleep(2500);

  // The POSITIVE half of every assertion below: where we actually are, and that the cell rendered at
  // all. An empty row list and a cell that never bound are indistinguishable without this.
  const where = await evaluate(send, 'location.pathname + location.search');
  const rows = await evaluate(send, `document.querySelectorAll('.fd-ct .fd-item').length`);
  const titles = await evaluate(send,
    `JSON.stringify([...document.querySelectorAll('.fd-ct .fd-item')].map(e => e.innerText.split('\\n')[0]).slice(0, 5))`);
  const createHref = await evaluate(send, `(document.querySelector('.fd-ct a.asr') || {}).href || ''`);
  console.log(`at: ${where}`);
  console.log(`rows: ${rows}  titles: ${titles}`);
  console.log(`create link: ${createHref}`);

  if (rows === 0) {
    console.log(`RESULT ${acc.label}: NO ROWS — an empty cell proves nothing either way, seed a page first`);
    return;
  }

  const clicked = await clickSelector(send, '.fd-ct .fd-item .fc-card');
  console.log(`clicked a row: ${clicked}`);
  await sleep(3000);

  const after = await evaluate(send, 'location.pathname');
  // The editor's own markup differs between the two surfaces, so an empty h1 is not evidence of a
  // broken page — read what actually rendered instead of assuming one selector fits both.
  const rendered = await evaluate(send, `JSON.stringify({
    title: document.title,
    h1: ((document.querySelector('h1') || {}).innerText || '').slice(0, 60),
    titleInput: ((document.querySelector('input[name*="itle"], .fld input[type="text"]') || {}).value || '').slice(0, 60),
    text: (document.body.innerText || '').replace(/\\s+/g, ' ').slice(0, 140),
    error: !!document.querySelector('.blazor-error-ui:not([style*="display: none"]), .error-page')
  })`);
  console.log(`after click: ${after}`);
  console.log(`rendered: ${rendered}`);
  const ok = String(after).startsWith(acc.expect) && !String(after).startsWith(acc.forbid);
  console.log(`RESULT ${acc.label}: ${ok ? 'PASS' : 'FAIL'} — expected ${acc.expect}<id>, got ${after}`);
}

async function main() {
  const { ws, send } = await connect(port);
  await setup(send);
  await setDeviceMetrics(send, 390, 844);
  for (const acc of ACCOUNTS) await run(send, acc);
  ws.close();
}

main().catch(e => { console.error('ERR', e); process.exit(1); });
