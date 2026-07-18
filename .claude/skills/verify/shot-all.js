// shot-all.js — sweep a manifest of routes × viewports × account and emit PNGs + a self-contained
// HTML contact sheet (#2011). Raw CDP (no Playwright — version-broken on this host), same transport
// as cdpshot.js: it logs in once per account, passes the disciplines hard-gate best-effort, then
// captures each route at each viewport. Data-URI thumbnails → the contact sheet is one shareable file.
//
// Launch chromium first:
//   /usr/bin/chromium --headless=new --no-sandbox --remote-debugging-port=<port> --user-data-dir=/tmp/cdp-all about:blank &
// Run:
//   node shot-all.js <port> <baseUrl> <outDir> [manifest.json]
// Manifest (optional) overrides the built-in ROUTES/ACCOUNTS. Shape:
//   { "accounts": { "student": {"email":"…","password":"…"} , "public": null },
//     "viewports": { "mobile": "390x844", "desktop": "1280x900" },
//     "routes": [ { "path": "/me/feed", "account": "student", "label": "Feed" }, … ] }

const WS = require('ws');
const http = require('http');
const fs = require('fs');

const [port, base, outDir, manifestPath] = process.argv.slice(2);
if (!port || !base || !outDir) {
  console.error('usage: node shot-all.js <port> <baseUrl> <outDir> [manifest.json]');
  process.exit(2);
}

// ── Built-in defaults (demo seed accounts; passwords are Demo!S{N}#2026) ──────────────────────────
const DEFAULTS = {
  accounts: {
    public: null,
    student: { email: 's2.student@demo.flowos.ua', password: 'Demo!S2#2026' },
    host: { email: 's7.host@demo.flowos.ua', password: 'Demo!S7#2026' },
  },
  viewports: { mobile: '390x844', desktop: '1280x900' },
  routes: [
    { path: '/', account: 'public', label: 'Landing' },
    { path: '/account/login', account: 'public', label: 'Login' },
    { path: '/me/feed', account: 'student', label: 'Feed — Актуальне' },
    { path: '/me/feed?group=discover', account: 'student', label: 'Feed — Discover' },
    { path: '/calendar', account: 'student', label: 'Calendar' },
    { path: '/me/profile', account: 'student', label: 'Student profile' },
    { path: '/me/settings', account: 'student', label: 'Student settings' },
    { path: '/me/membership', account: 'student', label: 'Membership' },
    { path: '/admin/schedule', account: 'host', label: 'Admin schedule' },
    { path: '/admin/crm', account: 'host', label: 'Admin CRM' },
  ],
};

const manifest = manifestPath && fs.existsSync(manifestPath)
  ? { ...DEFAULTS, ...JSON.parse(fs.readFileSync(manifestPath, 'utf8')) }
  : DEFAULTS;

const httpGet = p => new Promise((res, rej) => {
  http.get(`http://127.0.0.1:${port}${p}`, r => { let d = ''; r.on('data', c => d += c); r.on('end', () => res(d)); }).on('error', rej);
});
const connect = url => new Promise((res, rej) => {
  const ws = new WS(url, { perMessageDeflate: false, maxPayload: 256 * 1024 * 1024 });
  ws.on('open', () => res(ws)); ws.on('error', rej);
});
const sleep = ms => new Promise(r => setTimeout(r, ms));
const slug = s => s.replace(/[^a-z0-9]+/gi, '-').replace(/^-|-$/g, '').toLowerCase() || 'root';

