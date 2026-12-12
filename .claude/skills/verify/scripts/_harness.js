// SPDX-License-Identifier: Apache-2.0
// _harness.js — the one module a probe imports (#10046).
//
// _cdp.js is the raw transport (socket, evaluate, real clicks, login form, theme carriers). This module
// is what sits on it: every probe used to open with the same twenty lines — connect, setup, set a theme,
// open /me/feed, fill the login, sleep, set a viewport — and each copy chose its own sleeps and forgot a
// different assertion. They live here once, so a probe states what it measures and nothing else:
//
//   const H = require('./_harness');
//   H.run(async () => {
//     const a = H.args(['port', 'base', 'email', 'pass', 'outDir', 'vp', 'theme']);
//     const s = await H.open(a);                  // browser, theme, login, viewport — all asserted
//     await s.goto('/calendar');                  // asserts innerWidth and theme on EVERY navigation
//     s.check('the key is drawn', await s.eval(`!!document.querySelector('.dk-key')`));
//     await s.shot('calendar');                   // viewport PNG into outDir, named with theme + vp
//   });
//
// What the harness asserts so a probe does not have to:
//  - innerWidth equals the width asked, after every goto — the Claude-in-Chrome window ignores
//    resize_window (measured 2026-11-10, #10039), and a wide page shot under a "390px" label is a
//    mislabelled result.
//  - the theme took effect on <html data-theme>, after every goto — a redirect reloads the document.
//  - a sign-in actually cleared the door (fillAndSubmitLogin throws otherwise).
//  - a negative control, run once in open(): the instrument must be able to answer NO. A script that
//    cannot say no is not trusted, so a bogus selector must read absent and a click on it must report
//    that nothing was clicked, before any result of the probe is believed.
// run() exits 1 when any check() failed, so a probe's verdict is its exit code, not a line to eyeball.

const fs = require('fs');
const C = require('./_cdp');

const sleep = C.sleep;
const checks = [];

// args(names, defaults) — positional CLI -> object, plus the flags every shooter shares.
// A name `vp` is read as <W>x<H> and also yields W and H. Flags: --theme= --hover= --cookie= (repeatable) --public,
// and the shooter's own --matrix --sheet --pick= --manifest[=].
function args(names, defaults = {}) {
  const argv = process.argv.slice(2);
  const flags = argv.filter(a => a.startsWith('--'));
  const pos = argv.filter(a => !a.startsWith('--'));
  const out = { ...defaults, cookies: [] };
  names.forEach((n, i) => { if (n.startsWith('...')) out[n.slice(3)] = pos.slice(i); else if (pos[i] !== undefined) out[n] = pos[i]; });
  for (const f of flags) {
    if (f === '--public') out.public = true;
    else if (f.startsWith('--theme=')) out.theme = f.slice(8);
    else if (f.startsWith('--hover=')) out.hover = f.slice(8);
    else if (f.startsWith('--cookie=')) out.cookies.push(f.slice(9));
    else if (f === '--matrix' || f === '--sheet' || f === '--manifest') out[f.slice(2)] = true;
    else if (f.startsWith('--pick=') || f.startsWith('--manifest=')) out[f.slice(2, f.indexOf('='))] = f.slice(f.indexOf('=') + 1);
    else throw new Error(`unknown flag ${f}`);
  }
  if (out.theme && out.theme !== 'both' && !out.theme.split(',').every(t => t === 'light' || t === 'dark')) throw new Error(`theme must be light, dark, light,dark or both, got "${out.theme}"`);
  if (out.hover && out.hover !== 'hover' && out.hover !== 'none') throw new Error(`hover must be hover or none, got "${out.hover}"`);
  if (out.vp) { const [W, H] = String(out.vp).split('x').map(Number); out.W = W; out.H = H; }
  return out;
}

