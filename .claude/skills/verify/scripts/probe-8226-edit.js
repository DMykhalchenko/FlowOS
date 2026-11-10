// SPDX-License-Identifier: Apache-2.0
// #8226 — the slot edit routes: finds slot ids from the calendar, opens /practitioner/events/{id}/edit and /admin/schedule/{id}/edit.
// Usage: node probe-8226-edit.js <wsPort> <baseUrl> <email> <password> <outDir> <W>x<H> <light|dark> [id,id]
const H = require('./_harness');
H.run(async () => {
  const a = H.args(['port', 'base', 'email', 'pass', 'outDir', 'vp', 'theme', 'ids']);
  const s = await H.open(a);
  await s.goto('/calendar', { settle: 3000 });
  const links = await s.eval(`JSON.stringify([...new Set([...document.querySelectorAll('a[href]')].map(a=>a.getAttribute('href')).filter(h=>/\\/(events|schedule|book)\\/[0-9a-f-]{36}/.test(h)))].slice(0,8))`);
  console.log('slot links:', links);
  const ids = a.ids ? a.ids.split(',') : [...new Set((links.match(/[0-9a-f]{8}-[0-9a-f-]{27}/g) || []))].slice(0, 2);
  s.check('the calendar offers a slot to open', ids.length > 0);
  for (const id of ids) for (const r of [`/practitioner/events/${id}/edit`, `/admin/schedule/${id}/edit`]) {
    await s.goto(r, { settle: 3000 });
    console.log(r, await s.eval(`JSON.stringify({ at: location.pathname + location.search, h: (document.querySelector('h1,h2')||{}).textContent?.trim().slice(0,60), txt: document.body.innerText.trim().slice(0,160).replace(/\\n/g,' / ') })`));
    await s.fullShot(`edit${r.replace(/[/{}]/g, '_')}`);
  }
  s.close();
});
