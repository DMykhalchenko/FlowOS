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

  // Accounts whose gate never cleared (#3287) — carried into the contact sheet so the warning survives
  // in the artifact, not only in a console nobody re-reads.
  const gateStuck = new Set();

  // Click the nth match of a CSS selector with a real mouse event at its centre — Blazor Server ignores
  // a synthetic el.click(). Same helper as cdpshot.js.
  async function clickSelector(sel, idx = 0) {
    const r = await send('Runtime.evaluate', { returnByValue: true, expression: `(() => {
      const el = document.querySelectorAll(${JSON.stringify(sel)})[${idx}];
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
    // Disciplines hard-gate (#3287). STRUCTURAL selectors, like cdpshot.js: chips were selected by
    // discipline NAME text here, which is the pre-lesson version — a name list goes stale the moment the
    // taxonomy or the locale changes, and then the pass silently does nothing.
    const gated = async () => (await send('Runtime.evaluate', {
      expression: `!!document.querySelector('.disc-gate')`, returnByValue: true }))?.result?.value === true;
    if (await gated()) {
      await clickSelector('.disc-gate .chips .chip:not(.chip--on)', 0); await sleep(1200);
      await clickSelector('.disc-gate .chips .chip:not(.chip--on)', 0); await sleep(1200); // re-query: the first click re-renders the list
      await clickSelector('.dk-act--save'); await sleep(3000);
      // A pass that cannot be seen to fail is worse than none: the contact sheet is the artifact people
      // SKIM, so twelve photographs of the same gate would read as "these pages are fine".
      if (await gated()) {
        gateStuck.add(acct.email);
        console.error(`WARNING: disciplines gate-pass did not clear for ${acct.email} — every shot below is the GATE, not the page. Use an account whose disciplines are already set (see SKILL.md).`);
      }
    }
  }

  const vps = Object.entries(manifest.viewports).map(([name, s]) => { const [w, h] = s.split('x').map(Number); return { name, w, h }; });
  const byAccount = {};
  for (const r of manifest.routes) (byAccount[r.account] ??= []).push(r);

  const shots = [];
  for (const [acctName, routes] of Object.entries(byAccount)) {
    console.log(`# account: ${acctName} (${routes.length} routes)`);
    // #3287 — set a viewport BEFORE logging in. The gate-pass used to run against the container's
    // default metrics, so a chip below that fold got coordinates the dispatched click could not reach:
    // the pass "ran" and hit nothing. Use the tallest configured viewport so the whole chip grid is live.
    const tallest = vps.reduce((a, b) => (b.h > a.h ? b : a), vps[0]);
    await send('Emulation.setDeviceMetricsOverride', { width: tallest.w, height: tallest.h, deviceScaleFactor: 2, mobile: false });
    await login(manifest.accounts[acctName]);
    for (const route of routes) {
      for (const vp of vps) {
        await send('Emulation.setDeviceMetricsOverride', { width: vp.w, height: vp.h, deviceScaleFactor: 2, mobile: vp.name === 'mobile' });
        await nav(base + route.path);
        await sleep(1400);
        const shot = await send('Page.captureScreenshot', { format: 'png' });
        // #3287 — ask the page, per shot, whether it is actually the gate. The login-time check can pass
        // and a later route still land on it (a surface with its own gate), so this is not redundant.
        const onGate = (await send('Runtime.evaluate', {
          expression: `!!document.querySelector('.disc-gate')`, returnByValue: true }))?.result?.value === true;
        const name = `${acctName}-${slug(route.path)}-${vp.name}.png`;
        fs.writeFileSync(`${outDir}/${name}`, Buffer.from(shot.data, 'base64'));
        shots.push({ file: name, data: shot.data, label: route.label || route.path, path: route.path, account: acctName, vp: vp.name, onGate });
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
  // #3287 — a shot taken on the disciplines gate is NOT a photograph of the route it is labelled with.
  // Say so in the sheet itself: the console warning is gone by the time anyone opens this file.
  const cards = shots.map(s => `
    <figure class="c${s.onGate ? ' gated' : ''}">
      <img loading="lazy" src="data:image/png;base64,${s.data}" alt="${esc(s.label)}">
      <figcaption><b>${esc(s.label)}</b>${s.onGate ? '<em class="warn">⚠ disciplines GATE — not this page</em>' : ''}<span>${esc(s.path)} · ${esc(s.account)} · ${esc(s.vp)}</span></figcaption>
    </figure>`).join('');
  const gatedCount = shots.filter(s => s.onGate).length;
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
  .c.gated{outline:2px solid #b4472e} .warn{color:#b4472e;font-style:normal;font-weight:600;font-size:12px}
  .banner{background:#b4472e;color:#fff;padding:10px 14px;border-radius:8px;margin:0 0 16px;font-weight:600}
</style>
<h1>FlowOS — page contact sheet</h1>
<p class="sub">${shots.length} shots · ${esc(base)} · generated by shot-all.js (#2011)</p>
${gatedCount ? `<p class="banner">⚠ ${gatedCount} of ${shots.length} shots are the disciplines GATE, not the labelled page — the gate-pass did not clear. Use an account whose disciplines are already set (see SKILL.md).</p>` : ''}
<div class="grid">${cards}</div>`;
  fs.writeFileSync(`${dir}/contact-sheet.html`, html);
}

main().catch(e => { console.error('ERR', e.message); process.exit(1); });
