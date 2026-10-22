// SPDX-License-Identifier: Apache-2.0
// The width of the page body next to the rail (D46-N6, owner 2026-10-22): for each route prints the box of `.flow-content` and of its first element child, so «the body runs from the rail to the right edge» is a number.
// Usage: node probe-page-width.js <wsPort> <baseUrl> <email> <password> <W>x<H> <route> [<route> ...]
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics } = require('./_cdp');

const [port, base, email, pass, vp, ...routes] = process.argv.slice(2);
const [W, H] = vp.split('x').map(Number);

async function main() {
  const { ws, send } = await connect(port);
  await setup(send);
  await nav(send, base + '/me/feed');
  await sleep(1500);
  await fillAndSubmitLogin(send, email, pass);
  await sleep(3500);
  await setDeviceMetrics(send, W, H, { mobile: false });
  for (const r of routes) {
    await nav(send, base + r);
    await sleep(2500);
    const v = await evaluate(send, `(() => {
      const c = document.querySelector('.flow-content'); if (!c) return 'no .flow-content';
      const rail = document.querySelector('.frl'); const rr = rail ? rail.getBoundingClientRect() : null;
      const cb = c.getBoundingClientRect(); const f = c.firstElementChild; const fb = f ? f.getBoundingClientRect() : null;
      const first = f ? (f.className || f.tagName) : '-';
      const cs = f ? getComputedStyle(f) : null;
      return JSON.stringify({ rail: rr && Math.round(rr.right), content: [Math.round(cb.left), Math.round(cb.width)], first, box: fb && [Math.round(fb.left), Math.round(fb.width)], maxWidth: cs && cs.maxWidth, free: fb && Math.round(innerWidth - rr.right - fb.width) });
    })()`);
    console.log(r.padEnd(34), v);
  }
  ws.close();
  process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
