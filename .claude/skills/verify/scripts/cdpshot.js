// SPDX-License-Identifier: Apache-2.0
// cdpshot.js — THE screenshot entry point of the verify skill (#10046). One script, flags for the rest;
// screenshot.js, shoot-matrix.js, shot-all.js and cropshot.js folded into it. Raw CDP over _harness.js, so
// every shot carries the harness's assertions (innerWidth, theme, a real login, the negative control).
//
//   node cdpshot.js <port> <base> <email> <pass> <outDir> <vp> <route> [route ...] [flags]
//
//   <vp>        390x844  |  390x844,1440x900  |  matrix   (matrix = 390x844 + 1440x900 and both themes)
//               More than one viewport writes <outDir>/<vp>/live-*.png; one writes <outDir>/live-*.png.
//   --theme=light|dark|light,dark|both   assert the theme took effect and name it in the file
//   --public            anonymous visitor: no login (pass '' '' for email/pass)
//   --cookie=name=value signed-in WITHOUT a password on the line (repeatable; pass '' ''). Staging: use this.
//   --hover=hover|none  refuse to shoot unless the browser can (not) hover — container, see browser-containers.md
//   --sheet             also write <outDir>/contact-sheet.html (one self-contained file of every shot)
//   --pick=<file>       crop editor: put <file> (a path INSIDE the browser container, `podman cp` first) in the
//                       route's input[type=file], assert the editor opened, press confirm for real, assert it stored
//   --manifest=<file>   sweep a manifest of routes x viewports x accounts instead (positional: <port> <base> <outDir>);
//                       no manifest file given -> the built-in demo sweep. Always writes the contact sheet.
//
// Why each assertion is here: innerWidth is checked before every capture (the Claude-in-Chrome window ignores
// resize_window, measured 2026-11-10, #10039 — a wide page under a "390px" label is mislabelled evidence); the
// theme likewise (#3577); the pointer (#4053) because the default container reports `hover: none`, so a hover
// rule measures like a rule that does not exist; a public run clears cookies because a reused profile can carry a
// live session (#3599); full pages are stitched one viewport at a time because captureBeyondViewport is unreliable
// on tall pages (flowos-ops#1092). FLOWOS_SHOT_SETTLE=4000 raises the per-route settle for a page that loads over
// the circuit — a page photographed MID-LOAD reads as the page (#5122).
const fs = require('fs');
const H = require('./_harness');

const SETTLE_MS = Number(process.env.FLOWOS_SHOT_SETTLE) || 1800;
const MATRIX_VPS = '390x844,1440x900';

const flag = (name) => { const a = process.argv.find(x => x.startsWith(`--${name}=`)); return a ? a.slice(name.length + 3) : null; };
const has = (name) => process.argv.includes(`--${name}`);

// ── contact sheet ────────────────────────────────────────────────────────────────────────────────
function writeContactSheet(dir, shots, base) {
  const esc = s => String(s).replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
  const cards = shots.map(s => `
    <figure class="c">
      <img loading="lazy" src="data:image/png;base64,${s.data}" alt="${esc(s.label)}">
      <figcaption><b>${esc(s.label)}</b><span>${esc(s.route)} · ${esc(s.account)} · ${esc(s.vp)}${s.theme ? ' · ' + esc(s.theme) : ''}</span></figcaption>
    </figure>`).join('');
  fs.writeFileSync(`${dir}/contact-sheet.html`, `<!doctype html><meta charset="utf-8"><title>FlowOS — contact sheet</title>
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
<p class="sub">${shots.length} shots · ${esc(base)} · cdpshot.js (#2011)</p>
<div class="grid">${cards}</div>`);
}

const slug = s => s.replace(/[^a-z0-9]+/gi, '-').replace(/^-|-$/g, '').toLowerCase() || 'root';

// ── default mode: routes x viewports x themes on ONE login ──────────────────────────────────────
async function shootRoutes() {
  const a = H.args(['port', 'base', 'email', 'pass', 'outDir', 'vp', '...routes']);
  const matrix = a.vp === 'matrix' || has('matrix');
  const vps = (matrix ? MATRIX_VPS : a.vp).split(',');
  const themeFlag = a.theme ?? (matrix ? 'both' : null);
  const themes = themeFlag === 'both' ? ['light', 'dark'] : themeFlag ? themeFlag.split(',') : [null];
  if (a.routes.length === 0) throw new Error('give at least one route');
  const first = vps[0].split('x').map(Number);
  // mobile:true is the shooter's long-standing behaviour at every width (touch emulation, dpr 2).
  const s = await H.open({ ...a, theme: themes[0] ?? undefined, W: first[0], H: first[1], vp: vps[0], mobile: true, settle: SETTLE_MS });
  const shots = [];
  for (const vp of vps) {
    const [W, Hh] = vp.split('x').map(Number);
    const dir = vps.length > 1 ? `${a.outDir}/${vp}` : a.outDir;
    fs.mkdirSync(dir, { recursive: true });
    await s.viewport(W, Hh, { mobile: true });
    for (const theme of themes) {
      if (theme && theme !== s.theme) await s.setTheme(theme);
      for (const route of a.routes) {
        // goto asserts innerWidth and the theme on THIS document before the capture: a redirect reloads it, and
        // a run that cannot confirm the state it claims to be testing must abort, not shoot.
        await s.goto(route);
        const name = `live-${slug(route)}${theme ? `-${theme}` : ''}${a.hover ? `-hover-${a.hover}` : ''}`;
        const data = await H.captureFullPage(s.send, W, Hh);
        const file = `${dir}/${name}.png`;
        fs.writeFileSync(file, Buffer.from(data, 'base64'));
        console.log('captured', file);
        shots.push({ data, route, label: route, account: s.mode, vp, theme });
      }
    }
  }
  if (has('sheet')) writeContactSheet(a.outDir, shots, a.base);
  s.close();
}

