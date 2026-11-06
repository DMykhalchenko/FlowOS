// probe-9659-page-left-edge.js — FlowOS#9659: for every page column that capped its own width, the LEFT edge of the
// column minus the right edge of the rail (the board says 24) and the column's right edge, at 1440 and 1920.
// #9605 measured only the right edge. Usage: node probe-9659-page-left-edge.js <port> <baseUrl> <email> <password>
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp');

const PORT = Number(process.argv[2] || 9222);
const BASE = process.argv[3] || 'http://host.containers.internal:5000';
const EMAIL = process.argv[4];
const LOGIN_SECRET = process.argv[5];
if (!EMAIL || !LOGIN_SECRET) { console.error('usage: node probe-9659-page-left-edge.js <port> <baseUrl> <email> <password>'); process.exit(2); }

const ROUTES = [
  '/admin/demand', '/calendar', '/practitioner/schedule', '/me/feedback', '/me/account', '/me/messages',
  '/me/whats-new', '/me/notifications', '/practitioner/collaborations', '/practitioner/content',
  '/practitioner/content/new', '/settings', '/platform/roles', '/practitioner/venues',
  '/practitioner/find-hall', '/practitioner/find-space', '/practitioner/rent-charges',
  '/admin/settings/billing/plans',
];

const MEASURE = `(() => {
  const rail = document.querySelector('.flow-shell--rail nav, .flow-shell--rail [class*="rail"]');
  const content = document.querySelector('.flow-content');
  if (!rail || !content) return JSON.stringify({ railless: true, path: location.pathname });
  const railRight = Math.round(rail.getBoundingClientRect().right);
  const pick = [...content.querySelectorAll('*')].slice(0, 120)
    .find(e => /(^|\\s)[a-z]+-(shell|sheet)(\\s|$)/.test(e.className?.toString() ?? '') && e.getBoundingClientRect().width > 200);
  const el = pick ?? content.firstElementChild;
  const r = el.getBoundingClientRect();
  const ink = [...content.querySelectorAll('*')].filter(e => {
    const r2 = e.getBoundingClientRect();
    return r2.width > 0 && r2.height > 0 && r2.top < 500 && r2.top > 0 &&
      [...e.childNodes].some(n => n.nodeType === 3 && n.textContent.trim().length > 0);
  }).map(e => e.getBoundingClientRect().left);
  const inkLeft = ink.length ? Math.round(Math.min(...ink)) : null;
  const panel = document.querySelector('.fmd-pane, .fmd-detail, [class*="fmd-detail"]');
  const pr = panel && panel.getBoundingClientRect().width > 0 ? panel.getBoundingClientRect() : null;
  return JSON.stringify({
    path: location.pathname, el: (el.className?.toString() ?? '').split(/\\s+/).slice(0, 3).join('.'),
    railRight, left: Math.round(r.left), leftMinusRail: Math.round(r.left) - railRight,
    inkLeft, inkMinusRail: inkLeft === null ? null : inkLeft - railRight,
    right: Math.round(r.right), width: Math.round(r.width),
    panelLeft: pr ? Math.round(pr.left) : null, vw: innerWidth,
  });
})()`;

(async () => {
  const { send } = await connect(PORT);
  await setup(send);
  for (const vw of [1440, 1920]) {
    await setDeviceMetrics(send, vw, 1000);
    await nav(send, `${BASE}/calendar`, 3000);
    if (await fillAndSubmitLogin(send, EMAIL, LOGIN_SECRET) === 'ok') await sleep(2500);
    for (const route of ROUTES) {
      await nav(send, `${BASE}${route}`, 2800);
      const out = JSON.parse(await evaluate(send, MEASURE));
      console.log(JSON.stringify({ route, vw, ...out }));
    }
  }
  process.exit(0);
})().catch(e => { console.error('ERR', e.message); process.exit(1); });
