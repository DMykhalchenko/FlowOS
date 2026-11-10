// SPDX-License-Identifier: Apache-2.0
// #8226 / #8398 — logs in and prints the hrefs and ids near a given text on a route.
// Usage: node probe-8226-find-slot.js <wsPort> <baseUrl> <email> <password> <route> <text> [clickSelector]
const H = require('./_harness');
H.run(async () => {
  const a = H.args(['port', 'base', 'email', 'pass', 'route', 'text', 'click']);
  const s = await H.open(a);
  await s.goto(a.route, { settle: 3500 });
  if (a.click) { await s.eval(`(() => { const el = [...document.querySelectorAll(${JSON.stringify(a.click)})].find(e => e.textContent.includes(${JSON.stringify(a.text)})); if (el) el.click(); return !!el; })()`); await s.sleep(2500); }
  const out = await s.eval(`(() => { const t = ${JSON.stringify(a.text)}; const el = [...document.querySelectorAll('*')].reverse().find(e => e.children.length === 0 && e.textContent.includes(t)); if (!el) return 'text not found'; let n = el, hits = []; for (let i = 0; i < 6 && n; i++, n = n.parentElement) hits.push(n.tagName + ' ' + [...n.attributes].map(a => a.name + '=' + a.value.slice(0, 80)).join(' ')); return hits.join(' | '); })()`);
  console.log(out);
  s.check(`the text «${a.text}» is on ${a.route}`, out !== 'text not found');
  console.log(await s.eval(`JSON.stringify([...document.querySelectorAll('a[href]')].map(a => a.getAttribute('href')).filter(h => /[0-9a-f]{8}-[0-9a-f]{4}/.test(h)).slice(0, 8))`));
  s.close();
});
