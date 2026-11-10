// SPDX-License-Identifier: Apache-2.0
// #8226 group 6 — live shots of the platform routes plus where each one lands and its first heading / main font.
// Usage: node probe-8226-g6.js <wsPort> <baseUrl> <email> <password> <outDir> <W>x<H> <light|dark>
const H = require('./_harness');
const ROUTES = ['/platform', '/platform/audit', '/platform/conversion-leads', '/platform/feedback', '/platform/integrations', '/platform/legal', '/platform/metrics', '/platform/notifications', '/platform/outbox', '/platform/practitioners', '/platform/privacy-requests', '/platform/roles', '/platform/studios', '/platform/subscriptions', '/platform/users'];
H.run(async () => {
  const a = H.args(['port', 'base', 'email', 'pass', 'outDir', 'vp', 'theme']);
  const s = await H.open(a);
  for (const r of ROUTES) {
    await s.goto(r);
    const info = await s.eval(`JSON.stringify({ at: location.pathname + location.search, h: (document.querySelector('h1,h2,.pg-title,.sh-title')||{}).textContent?.trim().slice(0,60), font: getComputedStyle(document.querySelector('h1,h2')||document.body).fontFamily.slice(0,30), txt: document.body.innerText.trim().slice(0,90).replace(/\\n/g,' / ') })`);
    console.log(r, info);
    s.check(`${r} stayed on the platform route`, JSON.parse(info).at.startsWith('/platform'), JSON.parse(info).at);
    await s.fullShot(r.replace(/[/{}]/g, '_'));
  }
  s.close();
});
