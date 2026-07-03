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

  // 2b) disciplines hard-gate: pass it with REAL CDP mouse clicks (Blazor Server ignores JS el.click()
  //     that doesn't come from a trusted event; a dispatched mousePressed/Released is trusted). Pick two
  //     disciplines (one may not be enough to enable Save) then click Save/continue.
  async function clickByText(rx) {
    const r = await send('Runtime.evaluate', { expression: `(() => {
      const el = [...document.querySelectorAll('button,[role=button],span,div,a')]
        .find(e => (${rx}).test((e.textContent||'').trim()) && e.offsetParent !== null);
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
  await clickByText('/^(Hatha|Vinyasa|Yin|Alignment|Barre|Pilates|Meditation|Ashtanga)$/');
  await sleep(1200);
  await clickByText('/^(Vinyasa|Yin|Restorative|Meditation|Hatha)$/');
  await sleep(1200);
  await clickByText('/save|зберегти|continue|продовж/i');
  await sleep(3500);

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
