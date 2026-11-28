// _cdp.js — shared raw-CDP transport for every shooter in this folder (#800).
//
// cdpshot.js, cropshot.js, shot-all.js, claims.js, role-persistence.js and crop-claims.js each used
// to carry their own copy of the /json/list -> ws connect dance, the cache-disable + cookie-clear
// pair, the login-form fill, and the click-by-selector helper. A fix to
// that shared half used to land in one file and silently miss the rest (#3013 was fixed in three
// shooters and the doc claimed "all three" the day a fourth already existed with none of them).
// Import from here instead of re-typing any of it — a new shooter that does not use this module
// cannot forget the cache flag or the cookie clear, because it never had the chance to write them.
//
// These scripts are the repo's only working browser path (Chrome DevTools MCP has no network access
// here; Playwright cannot launch this host's Chromium) — their reliability is not a convenience
// question. See SKILL.md for prerequisites (the CDP container) and login credentials.
//
// ## DOM.setFileInputFiles — the container-path rule (#2933)
// The file path handed to `DOM.setFileInputFiles` is resolved by the BROWSER, not by this script —
// so it must exist INSIDE the Chrome container before the call, copied there with
// `podman cp /path/on/host flowos-cdp:/tmp/whatever`. A path that only exists on the host fails
// silently (no exception; the input just never receives a file, and a `FileReader` on the app side
// never fires). This module does not wrap the call itself (cropshot.js and crop-claims.js each pick
// the input node differently), but the rule lives here, once, where a new caller will meet it on the
// way to writing the next one.

const WS = require('ws');
const http = require('http');

function httpGet(port, path) {
  return new Promise((res, rej) => {
    http.get(`http://127.0.0.1:${port}${path}`, r => {
      let d = ''; r.on('data', c => d += c); r.on('end', () => res(d));
    }).on('error', rej);
  });
}

function wsConnect(url) {
  return new Promise((res, rej) => {
    const ws = new WS(url, { perMessageDeflate: false, maxPayload: 256 * 1024 * 1024 });
    ws.on('open', () => res(ws)); ws.on('error', rej);
  });
}

const sleep = ms => new Promise(r => setTimeout(r, ms));

// connect(port) — find or open a page target, open the CDP socket, return { ws, send }.
// `send()` times out a command after 15s (#2475) rather than hanging the whole run forever on a
// dropped response (observed live: a Blazor circuit reconnect during a gate redirect orphaned an
// in-flight Runtime.evaluate). A caller that does not need this can ignore the rejection path —
// every existing shooter already lets an uncaught error fall through to its own top-level `.catch`.
async function connect(port) {
  let list = JSON.parse(await httpGet(port, '/json/list'));
  let page = list.find(t => t.type === 'page');
  if (!page) {
    await httpGet(port, '/json/new');
    list = JSON.parse(await httpGet(port, '/json/list'));
    page = list.find(t => t.type === 'page');
  }
  const ws = await wsConnect(page.webSocketDebuggerUrl);

  let idc = 0;
  const pend = new Map();
  // flowos-ops#1092: a CDP command that the browser REFUSES (not merely times out) comes back as
  // `{id, error: {code, message}}`, no `result` key at all. This used to resolve `msg.result`
  // unconditionally, so a refusal silently became `undefined`, and the next line to touch it threw
  // "Cannot read properties of undefined (reading '...')" — the real CDP error message (why it was
  // refused) was already in `msg`, discarded before any caller saw it. Reject with it instead.
  ws.on('message', m => {
    const msg = JSON.parse(m);
    if (!msg.id || !pend.has(msg.id)) return;
    const { resolve, reject, method } = pend.get(msg.id);
    pend.delete(msg.id);
    if (msg.error) reject(new Error(`CDP error from ${method}: ${msg.error.message} (code ${msg.error.code})`));
    else resolve(msg.result);
  });
  const send = (method, params = {}) => new Promise((resolve, reject) => {
    const id = ++idc;
    const timer = setTimeout(() => { pend.delete(id); reject(new Error(`CDP command timed out after 15s: ${method}`)); }, 15000);
    pend.set(id, {
      method,
      resolve: result => { clearTimeout(timer); resolve(result); },
      reject: err => { clearTimeout(timer); reject(err); },
    });
    ws.send(JSON.stringify({ id, method, params }));
  });

  return { ws, send };
}