// authenticate(send, o) — signed-in, anonymous, or cookie session. o: { base, email, pass, cookies, public, auth }.
// auth:'none' leaves the browser as it is (canvas boards, a stand with no login).
async function authenticate(send, o) {
  if (o.auth === 'none') return 'none';
  if (o.public) {
    // An anonymous run must PROVE it is anonymous: a reused profile can carry a live session and a
    // signed-in shot of a public page looks entirely normal. Clearing cookies is the step and the assertion.
    await C.clearCookies(send);
    if (o.theme) await C.setTheme(send, o.base, o.theme);
    return 'public';
  }
  if (o.cookies && o.cookies.length) {
    const url = new URL(o.base);
    for (const c of o.cookies) {
      const i = c.indexOf('=');
      if (i < 1) throw new Error('--cookie must be name=value');
      await send('Network.setCookie', { name: c.slice(0, i), value: c.slice(i + 1), domain: url.hostname, path: '/', secure: url.protocol === 'https:', httpOnly: true });
    }
    return 'cookie';
  }
  await C.nav(send, o.base + '/me/feed', 1500);
  // A base the container cannot reach loads no document (or Chrome's error page), and the missing door below
  // would then read as a session problem. Say what happened: the page never loaded (#3357).
  const loaded = await C.evaluate(send, `!!document.documentElement && location.origin === ${JSON.stringify(new URL(o.base).origin)}`);
  if (!loaded) throw new Error(`the browser could not load ${o.base}/me/feed — nothing was served from ${new URL(o.base).origin} (an address the container cannot reach? from the container use http://host.containers.internal:<port>)`);
  const r = await C.fillAndSubmitLogin(send, o.email, o.pass);
  if (r === 'already-signed-in')
    console.warn(`WARNING: no sign-in door at /me/feed — running as whoever the session already is, NOT as ${o.email}`);
  await sleep(o.loginSettleMs ?? 3500);
  // The disciplines hard-gate (#176) is gone from src/Web (no `.disc-gate` anywhere), so a login no
  // longer probes for it: check-drift reported the selector dead and the probe cost a round trip per run.
  return 'form';
}

