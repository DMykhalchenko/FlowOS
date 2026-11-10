// SPDX-License-Identifier: Apache-2.0
// #8226 tail — shots of the routes left after groups 1-6; finds a plan id from the space page.
// Usage: node probe-8226-tail.js <wsPort> <baseUrl> <email> <password> <outDir> <W>x<H> <light|dark> <spaceSlug>
const H = require('./_harness');
H.run(async () => {
  const a = H.args(['port', 'base', 'email', 'pass', 'outDir', 'vp', 'theme', 'space']);
  const s = await H.open(a);
  await s.goto(`/s/${a.space}`);
  const plan = await s.eval(`(document.querySelector('a[href*="/buy/"]')||{}).getAttribute?.('href') || ''`);
  const slot = await s.eval(`(document.querySelector('a[href*="/book/"]')||{}).getAttribute?.('href') || ''`);
  console.log('plan link:', plan, 'book link:', slot);
  const routes = ['/calendar', '/practitioner/host-leases', '/discover', `/embed/s/${a.space}`];
  if (plan) routes.push(plan.replace(/^https?:\/\/[^/]+/, ''));
  for (const r of routes) {
    await s.goto(r);
    console.log(r, await s.eval(`JSON.stringify({ at: location.pathname, h: (document.querySelector('h1,h2')||{}).textContent?.trim().slice(0,60), txt: document.body.innerText.trim().slice(0,110).replace(/\\n/g,' / ') })`));
    await s.fullShot(`tail${r.replace(/[/{}]/g, '_')}`);
  }
  s.close();
});