// enableDomains(send, { dom }) — the Page/Runtime/(DOM)/Network domains every shooter needs enabled
// before it can navigate, evaluate, or pick a file.
async function enableDomains(send, { dom = false } = {}) {
  await send('Page.enable');
  await send('Runtime.enable');
  if (dom) await send('DOM.enable');
  await send('Network.enable');
}

// neverCache(send) — #3013: THE SHOT MUST NOT COME FROM CACHE. The browser container outlives
// dev-server rebuilds, so without this it re-serves the previous FlowOS.Web.styles.css and a
// brand-new `.razor.css` rule appears NOT TO WORK AT ALL — while the server is serving the correct
// bundle. That failure is convincing and cuts both ways: it looks exactly like CSS that does not
// apply (so you rewrite working code chasing a phantom), and it equally lets you screenshot a change
// that never applied and call it verified. Hit live on #2944.
async function neverCache(send) {
  await send('Network.setCacheDisabled', { cacheDisabled: true });
}

// clearCookies(send) — #176: this chromium instance/profile is typically reused across separate
// invocations (same --user-data-dir or the same long-lived container). Without an explicit cookie
// clear, a still-valid session from a PREVIOUS invocation's account silently wins the login redirect,
// and every subsequent shot for a DIFFERENT account/password combo actually captures the earlier
// account's session instead.
async function clearCookies(send) {
  await send('Network.clearBrowserCookies');
  await applyCfSession(send);
}

// setup(send, opts) — enableDomains + neverCache + clearCookies, the sequence every shooter runs
// once at startup. Pass { dom: true } for a script that also needs DOM.querySelector/setFileInputFiles.
async function setup(send, opts) {
  await enableDomains(send, opts);
  await neverCache(send);
  await clearCookies(send);
}

// cfAccess(ws, send, baseUrl) — a Cloudflare Access SERVICE TOKEN for a public staging host behind Access (#10079, the stand of #10061).
// The token is read from $FLOWOS_CF_ACCESS_ID / $FLOWOS_CF_ACCESS_SECRET or the first two lines of ~/.flowos/cf-access (never printed, never in a tracked file) and is spent HERE, in Node:
// one request with `CF-Access-Client-Id` / `CF-Access-Client-Secret` makes Access answer with a `CF_Authorization` cookie, and that cookie — not the secret — is put in the browser
// for the staging host. So the secret never reaches the browser or any host the page loads, and nothing depends on request interception (Fetch.enable with a URL pattern did NOT
// catch the navigation request in the pinned headless-shell: measured 2026-11-11, 0 pauses for the staging origin). The cookie lasts about a day; `clearCookies` puts it back after
// it wipes the profile, so a public run (anonymous to the APP) still passes the Access gate. Returns true when the cookie is in, false when there is no token or the base is not https
// — the caller then runs exactly as before (a localhost server, the tunnel); throws when a token is present but Access does not accept it, because a silent fall-through would
// photograph the Access login page and call it the app.
let cfSession = null;

function cfAccessCredentials() {
  const id = process.env.FLOWOS_CF_ACCESS_ID, secret = process.env.FLOWOS_CF_ACCESS_SECRET;
  if (id && secret) return { id: id.trim(), secret: secret.trim() };
  // Two places and two shapes (#10121): ~/.flowos/cf-access, or the owner's cf_service_token_verify.txt, each as two raw
  // lines (id, then secret) OR as Name=value lines (CF-Access-Client-Id=…, CF-Access-Client-Secret=…, any order).
  const fs = require('fs'), dir = require('path').join(require('os').homedir(), '.flowos');
  for (const f of ['cf-access', 'cf_service_token_verify.txt']) {
    let lines;
    try { lines = fs.readFileSync(require('path').join(dir, f), 'utf8').split(/\r?\n/).map(l => l.trim()).filter(Boolean); } catch { continue; }
    const named = Object.fromEntries(lines.filter(l => /^[A-Za-z-]+\s*[=:]/.test(l)).map(l => { const i = l.search(/[=:]/); return [l.slice(0, i).trim().toLowerCase(), l.slice(i + 1).trim()]; }));
    const id = named['cf-access-client-id'], secret = named['cf-access-client-secret'];
    if (id && secret) return { id, secret };
    if (lines.length >= 2 && !lines.some(l => /^[A-Za-z-]+\s*[=:]/.test(l))) return { id: lines[0], secret: lines[1] };
  }
  return null;
}

