// SPDX-License-Identifier: Apache-2.0
// #8474 — the keyboard focus ring: Tab (real CDP key events, so :focus-visible applies) until the element matching <selector> holds focus,
// then report its computed outline and shoot the viewport. Prove the ring is --focus-ring (the text colour), not the old --take green.
// Usage: node probe-8474-focus.js <wsPort> <baseUrl> <email|-> <password> <outDir> <W>x<H> <theme> <route> <selector> [maxTabs]
const fs = require('fs');
const { connect, setup, nav, sleep, evaluate, fillAndSubmitLogin, setDeviceMetrics, setTheme } = require('./_cdp');

const [port, base, email, pass, outDir, vp, theme, route, selector, maxTabsArg] = process.argv.slice(2);
const [W, H] = vp.split('x').map(Number);
const maxTabs = Number(maxTabsArg) || 80;

async function tab(send) {
  for (const type of ['keyDown', 'keyUp'])
    await send('Input.dispatchKeyEvent', { type, key: 'Tab', code: 'Tab', windowsVirtualKeyCode: 9, nativeVirtualKeyCode: 9 });
}

async function main() {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(port);
  await setup(send);
  await setTheme(send, base, theme);
  if (email !== '-') {
    await nav(send, base + '/me/feed');
    await sleep(1500);
    await fillAndSubmitLogin(send, email, pass);
    await sleep(3500);
  }
  await setDeviceMetrics(send, W, H, { mobile: W < 1024 });
  await nav(send, base + route);
  await sleep(3000);

  const present = await evaluate(send, `document.querySelectorAll(${JSON.stringify(selector)}).length`);
  console.log(route, '->', await evaluate(send, 'location.pathname'), '| matches for', selector, ':', present);
  if (!Number(present)) { console.log('NO ELEMENT — nothing to focus; not a pass'); ws.close(); process.exit(2); }

  const probe = `(() => { const a = document.activeElement; if (!a || !a.matches(${JSON.stringify(selector)})) return null;
    const c = getComputedStyle(a); const root = getComputedStyle(document.documentElement);
    return JSON.stringify({ el: a.tagName.toLowerCase() + '.' + [...a.classList].join('.'), focusVisible: a.matches(':focus-visible'),
      outline: c.outlineStyle + ' ' + c.outlineWidth + ' ' + c.outlineColor, offset: c.outlineOffset,
      focusRingToken: root.getPropertyValue('--focus-ring').trim(), take: root.getPropertyValue('--take').trim(), sumi: root.getPropertyValue('--sumi').trim() }); })()`;

  let found = null;
  for (let i = 1; i <= maxTabs && !found; i++) {
    await tab(send);
    await sleep(60);
    found = await evaluate(send, probe);
    if (found) console.log('  focused after', i, 'Tab presses');
  }
  if (!found) { console.log('NEVER REACHED', selector, 'in', maxTabs, 'Tab presses — not a pass'); ws.close(); process.exit(3); }
  console.log('  ', found);
  await sleep(300);
  await evaluate(send, `document.activeElement.scrollIntoView({block:'center'})`);
  await sleep(400);
  const out = `${outDir}/focus-${route.replace(/[^a-z0-9]+/gi, '-')}-${selector.replace(/[^a-z0-9]+/gi, '')}-${vp}-${theme}.png`;
  const shot = await send('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(out, Buffer.from(shot.data, 'base64'));
  console.log('  captured', out);
  ws.close();
  process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