// ── --manifest: a sweep of a manifest of routes x viewports x accounts ──────────────────────────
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

async function sweepManifest() {
  const a = H.args(['port', 'base', 'outDir']);
  const file = flag('manifest');
  const manifest = file && fs.existsSync(file) ? { ...DEFAULTS, ...JSON.parse(fs.readFileSync(file, 'utf8')) } : DEFAULTS;
  fs.mkdirSync(a.outDir, { recursive: true });
  const s = await H.open({ ...a, auth: 'none' });
  const vps = Object.entries(manifest.viewports).map(([name, v]) => { const [w, h] = v.split('x').map(Number); return { name, w, h }; });
  const byAccount = {};
  for (const r of manifest.routes) (byAccount[r.account] ??= []).push(r);
  const shots = [];
  for (const [acctName, routes] of Object.entries(byAccount)) {
    console.log(`# account: ${acctName} (${routes.length} routes)`);
    await H.clearCookies(s.send);                        // a fresh session per account
    const acct = manifest.accounts[acctName];
    if (acct) await H.authenticate(s.send, { base: a.base, email: acct.email, pass: acct.password });
    for (const route of routes) for (const vp of vps) {
      await s.viewport(vp.w, vp.h, { mobile: vp.name === 'mobile' });
      await s.goto(route.path, { settle: 2200, checkTheme: false });
      await s.sleep(1400);
      const data = (await s.send('Page.captureScreenshot', { format: 'png' })).data;
      const name = `${acctName}-${slug(route.path)}-${vp.name}.png`;
      fs.writeFileSync(`${a.outDir}/${name}`, Buffer.from(data, 'base64'));
      shots.push({ data, route: route.path, label: route.label || route.path, account: acctName, vp: vp.name });
      console.log(`  captured ${name}`);
    }
  }
  writeContactSheet(a.outDir, shots, a.base);
  console.log(`\n${shots.length} shots → ${a.outDir}/contact-sheet.html`);
  s.close();
}

// ── --pick: the crop editor, which exists only after a real file pick (#2933) ───────────────────
async function pickCrop() {
  const a = H.args(['port', 'base', 'email', 'pass', 'outDir', 'vp', 'route']);
  const filePath = flag('pick');
  const s = await H.open({ ...a, dom: true, mobile: a.W < 700 });
  await s.goto(a.route);
  const tag = `${slug(a.route)}-${a.W}${a.theme ? `-${a.theme}` : ''}`;
  const shoot = async n => { const f = `${a.outDir}/crop-${tag}-${n}.png`; fs.writeFileSync(f, Buffer.from((await s.send('Page.captureScreenshot', { format: 'png' })).data, 'base64')); console.log('captured', f); };
  await shoot('trigger');
  // DOM.setFileInputFiles takes the input's node id and a path resolved by the BROWSER (_cdp.js header, #2933).
  const doc = await s.send('DOM.getDocument', { depth: -1 });
  const node = await s.send('DOM.querySelector', { nodeId: doc.root.nodeId, selector: 'input[type=file]' });
  if (!s.check(`a file input exists on ${a.route}`, !!node?.nodeId)) return;
  await s.send('DOM.setFileInputFiles', { files: [filePath], nodeId: node.nodeId });
  await s.sleep(3000);
  const opened = await s.eval(`!!document.querySelector('.fsh-sheet') && !!document.querySelector('.fu-crop-img')?.getAttribute('src')`);
  if (!s.check('the pick opened a painted crop editor', opened === true)) { await shoot('NO-EDITOR'); return; }
  await shoot('editor');
  // A screenshot shows a confirm key that EXISTS, never one that WORKS: press it for real and require the surface to change (#2520).
  if (!s.check('the confirm key was reached with a real click', await s.click('.fu-crop-acts .fu-trigger'))) return;
  await s.sleep(5000);
  const state = JSON.parse(await s.eval(`JSON.stringify({ sheet: !!document.querySelector('.fsh-sheet'), img: document.querySelector('.pf-av-up image')?.getAttribute('href') || '', alert: document.querySelector('[role=alert]')?.textContent?.trim() || '' })`));
  await shoot('confirmed');
  s.check('the editor closed after confirm (the dead end of #3033)', !state.sheet);
  s.check('confirm stored the cropped avatar', state.img.startsWith('/media/'), state.img || `alert: ${state.alert || 'none'}`);
  s.close();
}

H.run(() => flag('manifest') !== null || has('manifest') ? sweepManifest() : flag('pick') !== null ? pickCrop() : shootRoutes());