async function applyCfSession(send) {
  if (!cfSession) return;
  await send('Network.setCookie', { name: 'CF_Authorization', value: cfSession.value, domain: cfSession.host, path: '/', secure: true, httpOnly: true, sameSite: 'None' });
}

async function cfAccess(ws, send, baseUrl) {
  const creds = cfAccessCredentials();
  const url = new URL(baseUrl);
  if (!creds || url.protocol !== 'https:') return false;
  const res = await fetch(url.origin + '/', {
    redirect: 'manual',
    headers: { 'CF-Access-Client-Id': creds.id, 'CF-Access-Client-Secret': creds.secret },
  });
  const cookie = res.headers.getSetCookie().map(c => c.split(';')[0]).find(c => c.startsWith('CF_Authorization='));
  if (!cookie) throw new Error(`cloudflare access: a service token is configured but ${url.origin} did not accept it (HTTP ${res.status}, no CF_Authorization cookie) — check the Service Auth policy and that the secret was copied whole`);
  cfSession = { host: url.hostname, value: cookie.slice('CF_Authorization='.length) };
  await applyCfSession(send);
  return true;
}

async function nav(send, url, waitMs = 2500) {
  await send('Page.navigate', { url });
  await sleep(waitMs);
}

async function evaluate(send, expr, opts = {}) {
  const r = await send('Runtime.evaluate', { expression: expr, returnByValue: true, ...opts });
  return r?.result?.value;
}

// setTheme(send, baseUrl, theme) — set BOTH theme INPUTS, then REPORT the one carrier that took effect.
//
// #4129 changed the shape of this. There is now exactly ONE carrier — `<html data-theme>` — on every
// surface, public and authenticated alike; no layout shadows it any more. What remains two-sided is
// the INPUT: the cookie (`flowos-theme`) is what the server reads for first paint (ThemeCookie.cs),
// localStorage is what theme.js reads on load, and theme.js then echoes its resolution back into the
// cookie. Set only one and the two halves of the page (pre-render vs post-load) disagree.
//
// The reused-profile trap is unchanged and still the sharper one: the CDP profile is REUSED across
// runs and keeps localStorage, so a run that sets no theme inherits the previous run's. cdpshot.js
// clears cookies on start, not localStorage — so after a dark pass the next "light" shot is still
// dark and looks entirely normal.
//
// So: cookie via Network.setCookie, localStorage via addScriptToEvaluateOnNewDocument (it must run
// BEFORE theme.js on the next document, so it cannot be a post-load evaluate), then hand the caller
// the effective value and let it assert. Returns {requested, documentElement, lpRoot}; `lpRoot` is
// kept only so a run against an OLDER build still reports what it found there — on any build since
// #4129 it is `null` on every surface and documentElement is the whole answer.
//
// NOTE: claims.js carries its own older copy of this logic; converge them when next touching either —
// two copies is the exact drift this module exists to prevent (see the header).
async function setTheme(send, baseUrl, theme) {
  const url = new URL(baseUrl);
  await send('Network.setCookie', { name: 'flowos-theme', value: theme, domain: url.hostname, path: '/' });

  // Each call registers a new script and they accumulate; drop the previous one so a light run after a
  // dark run is not racing two setters on the same document.
  if (setTheme._script)
    await send('Page.removeScriptToEvaluateOnNewDocument', { identifier: setTheme._script }).catch(() => {});
  const r = await send('Page.addScriptToEvaluateOnNewDocument', {
    source: `localStorage.setItem('flowos-theme', ${JSON.stringify(theme)});`,
  });
  setTheme._script = r?.identifier;

  return async function effective() {
    return await evaluate(send, `JSON.stringify({
      requested: ${JSON.stringify(theme)},
      documentElement: document.documentElement.getAttribute('data-theme'),
      lpRoot: document.querySelector('.lp-root') ? document.querySelector('.lp-root').getAttribute('data-theme') : null,
    })`);
  };
}

