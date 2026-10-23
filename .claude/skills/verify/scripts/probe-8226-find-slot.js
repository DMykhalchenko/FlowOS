// SPDX-License-Identifier: Apache-2.0
// #8226 / #8398 — logs in and prints the hrefs and ids near a given text on a route.
// Usage: node probe-8226-find-slot.js <wsPort> <baseUrl> <email> <password> <route> <text>
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin } = require('./_cdp');

const [port, base, email, pass, route, text] = process.argv.slice(2);

async function main() {
  const { ws, send } = await connect(port);
  await setup(send);
  await nav(send, base + '/me/feed');
  await sleep(1500);
  await fillAndSubmitLogin(send, email, pass);
  await sleep(3500);
  await nav(send, base + route);
  await sleep(3500);
  const click = process.argv[8]; if (click) { await evaluate(send, `(() => { const el = [...document.querySelectorAll('${click}')].find(e => e.textContent.includes(${JSON.stringify(text)})); if (el) el.click(); return !!el; })()`); await sleep(2500); }
  const out = await evaluate(send, `(() => { const t = ${JSON.stringify(text)}; const el = [...document.querySelectorAll('*')].reverse().find(e => e.children.length === 0 && e.textContent.includes(t)); if (!el) return 'text not found'; let n = el, hits = []; for (let i = 0; i < 6 && n; i++, n = n.parentElement) hits.push(n.tagName + ' ' + [...n.attributes].map(a => a.name + '=' + a.value.slice(0, 80)).join(' ')); return hits.join(' | '); })()`);
  console.log(out);
  console.log(await evaluate(send, `JSON.stringify([...document.querySelectorAll('a[href]')].map(a => a.getAttribute('href')).filter(h => /[0-9a-f]{8}-[0-9a-f]{4}/.test(h)).slice(0, 8))`));
  ws.close();
  process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
