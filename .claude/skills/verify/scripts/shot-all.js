// shot-all.js — sweep a manifest of routes × viewports × account and emit PNGs + a self-contained
// HTML contact sheet (#2011). Raw CDP (no Playwright — version-broken on this host), same transport
// as cdpshot.js (_cdp.js, #800): it logs in once per account, passes the disciplines hard-gate
// best-effort, then captures each route at each viewport. Data-URI thumbnails → the contact sheet is
// one shareable file.
//
// Launch chromium first:
//   /usr/bin/chromium --headless=new --no-sandbox --remote-debugging-port=<port> --user-data-dir=/tmp/cdp-all about:blank &
// Run:
//   node shot-all.js <port> <baseUrl> <outDir> [manifest.json]
// Manifest (optional) overrides the built-in ROUTES/ACCOUNTS. Shape:
//   { "accounts": { "student": {"email":"…","password":"…"} , "public": null },
//     "viewports": { "mobile": "390x844", "desktop": "1280x900" },
//     "routes": [ { "path": "/me/feed", "account": "student", "label": "Feed" }, … ] }

const fs = require('fs');
const { connect, setup, nav, sleep, fillAndSubmitLogin, isDisciplinesGateActive, passDisciplinesGate, setDeviceMetrics } = require('./_cdp');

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

const slug = s => s.replace(/[^a-z0-9]+/gi, '-').replace(/^-|-$/g, '').toLowerCase() || 'root';

async function main() {
  fs.mkdirSync(outDir, { recursive: true });
  const { ws, send } = await connect(port);
  await setup(send);

  // Accounts whose gate never cleared (#3287) — carried into the contact sheet so the warning survives
  // in the artifact, not only in a console nobody re-reads.
  const gateStuck = new Set();

  async function login(acct) {
    await send('Network.clearBrowserCookies');            // fresh session per account
    if (!acct) { return; }                                 // public — no login
    await nav(send, base + '/me/feed'); await sleep(1200);
    // #5281 — read the result. Cookies were just cleared, so there MUST be a door here; anything
    //    else means the sweep is about to photograph pages as the wrong person (or as nobody).
    const loginResult = await fillAndSubmitLogin(send, acct.email, acct.password);
    if (loginResult === 'already-signed-in')
      console.warn(`WARNING: cookies were cleared but no sign-in door appeared for ${acct.email} — the rest of this account's sheet is NOT authenticated`);
    await sleep(3200);
    // Disciplines hard-gate (#3287) — routed through _cdp.js's shared passDisciplinesGate, not a
    // second inline copy of its selector. #4347 — this file used to carry its OWN copy of the
    // gate-pass click sequence, and _cdp.js's own header on that helper explains why that shape is
    // exactly what let a shared fix land in one shooter and miss the other: FlowOS#4104 retired the
    // `.chips .chip` selector this copy still clicked, so the gate silently never cleared here while
    // cdpshot.js (which calls the shared helper) kept working.
    //
    // A pass that cannot be seen to fail is worse than none: the contact sheet is the artifact people
    // SKIM, so twelve photographs of the same gate would read as "these pages are fine".
    if (!(await passDisciplinesGate(send))) {
      gateStuck.add(acct.email);
      console.error(`WARNING: disciplines gate-pass did not clear for ${acct.email} — every shot below is the GATE, not the page. Use an account whose disciplines are already set (see SKILL.md).`);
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
    await setDeviceMetrics(send, tallest.w, tallest.h, { mobile: false });
    await login(manifest.accounts[acctName]);
    for (const route of routes) {
      for (const vp of vps) {
        await setDeviceMetrics(send, vp.w, vp.h, { mobile: vp.name === 'mobile' });
        await nav(send, base + route.path, 2200);
        await sleep(1400);
        const shot = await send('Page.captureScreenshot', { format: 'png' });
        // #3287 — ask the page, per shot, whether it is actually the gate. The login-time check can pass
        // and a later route still land on it (a surface with its own gate), so this is not redundant.
        const onGate = await isDisciplinesGateActive(send);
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