// clickSelector(send, selector, nth) — a REAL CDP mouse event at the nth matching element's centre.
// Blazor Server ignores a synthetic `el.click()` that carries no trusted event; a dispatched
// mousePressed/mouseReleased pair is trusted. Filters on `offsetParent !== null` so a hidden match
// is skipped rather than clicked at coordinates nobody can see.
async function clickSelector(send, selector, nth = 0) {
  const v = await evaluate(send, `(() => {
    const els = [...document.querySelectorAll(${JSON.stringify(selector)})].filter(e => e.offsetParent !== null);
    const el = els[${nth}];
    if (!el) return '';
    const b = el.getBoundingClientRect();
    return JSON.stringify({ x: b.left + b.width / 2, y: b.top + b.height / 2 });
  })()`);
  if (!v) return false;
  const { x, y } = JSON.parse(v);
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
  return true;
}

// fillAndSubmitLogin(send, email, pass) — signs in through the door as it exists TODAY and VERIFIES
// it worked. Returns 'already-signed-in' when there is no door on the page, 'ok' once the door has
// actually cleared. THROWS when a door is present and cannot be driven — see why below.
//
// #5281 — this used to set a bare `input[name="Email"]` on /account/sign-in and return 'no-form' when
// it found none. DEC-121 retired that field: the door is ONE phone input, and email/password now live
// inside the auth sheet, two real clicks away. So the selector matched nothing on every run, and
// 'no-form' — the string that now meant "the door changed under us" — was the SAME string callers
// read as "already signed in". cdpshot.js and the old shot-all discarded the value and photographed the
// sign-in page; claims.js evaluated Definition-of-Done claims against a logged-OUT page. Measured
// 2026-09-07: the same probe landed on /account/sign-in with 0 ring tabs through this helper, and on
// the host facet with 16 ring cells through a sheet-aware sign-in.
//
// Two rules this shape now obeys, both learned here before and applied to passDisciplinesGate but not
// to the login (#4347): it CHECKS ITS OWN EFFECT rather than assuming the submit worked, and it makes
// the failure loud. Throwing is deliberate — 16 scripts call this and most discard the result, so a
// returned error code would reproduce the exact silence this issue is about. A crashed run is cheap;
// a green run that measured a logged-out page is not.
//
// The sheet is opened with a REAL CDP click (clickSelector), not el.click(): the email row is a Blazor
// Server handler and ignores an untrusted synthetic event.
const SIGNIN_PHONE_FIELD = 'input[name="PhoneNumber"]';
// DEC-156 (#6882) — the sheet key is GONE: the ways in are rows on the door, and the email row opens the sheet.
// The row is named by a stable hook (`data-way="email"`) rather than by position or by label — #5325 already
// paid for a positional `.auth-prov` that silently became «sign in with a passkey» when a row was added above it.
const SIGNIN_EMAIL_ROW = '.auth-ways [data-way="email"]';
// Below 768px the choice screen hides the rows: the way to email is this key, then the email row of the ways sheet.
const SIGNIN_MORE_KEY = '[data-testid="welcome-more"]';
const SIGNIN_WAYS_EMAIL_ROW = '.ws-row[href*="method=email"]';
const SIGNIN_EMAIL_FIELD = '.auth-sheet #af-email input[name="Email"]';
const SIGNIN_PASSWORD_FIELD = '.auth-sheet #af-email input[name="Password"]';