async function main() {
  fs.mkdirSync(outDir, { recursive: true });
  let list = JSON.parse(await httpGet('/json/list'));
  let page = list.find(t => t.type === 'page');
  if (!page) { await httpGet('/json/new'); list = JSON.parse(await httpGet('/json/list')); page = list.find(t => t.type === 'page'); }
  const ws = await connect(page.webSocketDebuggerUrl);

  let idc = 0; const pend = new Map();
  ws.on('message', m => { const msg = JSON.parse(m); if (msg.id && pend.has(msg.id)) { pend.get(msg.id)(msg.result); pend.delete(msg.id); } });
  const send = (method, params = {}) => new Promise(r => { const id = ++idc; pend.set(id, r); ws.send(JSON.stringify({ id, method, params })); });

  await send('Page.enable'); await send('Runtime.enable'); await send('Network.enable');

  // #3013 — see cdpshot.js: the reused browser container serves a CACHED CSS bundle after a rebuild,
  // so a screenshot can show the OLD styles while the server serves the new ones. A verification
  // shooter must never read a cache.
  await send('Network.setCacheDisabled', { cacheDisabled: true });
  const nav = async url => { await send('Page.navigate', { url }); await sleep(2200); };

  async function clickByText(rx) {
    const r = await send('Runtime.evaluate', { returnByValue: true, expression: `(() => {
      const el = [...document.querySelectorAll('button,[role=button],span,div,a')]
        .find(e => (${rx}).test((e.textContent||'').trim()) && e.offsetParent !== null);
      if (!el) return ''; const b = el.getBoundingClientRect();
      return JSON.stringify({ x: b.left + b.width/2, y: b.top + b.height/2 }); })()` });
    const v = r?.result?.value; if (!v) return false;
    const { x, y } = JSON.parse(v);
    await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
    await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
    return true;
  }

  async function login(acct) {
    await send('Network.clearBrowserCookies');            // fresh session per account
    if (!acct) { return; }                                 // public — no login
    await nav(base + '/me/feed'); await sleep(1200);
    await send('Runtime.evaluate', { returnByValue: true, expression: `(() => {
      const e = document.querySelector('input[name="Email"]'), p = document.querySelector('input[name="Password"]');
      if (!e || !p) return 'no-form';
      const set = (el,v) => { el.value = v; el.dispatchEvent(new Event('input',{bubbles:true})); el.dispatchEvent(new Event('change',{bubbles:true})); };
      set(e, ${JSON.stringify(acct.email)}); set(p, ${JSON.stringify(acct.password)});
      const b = document.querySelector('button.adk-confirm'), f = document.querySelector('form#af') || e.closest('form');
      if (b) b.click(); else if (f) f.submit(); return 'ok'; })()` });
    await sleep(3200);
    // disciplines hard-gate best-effort (Blazor may resist synthetic clicks; seed disciplines to be sure)
    await clickByText('/^(Hatha|Vinyasa|Yin|Alignment|Pilates|Meditation|Ashtanga)$/'); await sleep(900);
    await clickByText('/^(Vinyasa|Yin|Restorative|Meditation|Hatha)$/'); await sleep(900);
    await clickByText('/save|зберегти|continue|продовж/i'); await sleep(2500);
  }

  const vps = Object.entries(manifest.viewports).map(([name, s]) => { const [w, h] = s.split('x').map(Number); return { name, w, h }; });
  const byAccount = {};
  for (const r of manifest.routes) (byAccount[r.account] ??= []).push(r);

  const shots = [];
  for (const [acctName, routes] of Object.entries(byAccount)) {
    console.log(`# account: ${acctName} (${routes.length} routes)`);
    await login(manifest.accounts[acctName]);
    for (const route of routes) {
      for (const vp of vps) {
        await send('Emulation.setDeviceMetricsOverride', { width: vp.w, height: vp.h, deviceScaleFactor: 2, mobile: vp.name === 'mobile' });
        await nav(base + route.path);
        await sleep(1400);
        const shot = await send('Page.captureScreenshot', { format: 'png' });
        const name = `${acctName}-${slug(route.path)}-${vp.name}.png`;
        fs.writeFileSync(`${outDir}/${name}`, Buffer.from(shot.data, 'base64'));
        shots.push({ file: name, data: shot.data, label: route.label || route.path, path: route.path, account: acctName, vp: vp.name });
        console.log(`  captured ${name}`);
      }
    }
  }

  writeContactSheet(outDir, shots, base);
  ws.close();
  console.log(`\n${shots.length} shots → ${outDir}/contact-sheet.html`);
  process.exit(0);
}

function writeContactSheet(dir, shots, base) {
  const esc = s => String(s).replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
  const cards = shots.map(s => `
    <figure class="c">
      <img loading="lazy" src="data:image/png;base64,${s.data}" alt="${esc(s.label)}">
      <figcaption><b>${esc(s.label)}</b><span>${esc(s.path)} · ${esc(s.account)} · ${esc(s.vp)}</span></figcaption>
    </figure>`).join('');
  const html = `<!doctype html><meta charset="utf-8"><title>FlowOS — contact sheet</title>
<style>
  :root{color-scheme:light dark}
  body{font:14px/1.4 system-ui,sans-serif;margin:0;padding:24px;background:#f4efe4;color:#2a2622}
  @media (prefers-color-scheme:dark){body{background:#1a1815;color:#e8e2d8}}
  h1{font-size:18px;margin:0 0 4px} .sub{opacity:.6;margin:0 0 20px;font-size:13px}
  .grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(280px,1fr));gap:18px}
  .c{margin:0;background:#0001;border-radius:10px;overflow:hidden;box-shadow:0 1px 4px #0002}
  .c img{width:100%;display:block;background:#fff}
  figcaption{padding:8px 10px;display:flex;flex-direction:column;gap:2px}
  figcaption b{font-weight:600} figcaption span{opacity:.6;font-size:12px;word-break:break-all}
</style>
<h1>FlowOS — page contact sheet</h1>
<p class="sub">${shots.length} shots · ${esc(base)} · generated by shot-all.js (#2011)</p>
<div class="grid">${cards}</div>`;
  fs.writeFileSync(`${dir}/contact-sheet.html`, html);
}

main().catch(e => { console.error('ERR', e.message); process.exit(1); });