// open(o) — o: { port, base, email, pass, vp|W+H, theme, hover, mobile, dom, auth, public, cookies, settle }.
async function open(o) {
  if (o.vp && !o.W) { [o.W, o.H] = String(o.vp).split('x').map(Number); }
  const { ws, send } = await C.connect(o.port ?? 9222);
  await C.setup(send, { dom: !!o.dom });
  if (o.base && await C.cfAccess(ws, send, o.base)) console.log('cloudflare access: service token on for ' + new URL(o.base).origin);
  if (o.hover) { const m = await C.assertPointerMedia(send, o.hover); console.log(`pointer ok: hover=${m.hover} pointer=${m.pointer}`); }
  let readTheme = o.theme ? await C.setTheme(send, o.base, o.theme) : null;
  const s = {
    send, ws, base: o.base, W: o.W, H: o.H, theme: o.theme ?? null, outDir: o.outDir, vp: o.vp, settle: o.settle ?? 2500,
    sleep, eval: expr => C.evaluate(send, expr),
  };
  s.mobile = o.mobile ?? (o.W ? o.W < 1024 : false);
  s.mode = await authenticate(send, o);
  if (o.outDir) fs.mkdirSync(o.outDir, { recursive: true });

  s.viewport = async (W, H, opts = {}) => {
    s.W = W; s.H = H;
    await C.setDeviceMetrics(send, W, H, { mobile: opts.mobile ?? W < 1024, deviceScaleFactor: opts.deviceScaleFactor });
  };
  if (o.W) await s.viewport(o.W, o.H, { mobile: s.mobile });

  // setTheme(theme) — switch theme on a LIVE session (the matrix shoots light then dark on one login).
  s.setTheme = async t => { readTheme = await C.setTheme(send, o.base, t); s.theme = t; };
  s.assertWidth = async where => {
    if (!s.W) return;
    const w = await s.eval('window.innerWidth');
    if (w !== s.W) throw new Error(`innerWidth is ${w} on ${where}, asked ${s.W} — refusing to report on a mislabelled page`);
  };
  s.assertTheme = async where => {
    if (!readTheme) return;
    const t = JSON.parse(await readTheme());
    if (t.documentElement !== s.theme)
      throw new Error(`theme not applied on ${where}: asked ${s.theme}, documentElement=${t.documentElement} — refusing to report on a mislabelled page`);
  };
  // goto(route, { settle, checkWidth }) — a path under base, or an absolute URL.
  s.goto = async (route, g = {}) => {
    await C.nav(send, /^https?:/.test(route) ? route : s.base + route, g.settle ?? s.settle);
    if (g.checkWidth !== false) await s.assertWidth(route);
    if (g.checkTheme !== false) await s.assertTheme(route);
  };
  // click(selector, nth) — a REAL mouse event (Blazor ignores a synthetic el.click()); false when nothing visible matched.
  s.click = (selector, nth = 0) => C.clickSelector(send, selector, nth);
  // clickWhere(predicateSrc, label, afterMs, effectSrc) — click the element a `() => Element|null` expression returns, scrolled to centre.
  // Pass `effectSrc` (a `() => boolean` source: «the chip is now aria-checked») and the click is CHECKED: a real click that moved
  // nothing is recorded as a FAILED check that says which click path is dead, after one `el.click()` has told the two apart (#3113).
  s.clickWhere = async (predicateSrc, label, afterMs = 900, effectSrc = null) => {
    await s.eval(`document.querySelectorAll('[data-probe]').forEach(e => e.removeAttribute('data-probe'))`);
    const found = await s.eval(`(() => { const el = (${predicateSrc})(); if (!el) return ''; el.setAttribute('data-probe', '1'); el.scrollIntoView({ block: 'center' }); return 'ok'; })()`);
    if (!found) { check(`element exists: ${label}`, false); return false; }
    await s.click('[data-probe="1"]');
    await sleep(afterMs);
    if (effectSrc) {
      s.lastClick = await confirmClick(s, effectSrc, label, afterMs);
      return s.lastClick !== 'none';          // a click that moved nothing is not «clicked»; `s.lastClick` says which path did
    }
    return true;
  };
  // setValue(selector, value) — the Blazor @bind recipe: native setter, then input + change.
  s.setValue = (selector, value) => s.eval(`(() => { const el = document.querySelector(${JSON.stringify(selector)}); if (!el) return 'NO FIELD'; const set = Object.getOwnPropertyDescriptor(Object.getPrototypeOf(el), 'value').set; set.call(el, ${JSON.stringify(value)}); el.dispatchEvent(new Event('input', { bubbles: true })); el.dispatchEvent(new Event('change', { bubbles: true })); return 'typed'; })()`);
  // `exact:true` keeps a caller's own file naming (cdpshot's live-<route>-<theme>.png, which docs cite).
  s.name = n => `${n}${s.theme ? '-' + s.theme : ''}${s.vp ? '-' + s.vp : ''}`;
  // shot(name) — the viewport as it is. fullShot(name) — the whole page, stitched.
  s.shot = async (name, o = {}) => {
    const f = `${s.outDir}/${o.exact ? name : s.name(name)}.png`;
    const data = (await send('Page.captureScreenshot', { format: 'png' })).data;
    if (!C.looksDrawn(data)) throw new Error(`the capture of ${name} is one colour (blank) — the browser container is likely wedged; run chrome-up.js --force and repeat (FLOWOS_ALLOW_BLANK=1 to keep it)`);
    fs.writeFileSync(f, Buffer.from(data, 'base64'));
    console.log('captured', f); return f;
  };
  s.fullShot = async (name, o = {}) => {
    const f = `${s.outDir}/${o.exact ? name : s.name(name)}.png`;
    const data = await C.captureFullPage(send, s.W, s.H);
    if (!C.looksDrawn(data)) throw new Error(`the full-page capture of ${name} is one colour (blank) — the browser container is likely wedged; run chrome-up.js --force and repeat (FLOWOS_ALLOW_BLANK=1 to keep it)`);
    fs.writeFileSync(f, Buffer.from(data, 'base64'));
    console.log('captured', f); return f;
  };
  s.check = check;
  s.close = () => ws.close();

  await control(s);
  return s;
}