async function fillAndSubmitLogin(send, email, pass) {
  const atDoor = await evaluate(send, `!!document.querySelector(${JSON.stringify(SIGNIN_PHONE_FIELD)})`);
  if (atDoor !== true) {
    // No door on this page. That is either "already signed in" or "this page is not the sign-in page",
    // and both are the caller's business, not a failure of this helper.
    return 'already-signed-in';
  }

  // The door shows its ways in two shapes (flowos-ops#3185). From 768px the row is on the door
  // (`.auth-ways [data-way="email"]`); below it the choice screen hides that list, and the email way is the
  // «Інші способи» key and then the email row of the ways sheet. Both are real clicks on what is VISIBLE —
  // `clickSelector` skips a hidden match and says so by returning false, which is what used to let a phone
  // run fall through to «email/password not found inside the auth sheet» with no word about the door.
  const visible = (sel) => evaluate(send, `[...document.querySelectorAll(${JSON.stringify(sel)})].some(e => e.offsetParent !== null)`);
  if (await visible(SIGNIN_EMAIL_ROW)) {
    await clickSelector(send, SIGNIN_EMAIL_ROW);
  } else if (await visible(SIGNIN_MORE_KEY)) {
    await clickSelector(send, SIGNIN_MORE_KEY);
    await sleep(500);
    if (!(await visible(SIGNIN_WAYS_EMAIL_ROW)))
      throw new Error(`fillAndSubmitLogin: the ways sheet opened but has no visible email row (${SIGNIN_WAYS_EMAIL_ROW})`);
    await clickSelector(send, SIGNIN_WAYS_EMAIL_ROW);
  } else {
    throw new Error(`fillAndSubmitLogin: the door shows no way to the email form — neither the row (${SIGNIN_EMAIL_ROW}) nor the «Інші способи» key (${SIGNIN_MORE_KEY}) is visible`);
  }
  await sleep(500);

  const filled = await evaluate(send, `(() => {
    const e = document.querySelector(${JSON.stringify(SIGNIN_EMAIL_FIELD)});
    const p = document.querySelector(${JSON.stringify(SIGNIN_PASSWORD_FIELD)});
    if (!e || !p) return 'no-fields';
    const set = (el, v) => { el.value = v; el.dispatchEvent(new Event('input', { bubbles: true })); el.dispatchEvent(new Event('change', { bubbles: true })); };
    set(e, ${JSON.stringify(email)}); set(p, ${JSON.stringify(pass)});
    (e.closest('form') || document.querySelector('#af-email'))?.submit?.();
    return 'submitted';
  })()`);
  if (filled !== 'submitted')
    throw new Error(`fillAndSubmitLogin: email/password not found inside the auth sheet (${SIGNIN_EMAIL_FIELD})`);

  // The claim: the door is GONE. Asserting only that we submitted would pass on wrong credentials, on
  // a validation refusal, and on a form that never posted — every way this can silently not work.
  for (let waited = 0; waited < 12000; waited += 400) {
    await sleep(400);
    if (await evaluate(send, `!document.querySelector(${JSON.stringify(SIGNIN_PHONE_FIELD)})`) === true)
      return 'ok';
  }
  throw new Error(`fillAndSubmitLogin: submitted as ${email} but the sign-in door is still on screen after 12s — wrong credentials, or the post never landed`);
}

// captureFullPage(send, w, h, opts) — flowos-ops#1092: full-page capture that never asks the browser
// to rasterize more than one viewport at a time. `Page.captureScreenshot({captureBeyondViewport:
// true})` is unreliable on `chromedp/headless-shell` past some page height — sometimes it throws or
// times out, and once it returned decodable PNG bytes that were simply WRONG (the hero rendered
// twice, the rest of the page blank), with no error at all. So this only ever asks for one viewport's
// worth of pixels per capture: scroll to a position, take an ordinary viewport-clipped shot (the shape
// already documented as reliable at both 390px and 1440px), and composite the slices with the
// BROWSER's own <canvas> — nothing in this toolkit has a Node-side PNG encoder/decoder, and canvas
// already does exactly that job. `window.scrollTo` clamps to the page's max scroll position on its
// own, so the final slice can overlap the previous one; that overlap redraws identical pixels and is
// harmless. A page that fits inside one viewport takes the single-shot path — no stitching needed.
//
// Known trade-off, not solved here: a `position: fixed`/`sticky` header or dock is captured fresh in
// every slice, so it appears once per slice in the composite rather than once at the top. The manual
// workaround this replaces had the same property; deduplicating a repeated fixed element is future
// work, not part of this fix.
async function captureFullPage(send, w, h, opts = {}) {
  const settleMs = opts.settleMs ?? 350;
  const dsf = await evaluate(send, 'window.devicePixelRatio');
  const fullHeight = await evaluate(send, `Math.max(
    document.body.scrollHeight, document.documentElement.scrollHeight,
    document.body.offsetHeight, document.documentElement.offsetHeight,
    document.body.clientHeight, document.documentElement.clientHeight
  )`);

  if (fullHeight <= h)
    return (await send('Page.captureScreenshot', { format: 'png' })).data;

  const canvasId = '__flowos_stitch__';
  await evaluate(send, `(() => {
    let c = document.getElementById(${JSON.stringify(canvasId)});
    if (!c) { c = document.createElement('canvas'); c.id = ${JSON.stringify(canvasId)}; c.style.display = 'none'; document.body.appendChild(c); }
    c.width = ${Math.ceil(w * dsf)};
    c.height = ${Math.ceil(fullHeight * dsf)};
  })()`);

  try {
    for (let y = 0; y < fullHeight; y += h) {
      await evaluate(send, `window.scrollTo({ top: ${y}, left: 0, behavior: 'instant' })`);
      await sleep(settleMs);
      const actualY = await evaluate(send, 'window.scrollY');
      const shot = await send('Page.captureScreenshot', { format: 'png' });
      const ok = await evaluate(send, `(async () => {
        const img = new Image();
        img.src = 'data:image/png;base64,' + ${JSON.stringify(shot.data)};
        await img.decode();
        document.getElementById(${JSON.stringify(canvasId)}).getContext('2d').drawImage(img, 0, Math.round(${actualY} * ${dsf}));
        return true;
      })()`, { awaitPromise: true });
      if (ok !== true)
        throw new Error(`captureFullPage: stitch draw failed at scrollY=${actualY}`);
    }
    const dataUrl = await evaluate(send, `document.getElementById(${JSON.stringify(canvasId)}).toDataURL('image/png')`);
    return dataUrl.replace(/^data:image\/png;base64,/, '');
  } finally {
    await evaluate(send, `document.getElementById(${JSON.stringify(canvasId)})?.remove()`).catch(() => {});
  }
}

