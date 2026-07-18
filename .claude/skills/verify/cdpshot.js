// Raw CDP screenshot — version-independent (bypasses the playwright/chromium version drift).
// Usage: node cdpshot.js <wsPort> <baseUrl> <email> <password> <outDir> <W>x<H> <route1> <route2> ...
// Launch chromium first:  chromium --headless=new --no-sandbox --remote-debugging-port=<wsPort> --user-data-dir=/tmp/cdp about:blank &
const WS = require('ws');
const http = require('http');
const fs = require('fs');

const [port, base, email, pass, outDir, vp, ...routes] = process.argv.slice(2);
const [W, H] = vp.split('x').map(Number);

function httpGet(path) {
  return new Promise((res, rej) => {
    http.get(`http://127.0.0.1:${port}${path}`, r => {
      let d = ''; r.on('data', c => d += c); r.on('end', () => res(d));
    }).on('error', rej);
  });
}

function connect(url) {
  return new Promise((res, rej) => {
    const ws = new WS(url, { perMessageDeflate: false, maxPayload: 256 * 1024 * 1024 });
    ws.on('open', () => res(ws)); ws.on('error', rej);
  });
}

async function main() {
  // find/open a page target
  let list = JSON.parse(await httpGet('/json/list'));
  let page = list.find(t => t.type === 'page');
  if (!page) { await httpGet('/json/new'); list = JSON.parse(await httpGet('/json/list')); page = list.find(t => t.type === 'page'); }
  const ws = await connect(page.webSocketDebuggerUrl);

  let idc = 0; const pend = new Map(); const events = [];
  ws.on('message', m => {
    const msg = JSON.parse(m);
    if (msg.id && pend.has(msg.id)) { pend.get(msg.id)(msg.result); pend.delete(msg.id); }
    else if (msg.method) events.push(msg);
  });
  const send = (method, params = {}) => new Promise(r => { const id = ++idc; pend.set(id, r); ws.send(JSON.stringify({ id, method, params })); });

  await send('Page.enable');
  await send('Runtime.enable');
  const sleep = ms => new Promise(r => setTimeout(r, ms));

  // #3013 — THE SHOT MUST NOT COME FROM CACHE. The browser container outlives dev-server rebuilds, so
  // without this it re-serves the previous FlowOS.Web.styles.css and a brand-new .razor.css rule appears
  // NOT TO WORK AT ALL — while the server is serving the correct bundle. That failure is convincing and
  // cuts both ways: it looks exactly like CSS that does not apply (so you rewrite working code chasing a
  // phantom), and it equally lets you screenshot a change that never applied and call it verified.
  // Hit live on #2944. The skill already proves the SERVER is fresh (readlink /proc/PID/exe); this is the
  // other half of the same question, and there is no reason a verification shooter should ever read a
  // cache. Tell that it is the cache and not your selector: another rule from the SAME new file also
  // fails to apply.
  await send('Network.enable');
  await send('Network.setCacheDisabled', { cacheDisabled: true });

  // #176: this chromium instance/profile is typically reused across separate cdpshot.js invocations
  // (same --user-data-dir) — without an explicit cookie clear, a still-valid session from a PREVIOUS
  // invocation's account silently wins the login redirect, and every subsequent shot for a DIFFERENT
  // account/password combo actually captures the earlier account's session instead (confusing: looks
  // like a gate-pass failure or wrong-account bug, but is really a stale-cookie carryover).
  await send('Network.clearBrowserCookies');

  async function nav(url) { await send('Page.navigate', { url }); await sleep(2500); }

  // 1) go somewhere that requires auth → app redirects to the login page
  await nav(base + '/me/feed');
  await sleep(1500);
  // 2) fill + submit the login form (works for a standard POST form; also dispatches input events for Blazor)
  await send('Runtime.evaluate', { expression: `(() => {
    const e = document.querySelector('input[name=\"Email\"]'); const p = document.querySelector('input[name=\"Password\"]');
    if (!e || !p) return 'no-login-form';
    function set(el, v){ el.value = v; el.dispatchEvent(new Event('input',{bubbles:true})); el.dispatchEvent(new Event('change',{bubbles:true})); }
    set(e, ${JSON.stringify(email)}); set(p, ${JSON.stringify(pass)});
    const f = document.querySelector('form#af') || e.closest('form');
    const btn = document.querySelector('button.adk-confirm');
    if (btn) btn.click(); else if (f) f.submit();
    return 'submitted';
  })()`, returnByValue: true });
  await sleep(3500);

  // 2b) disciplines hard-gate (#176): pass it with REAL CDP mouse clicks (Blazor Server ignores JS
  //     el.click() that doesn't come from a trusted event; a dispatched mousePressed/Released is
  //     trusted). Selects by STRUCTURE (.disc-gate .chips .chip / .dk-act--save), not discipline-name
  //     text — the earlier text-regex approach silently broke under Ukrainian localization and any
  //     discipline-list change. Verifies .disc-gate is actually gone afterward instead of assuming the
  //     click worked, so a failed gate-pass is a loud warning, not a screenshot of the still-gated page.
  async function clickSelector(selector, nth = 0) {
    const r = await send('Runtime.evaluate', { expression: `(() => {
      const els = [...document.querySelectorAll(${JSON.stringify(selector)})].filter(e => e.offsetParent !== null);
      const el = els[${nth}];
      if (!el) return '';
      const b = el.getBoundingClientRect();
      return JSON.stringify({ x: b.left + b.width / 2, y: b.top + b.height / 2 });
    })()`, returnByValue: true });
    const v = r?.result?.value;
    if (!v) return false;
    const { x, y } = JSON.parse(v);
    await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
    await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
    return true;
  }
  const gateCheck = await send('Runtime.evaluate', {
    expression: `!!document.querySelector('.disc-gate')`, returnByValue: true });
  if (gateCheck?.result?.value) {
    await clickSelector('.disc-gate .chips .chip:not(.chip--on)', 0);
    await sleep(1200);
    await clickSelector('.disc-gate .chips .chip:not(.chip--on)', 0); // re-query: the first click re-renders the list
    await sleep(1200);
    await clickSelector('.dk-act--save');
    await sleep(3500);
    const stillGated = await send('Runtime.evaluate', {
      expression: `!!document.querySelector('.disc-gate')`, returnByValue: true });
    if (stillGated?.result?.value)
      console.error('WARNING: disciplines gate-pass did not clear — screenshots below may still show the gate. Consider FLOWOS_SEED_PROFILE=demo + a pre-seeded account instead (see SKILL.md).');
  }

  // 3) mobile viewport
  await send('Emulation.setDeviceMetricsOverride', { width: W, height: H, deviceScaleFactor: 2, mobile: true });

  for (const route of routes) {
    await nav(base + route);
    await sleep(1800);
    const shot = await send('Page.captureScreenshot', { format: 'png', captureBeyondViewport: true });
    const name = route.replace(/\//g, '-').replace(/^-/, '') || 'root';
    const out = `${outDir}/live-${name}.png`;
    fs.writeFileSync(out, Buffer.from(shot.data, 'base64'));
    console.log('captured', out);
  }
  ws.close();
  process.exit(0);
}
main().catch(e => { console.error('ERR', e.message); process.exit(1); });