// confirmClick(s, effectSrc, label, afterMs) — did the click change the state the caller expected? (#3113)
// On 2026-11-23 a real CDP click on a staging chip returned true and changed nothing, while `el.click()` on the same chip toggled it
// and saved; a probe that trusted the first read a working feature as dead. On 2026-08-28 the browser extension's click failed the
// other way round. Neither click path is reliable on its own, so a click whose effect matters is checked, and when the real one
// moved nothing, after a second read, ONE `el.click()` separates «the click path is dead here» from «the feature is dead». That fallback is a
// second press and WRITES (a toggle is a save): use `effectSrc` where a second press is safe to observe. Returns 'real' | 'synthetic' | 'none'.
async function confirmClick(s, effectSrc, label, afterMs = 900) {
  const moved = async () => (await s.eval(`(() => { try { return !!(${effectSrc})(); } catch (e) { return false; } })()`)) === true;
  if (await moved()) { check(`click moved the state: ${label}`, true, 'real click'); return 'real'; }

  // A slow circuit may not have re-rendered yet: read once more after a further wait BEFORE pressing again, because the fallback is a second
  // press — on a toggle it would undo a click that had worked, and each toggle is a save.
  await sleep(afterMs);
  if (await moved()) { check(`click moved the state: ${label}`, true, 'real click, after a slow render'); return 'real'; }

  await s.eval(`(() => { const el = document.querySelector('[data-probe="1"]'); if (el) el.click(); })()`);
  await sleep(afterMs);
  if (await moved()) {
    check(`click moved the state: ${label}`, false, 'the REAL click did nothing, el.click() moved it — the click path is dead on this page, the feature works (#3113)');
    return 'synthetic';
  }
  check(`click moved the state: ${label}`, false, 'neither the real click nor el.click() moved it — the feature, the circuit or the page is dead');
  return 'none';
}

// control(s) — the instrument must be able to say NO before any of its YES answers count.
async function control(s) {
  const bogus = '.__harness_no_such_element__';
  const yes = await s.eval(`!!document.documentElement`);
  const no = await s.eval(`!!document.querySelector(${JSON.stringify(bogus)})`);
  const clicked = await s.click(bogus);
  check('harness control: the page answers YES for what exists', yes === true);
  check('harness control: the page answers NO for what does not', no === false);
  check('harness control: a click on a missing element reports that nothing was clicked', clicked === false);
  if (checks.some(c => !c.ok)) throw new Error('the harness cannot tell yes from no on this browser — nothing it reports can be trusted');
}

function check(name, ok, detail) {
  checks.push({ name, ok: !!ok });
  console.log(`${ok ? 'PASS' : 'FAIL'} ${name}${detail !== undefined ? ` — ${detail}` : ''}`);
  return !!ok;
}

// run(fn) — the probe's main: an uncaught error or a failed check() is exit 1; success exits 0 explicitly
// so an open socket cannot keep the process alive.
function run(fn) {
  Promise.resolve().then(fn).then(() => {
    const failed = checks.filter(c => !c.ok).length;
    console.log(`checks: ${checks.length - failed} passed, ${failed} failed`);
    process.exit(failed ? 1 : 0);
  }).catch(e => { console.error('ERR', e.message); process.exit(1); });
}

module.exports = { ...C, args, open, authenticate, check, confirmClick, control, run, checks };