async function setDeviceMetrics(send, w, h, opts = {}) {
  await send('Emulation.setDeviceMetricsOverride', {
    width: w, height: h,
    deviceScaleFactor: opts.deviceScaleFactor ?? 2,
    mobile: opts.mobile ?? (w < 700),
  });
}

// readPointerMedia(send) — what the BROWSER thinks its pointer is, read from the page itself.
//
// #4053 made `@media (hover: hover)` a canon law (component-canon §1a), which means every hover rule
// in the app now sits behind a media query the runner must know the state of. Two facts make that
// state impossible to assume:
//
//  1. The default `chromedp/headless-shell` container reports `hover: none` AND `pointer: none` — not
//     touch, not desktop, but *no pointing device at all*. A rule inside `@media (hover: hover)`
//     therefore measures EXACTLY like a rule that does not exist. A guard was written for #4047,
//     measured as indistinguishable from the dead #3997 rule it replaced, and removed on that evidence.
//  2. `Emulation.setEmulatedMedia` does NOT fix it. It ACCEPTS `{name:'hover',value:'hover'}` and
//     silently ignores it — measured 2026-08-13 on Chrome 151, with `prefers-color-scheme=dark`
//     flipping through the identical call as the control, and a bogus feature name accepted just as
//     quietly. So a run cannot switch itself into a hovering browser; it can only be POINTED at one.
//
// The lever that does work is a launch flag, so the harness has two container configurations (see
// SKILL.md → "the browser"): the default one, and a desktop-pointer one launched with
// `--blink-settings=primaryHoverType=2,availableHoverTypes=2,primaryPointerType=4,availablePointerTypes=4`.
// This helper reads which one you are actually talking to; assertPointerMedia below turns that into a
// refusal rather than a mislabelled result, exactly as setTheme's assertion does for the theme.
async function readPointerMedia(send) {
  const v = await evaluate(send, `JSON.stringify({
    hover: matchMedia('(hover: hover)').matches ? 'hover' : (matchMedia('(hover: none)').matches ? 'none' : 'unknown'),
    anyHover: matchMedia('(any-hover: hover)').matches ? 'hover' : 'none',
    pointer: matchMedia('(pointer: fine)').matches ? 'fine' : (matchMedia('(pointer: coarse)').matches ? 'coarse' : 'none'),
  })`);
  return JSON.parse(v || '{"hover":"unknown","anyHover":"none","pointer":"none"}');
}

// assertPointerMedia(send, want) — refuse to report on a hover rule from a browser that cannot hover.
// `want` is 'hover' or 'none'. Returns the measured media on success; throws with the launch line to
// use on mismatch. A caller that skips this and reports "the hover rule does nothing" has measured its
// own browser, not the rule.
async function assertPointerMedia(send, want) {
  const m = await readPointerMedia(send);
  if (m.hover !== want)
    throw new Error(
      `pointer media mismatch: asked (hover: ${want}), browser reports hover=${m.hover} pointer=${m.pointer}. ` +
      (want === 'hover'
        ? 'This browser cannot hover, so every rule inside @media (hover: hover) is dead here and would measure as "not implemented". Start the desktop-pointer container: podman run -d --rm --name flowos-cdp-hover -p 127.0.0.1:9224:9222 --add-host=host.containers.internal:host-gateway docker.io/chromedp/headless-shell --no-sandbox --use-gl=angle --use-angle=swiftshader --remote-debugging-address=0.0.0.0 --remote-debugging-port=9223 --blink-settings=primaryHoverType=2,availableHoverTypes=2,primaryPointerType=4,availablePointerTypes=4'
        : 'Use the default flowos-cdp container (no --blink-settings) for the touch side.'));
  return m;
}

// pngDistinct(base64) -> the number of distinct pixel values in a PNG, capped at 64; 0 when it cannot be decoded.
// A blank capture (the container returned a white file with no error, 2026-11-11, #10121) is ONE colour. Size is not
// a signal: a flat white and a flat red PNG are both a few hundred bytes. Handles the 8-bit RGB/RGBA the browser emits.
function pngDistinct(b64) {
  const zlib = require('zlib');
  const buf = Buffer.from(b64, 'base64');
  if (buf.length < 33 || buf.readUInt32BE(0) !== 0x89504e47) return 0;
  const w = buf.readUInt32BE(16), h = buf.readUInt32BE(20), depth = buf[24], ctype = buf[25];
  const bpp = ctype === 6 ? 4 : ctype === 2 ? 3 : 0;
  if (depth !== 8 || !bpp || !w || !h) return 0;
  const parts = [];
  for (let o = 8; o + 8 <= buf.length;) {
    const len = buf.readUInt32BE(o), type = buf.toString('latin1', o + 4, o + 8);
    if (type === 'IDAT') parts.push(buf.subarray(o + 8, o + 8 + len));
    o += 12 + len;
  }
  const raw = zlib.inflateSync(Buffer.concat(parts)), stride = w * bpp;
  const prev = Buffer.alloc(stride), cur = Buffer.alloc(stride), seen = new Set();
  for (let y = 0; y < h; y++) {
    const f = raw[y * (stride + 1)], line = raw.subarray(y * (stride + 1) + 1, (y + 1) * (stride + 1));
    for (let i = 0; i < stride; i++) {
      const a = i >= bpp ? cur[i - bpp] : 0, b = prev[i], c = i >= bpp ? prev[i - bpp] : 0;
      let x = line[i];
      if (f === 1) x += a; else if (f === 2) x += b; else if (f === 3) x += (a + b) >> 1;
      else if (f === 4) { const pa = Math.abs(b - c), pb = Math.abs(a - c), pc = Math.abs(a + b - 2 * c); x += (pa <= pb && pa <= pc) ? a : (pb <= pc ? b : c); }
      cur[i] = x & 255;
    }
    for (let i = 0; i < stride; i += bpp) { seen.add(cur[i] | cur[i + 1] << 8 | cur[i + 2] << 16); if (seen.size >= 64) return 64; }
    cur.copy(prev);
  }
  return seen.size;
}
// looksDrawn(base64) — false for a one-colour image (blank) or one that cannot be decoded. FLOWOS_ALLOW_BLANK=1 skips it.
function looksDrawn(b64) { return process.env.FLOWOS_ALLOW_BLANK === '1' || pngDistinct(b64) >= 2; }

module.exports = {
  httpGet, wsConnect, connect, sleep, evaluate,
  enableDomains, neverCache, clearCookies, setup, setTheme,
  nav, clickSelector, fillAndSubmitLogin, cfAccess,
  setDeviceMetrics, readPointerMedia, assertPointerMedia, captureFullPage, pngDistinct, looksDrawn, cfAccessCredentials,
};
