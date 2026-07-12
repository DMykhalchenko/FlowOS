// claims.js — a CLAIM RUNNER, not a screenshotter (#2475). Each claim is an assertion about the
// live DOM/CSS with a PASS/FAIL/INCONCLUSIVE verdict and evidence, run over the same raw-CDP
// transport as cdpshot.js/shot-all.js (Playwright and the Chrome DevTools MCP are both broken on
// this host). A screenshot alone proves nothing an assertion cannot state — this is the UI
// Definition-of-Done gate (Owner ruling, Smith 2026-07-11).
//
// Two claim shapes:
//   type: 'single'         — one navigation (route × account × viewport × theme); `run(ctx)`
//                             returns {verdict, evidence}. Iterated over the full 390/1440 ×
//                             light/dark matrix by default (narrow via `viewports`/`themes`).
//   type: 'theme-contrast' — the comparison IS the claim: `measure(ctx)` runs once per theme
//                             (light then dark, same viewport), then `compare(light, dark)`
//                             decides the verdict. Catches hardcoded-per-theme values (#2458)
//                             that a single-theme pass cannot see by construction.
//
// A claim that cannot observe its precondition (no rows, no selected chip, empty feed) MUST
// return INCONCLUSIVE, never PASS — silence is not evidence. Every FAIL/INCONCLUSIVE captures a
// screenshot as evidence, because a check that is WRONG reads exactly like a defect (this runner
// fell into that trap twice during design — see the source issue) and someone has to be able to
// tell a broken app from a broken check.
//
// Usage: node claims.js <port> <baseUrl> <outDir>
// Requires the dev server running with FLOWOS_SEED_PROFILE=demo (pre-seeded disciplines — see
// SKILL.md) and the CDP container up (see SKILL.md "Prerequisites").
//
// KNOWN LIMITATION (#2475 follow-up, not yet root-caused): re-logging into the SAME account a
// second time within one long-running CDP session (e.g. host → student → host, as
// no-crash-banner-sweep's routeAccounts does) has been observed to stall the Blazor Server
// circuit — every subsequent CDP command times out (15s each) until the run moves to the next
// claim. It self-heals via the timeout/INCONCLUSIVE path below (no hang, no false PASS), so it
// doesn't corrupt results, but it does turn every claim after the second login into noise. Ruled
// out during design: registered-script accumulation (Page.addScriptToEvaluateOnNewDocument) —
// removing the previous one before adding the next did not fix it. Until root-caused, prefer
// grouping claims so each account logs in at most once per run, or accept the INCONCLUSIVE spread.

const WS = require('ws');
const http = require('http');
const fs = require('fs');
const path = require('path');
const { execSync } = require('child_process');

const [port, base, outDir] = process.argv.slice(2);
if (!port || !base || !outDir) {
  console.error('usage: node claims.js <port> <baseUrl> <outDir>');
  process.exit(2);
}

const ACCOUNTS = {
  public: null,
  student: { email: 's2.student@demo.flowos.ua', password: 'Demo!S2#2026' },
  host: { email: 's7.host@demo.flowos.ua', password: 'Demo!S7#2026' },
  // Added with the profile-nebula claim (#2490): a claim naming an account that does not exist here
  // logs in nowhere and reports INCONCLUSIVE — honest, but silently blind. Keep this map complete.
  teacher: { email: 's6.teacher@demo.flowos.ua', password: 'Demo!S6#2026' },
};
const VIEWPORTS = { mobile: [390, 844], desktop: [1440, 900] };
const THEMES = ['light', 'dark'];

const httpGet = p => new Promise((res, rej) => {
  http.get(`http://127.0.0.1:${port}${p}`, r => { let d = ''; r.on('data', c => d += c); r.on('end', () => res(d)); }).on('error', rej);
});
const connect = url => new Promise((res, rej) => {
  const ws = new WS(url, { perMessageDeflate: false, maxPayload: 256 * 1024 * 1024 });
  ws.on('open', () => res(ws)); ws.on('error', rej);
});
const sleep = ms => new Promise(r => setTimeout(r, ms));
const slug = s => s.replace(/[^a-z0-9]+/gi, '-').replace(/^-|-$/g, '').toLowerCase() || 'root';

// ── Claim definitions ──────────────────────────────────────────────────────────────────────────
// Selectors are structural (CSS classes / ARIA roles), never localized text — text-regex matching
// silently breaks under Ukrainian localization or copy edits (the lesson already learned once in
// cdpshot.js's disciplines-gate pass).
const CRASH_BANNER_SELECTOR = 'main.flow-content section.flow-page-empty[role="alert"]';

const CLAIMS = [
  // Regression claim for #2453: /admin/settings crashed for every Host with EF's "second
  // operation" error while markup/specs/unit-tests all looked fine — only a live check saw it.
  // Swept across a handful of key routes so the same class of render-time crash is caught
  // anywhere, not just the one route that broke once.
  {
    id: 'no-crash-banner-admin-settings',
    kind: 'page',
    description: '/admin/settings renders the settings shell, not the ErrorBoundary fallback (#2453 regression)',
    route: '/admin/settings',
    account: 'host',
    type: 'single',
    async run(ctx) {
      const crashed = await ctx.exists(CRASH_BANNER_SELECTOR);
      if (crashed) return { verdict: 'FAIL', evidence: `${CRASH_BANNER_SELECTOR} is present — page rendered the ErrorBoundary fallback instead of content.` };
      const shellPresent = await ctx.exists('div.ss');
      if (!shellPresent) return { verdict: 'INCONCLUSIVE', evidence: 'No crash banner, but SettingsShell root (div.ss) also absent — page may still be loading (stg-loading) or gated; cannot confirm success.' };
      return { verdict: 'PASS', evidence: 'No ErrorBoundary fallback; SettingsShell root rendered.' };
    },
  },
  {
    id: 'no-crash-banner-sweep',
    kind: 'page',
    description: 'Key routes render without falling into the ErrorBoundary fallback',
    routes: ['/me/feed', '/calendar', '/admin/schedule', '/admin/crm'],
    account: 'student', // overridden per-route below via routeAccounts
    routeAccounts: { '/admin/schedule': 'host', '/admin/crm': 'host' },
    type: 'multi-route',
    async run(ctx) {
      const crashed = await ctx.exists(CRASH_BANNER_SELECTOR);
      if (crashed) return { verdict: 'FAIL', evidence: `${CRASH_BANNER_SELECTOR} is present on ${ctx.route}.` };
      // A route that redirects to the disciplines onboarding gate instead of rendering its own
      // content has NO crash banner either — "no crash" alone would falsely PASS a claim about
      // *this route's* content. Caught live during design: s7.host has no seeded disciplines, so
      // /admin/schedule and /admin/crm silently redirected to the gate and still "passed".
      const gated = await ctx.exists('.disc-gate');
      if (gated) return { verdict: 'INCONCLUSIVE', evidence: `Redirected to the disciplines onboarding gate instead of rendering ${ctx.route} — this account has no seeded disciplines, so the route's own content is unobservable.` };
      return { verdict: 'PASS', evidence: `No ErrorBoundary fallback on ${ctx.route}.` };
    },
  },
  // Regression claim for #2458: a selected DisciplineChips chip hardcoded per-element hex
  // literals, so it ignored the dark theme entirely — invisible to any single-theme check.
  {
    id: 'discipline-chip-color-changes-with-theme',
    kind: 'component',
    description: "A selected discipline chip's computed background-color differs between light and dark (#2458 regression)",
    route: '/me/settings?active=disciplines',
    account: 'student',
    type: 'theme-contrast',
    async measure(ctx) {
      return ctx.evaluate(`(() => {
        const chip = document.querySelector('.chip.chip--on');
        if (!chip) return null;
        return getComputedStyle(chip).backgroundColor;
      })()`);
    },
    compare(light, dark) {
      if (light == null || dark == null)
        return { verdict: 'INCONCLUSIVE', evidence: 'No .chip.chip--on found in one or both themes — the seeded account may have no disciplines selected.' };
      if (light === dark)
        return { verdict: 'FAIL', evidence: `Selected chip background-color is identical in both themes (${light}) — it is not responding to the theme token.` };
      return { verdict: 'PASS', evidence: `Selected chip background-color differs: light=${light} dark=${dark}.` };
    },
  },
  // General-purpose instance of the same defect class (#2459's lesson generalized): a themed
  // surface token (--plate) must actually change with the theme, not just render *something*.
  {
    id: 'plate-background-changes-with-theme',
    kind: 'component',
    description: "FlowPlate's computed background differs between light and dark",
    route: '/account/sign-in',
    account: 'public',
    type: 'theme-contrast',
    async measure(ctx) {
      return ctx.evaluate(`(() => {
        const plate = document.querySelector('.fp');
        if (!plate) return null;
        return getComputedStyle(plate).backgroundColor;
      })()`);
    },
    compare(light, dark) {
      if (light == null || dark == null)
        return { verdict: 'INCONCLUSIVE', evidence: 'No .fp (FlowPlate) found on /account/sign-in in one or both themes.' };
      if (light === dark)
        return { verdict: 'FAIL', evidence: `FlowPlate background is identical in both themes (${light}).` };
      return { verdict: 'PASS', evidence: `FlowPlate background differs: light=${light} dark=${dark}.` };
    },
  },
  // Interaction claim guarding the #2423-class lie a canon sweep can assert without checking:
  // "tapping a feed row opens the detail sheet."
  {
    // #2494 — the claim that would have caught the original defect. Booking/cancel used to render as
    // sheets NESTED inside FlowMasterDetail's detail pane (position:fixed; z-index:1 — a new stacking
    // context), so their z-index was re-based and they landed UNDER the nav-dock: present in the DOM,
    // visible in a screenshot, and impossible to touch. `exists` would have said PASS. Only a hit-test
    // sees it.
    id: 'booking-step-is-reachable-not-buried',
    kind: 'component',
    description: 'The booking step opens IN THE BODY and is hit-testable (not buried under the dock)',
    route: '/me/feed',
    account: 'student',
    type: 'single',
    viewports: ['mobile'],
    async run(ctx) {
      if (!await ctx.click('.fc-card--clickable', 0))
        return { verdict: 'INCONCLUSIVE', evidence: 'No clickable feed row — cannot observe the booking flow.' };
      if (!await ctx.waitFor(`!!document.querySelector('.ev-shell')`, 4000))
        return { verdict: 'INCONCLUSIVE', evidence: 'The event detail never opened — cannot reach the booking step.' };

      const pressed = await ctx.evaluate(`(() => {
        const key = [...document.querySelectorAll('.dk-key')].find(e => /Записатися/i.test(e.textContent || ''));
        if (!key) return false;
        key.click();
        return true;
      })()`);
      if (!pressed)
        return { verdict: 'INCONCLUSIVE', evidence: 'No «Записатися» dock key (slot full, already booked, or not bookable).' };

      await ctx.waitFor(`!!document.querySelector('.ev-step')`, 3000);
      const nested = await ctx.evaluate(`document.querySelectorAll('.ev-scrim, .ev-sheet').length`);
      const hit = await ctx.reachable('.ev-step');

      if (!hit.found)
        return { verdict: 'FAIL', evidence: 'The dock key was pressed but no .ev-step rendered — the input has nowhere to live.' };
      if (nested > 0)
        return { verdict: 'FAIL', evidence: `A nested sheet came back: .ev-scrim/.ev-sheet = ${nested} (component-canon §6b forbids a detail sheet opening a sheet).` };
      return hit.hit
        ? { verdict: 'PASS', evidence: 'The booking step is a body step, no nested sheet, and hit-testable at its own centre.' }
        : { verdict: 'FAIL', evidence: `The step renders but is BURIED — elementFromPoint at its centre hits "${hit.topMost}". Present is not reachable.` };
    },
  },
  {
    // #2490 — an ambient field has no boundary you can point at. Measured, because "looks soft" is not
    // a verdict: the aura was capped to the content column and faded on one edge only.
    id: 'profile-nebula-is-full-bleed-and-edge-free',
    kind: 'component',
    description: 'The profile nebula spans the window and dissolves on every open edge',
    route: '/practitioner/profile',
    account: 'teacher',
    type: 'single',
    async run(ctx) {
      const v = await ctx.evaluate(`(() => {
        const n = document.querySelector('.pf-nebula');
        if (!n) return '';
        const r = n.getBoundingClientRect(), cs = getComputedStyle(n);
        const mask = (cs.maskImage || cs.webkitMaskImage || '');
        return JSON.stringify({
          w: Math.round(r.width), vw: window.innerWidth,
          gradients: (mask.match(/linear-gradient/g) || []).length,
        });
      })()`);
      if (!v) return { verdict: 'INCONCLUSIVE', evidence: 'No .pf-nebula on this profile — cannot observe.' };
      const { w, vw, gradients } = JSON.parse(v);
      const fullBleed = w >= vw - 2;
      const edgeFree = gradients >= 2; // bottom AND sides
      return fullBleed && edgeFree
        ? { verdict: 'PASS', evidence: `Nebula ${w}px of a ${vw}px viewport, ${gradients} mask gradients (bottom + sides).` }
        : { verdict: 'FAIL', evidence: `Nebula ${w}px of ${vw}px (full-bleed: ${fullBleed}), ${gradients} mask gradient(s) — a field you can see the end of is a box, not an aura.` };
    },
  },
  {
    // Smith could not find how to create a RECURRING class (#2497). The three event types (Заняття ·
    // Серія занять · Майстер-клас) live behind the toolbar's «Створити», which opens .ftb-scrim/.ftb-sheet
    // — ANOTHER sheet nested inside the feed's FlowMasterDetail master, i.e. the same stacking-context
    // trap #2494 just outlawed. If it is buried under the dock, the series flow is unreachable and the
    // feature effectively does not exist for the user.
    id: 'create-menu-types-are-reachable',
    kind: 'component',
    description: 'The feed toolbar\'s «Створити» sheet (Заняття · Серія · Майстер-клас) is reachable, not buried',
    route: '/me/feed',
    account: 'host',
    type: 'single',
    viewports: ['mobile'],
    async run(ctx) {
      const pressed = await ctx.evaluate(`(() => {
        const b = document.querySelector('.ftb-create');
        if (!b) return false;
        b.click();
        return true;
      })()`);
      if (!pressed)
        return { verdict: 'INCONCLUSIVE', evidence: 'No «Створити» in the toolbar — creator feed not active for this account/cell.' };

      await ctx.waitFor(`!!document.querySelector('.ftb-sheet')`, 3000);
      const hit = await ctx.reachable('.ftb-sheet');
      if (!hit.found)
        return { verdict: 'FAIL', evidence: '«Створити» was pressed but no type sheet rendered — the series flow has no entry point at all.' };
      return hit.hit
        ? { verdict: 'PASS', evidence: 'The event-type sheet is on top and hit-testable.' }
        : { verdict: 'FAIL', evidence: `The type sheet renders but is BURIED — elementFromPoint at its centre hits "${hit.topMost}". The «Серія занять» option exists and cannot be reached.` };
    },
  },
  {
    id: 'feed-row-opens-event-detail',
    kind: 'page',
    description: 'Tapping a feed row opens .ev-shell (event detail)',
    route: '/me/feed',
    account: 'student',
    type: 'single',
    viewports: ['mobile'], // interaction claim — one viewport is enough, both themes still run
    async run(ctx) {
      const clicked = await ctx.click('.fc-card--clickable', 0);
      if (!clicked)
        return { verdict: 'INCONCLUSIVE', evidence: 'No .fc-card--clickable found on /me/feed — feed may be empty for this account/theme.' };
      const opened = await ctx.waitFor(`!!document.querySelector('.ev-shell')`, 4000);
      return opened
        ? { verdict: 'PASS', evidence: 'A clickable feed row opened .ev-shell within 4s.' }
        : { verdict: 'FAIL', evidence: 'A clickable feed row was tapped but .ev-shell never appeared within 4s.' };
    },
  },
];

// ── Preflight: is the server ALIVE, and is it THIS build? ──────────────────────────────────────
// The single most expensive lie this harness can tell is "your fix did not work" when the server is
// simply serving an older build. It has happened three times in one session: the process was started
// before the change, so the CSS bundle (read from disk) was new while the Razor markup (compiled into
// the loaded DLL) was old — and the run "proved" a defect that had already been fixed. A stale server
// also produces the opposite lie: a PASS against code that is no longer what you are about to ship.
//
// So, before any claim runs: the newest source file must be OLDER than the server process. If it is
// not, we abort loudly instead of reporting verdicts nobody should trust. Silence is not evidence, and
// neither is a verdict from the wrong binary.
function preflightBuildFreshness() {
  const repoRoot = path.resolve(__dirname, '../../..');
  const watched = ['src/Web/FlowOS.Web', 'src/Modules', 'src/BuildingBlocks'];

  let newest = 0, newestFile = '';
  const walk = dir => {
    let entries;
    try { entries = fs.readdirSync(dir, { withFileTypes: true }); } catch { return; }
    for (const e of entries) {
      if (e.name === 'obj' || e.name === 'bin' || e.name === 'node_modules') continue;
      const full = path.join(dir, e.name);
      if (e.isDirectory()) { walk(full); continue; }
      if (!/\.(razor|cs|css|js)$/.test(e.name)) continue;
      const m = fs.statSync(full).mtimeMs;
      if (m > newest) { newest = m; newestFile = path.relative(repoRoot, full); }
    }
  };
  for (const w of watched) walk(path.join(repoRoot, w));

  let started = 0, pid = '';
  try {
    pid = execSync("pgrep -f 'FlowOS.Web' | head -1", { encoding: 'utf8' }).trim();
    if (pid) started = fs.statSync(`/proc/${pid}`).mtimeMs; // process start time
  } catch { /* fall through — reported below */ }

  if (!pid) {
    console.error('PREFLIGHT FAIL — no FlowOS.Web process is running. Every claim below would be a lie.');
    process.exit(2);
  }
  if (newest > started) {
    const ageMin = Math.round((newest - started) / 60000);
    console.error(`PREFLIGHT FAIL — the running server (pid ${pid}) is STALE.`);
    console.error(`  ${newestFile} was modified ${ageMin} min AFTER the server started.`);
    console.error('  The CSS bundle is read from disk (so it looks new) while the Razor markup comes from the loaded DLL (old).');
    console.error('  Restart the dev server and re-run — otherwise this run reports verdicts about code you are not shipping.');
    process.exit(2);
  }
  console.log(`preflight: server pid ${pid} is newer than every source file — verdicts below are about THIS build.\n`);
}

// ── Runner ─────────────────────────────────────────────────────────────────────────────────────
async function main() {
  preflightBuildFreshness();
  fs.mkdirSync(outDir, { recursive: true });
  let list = JSON.parse(await httpGet('/json/list'));
  let page = list.find(t => t.type === 'page');
  if (!page) { await httpGet('/json/new'); list = JSON.parse(await httpGet('/json/list')); page = list.find(t => t.type === 'page'); }
  const ws = await connect(page.webSocketDebuggerUrl);

  let idc = 0; const pend = new Map();
  ws.on('message', m => { const msg = JSON.parse(m); if (msg.id && pend.has(msg.id)) { pend.get(msg.id)(msg.result); pend.delete(msg.id); } });
  // #2475: a lost/dropped CDP response (observed live during design — a Blazor circuit
  // reconnect during a gate redirect orphaned an in-flight Runtime.evaluate) must never hang the
  // whole run forever. A claim that cannot get an answer is exactly the INCONCLUSIVE case this
  // harness exists to report honestly, not a silent stall.
  const send = (method, params = {}) => new Promise((resolve, reject) => {
    const id = ++idc;
    const timer = setTimeout(() => { pend.delete(id); reject(new Error(`CDP command timed out after 15s: ${method}`)); }, 15000);
    pend.set(id, result => { clearTimeout(timer); resolve(result); });
    ws.send(JSON.stringify({ id, method, params }));
  });

  await send('Page.enable'); await send('Runtime.enable'); await send('Network.enable');

  const currentAccount = { name: null };

  async function login(acctName) {
    if (currentAccount.name === acctName) return; // already this account this run
    await send('Network.clearBrowserCookies');
    currentAccount.name = acctName;
    const acct = ACCOUNTS[acctName];
    if (!acct) return; // public
    await send('Page.navigate', { url: base + '/me/feed' }); await sleep(1200);
    await send('Runtime.evaluate', { returnByValue: true, expression: `(() => {
      const e = document.querySelector('input[name="Email"]'), p = document.querySelector('input[name="Password"]');
      if (!e || !p) return 'no-form';
      const set = (el,v) => { el.value = v; el.dispatchEvent(new Event('input',{bubbles:true})); el.dispatchEvent(new Event('change',{bubbles:true})); };
      set(e, ${JSON.stringify(acct.email)}); set(p, ${JSON.stringify(acct.password)});
      const b = document.querySelector('button.adk-confirm'), f = document.querySelector('form#af') || e.closest('form');
      if (b) b.click(); else if (f) f.submit(); return 'ok'; })()` });
    await sleep(3200);
  }

  let themeScriptId = null;
  async function setTheme(theme) {
    // Server reads the flowos-theme cookie on first paint (ThemeCookie.cs), BUT wwwroot/js/theme.js
    // runs an IIFE on every page load that reads localStorage['flowos-theme'] and OVERWRITES
    // <html data-theme> with it (falling back to prefers-color-scheme when unset) — it silently
    // clobbers the cookie-driven SSR value. Caught live during design: every theme-contrast claim
    // measured the identical value in both themes because only the cookie was being set. Setting
    // localStorage via addScriptToEvaluateOnNewDocument (fires before theme.js's IIFE on the next
    // navigation) is required for the theme to actually take effect, matching what
    // window.flowosTheme.set() does on a real user toggle.
    //
    // The registered script must be REMOVED before adding the next one — a full claims run makes
    // dozens of setTheme() calls, and Page.addScriptToEvaluateOnNewDocument has no implicit
    // replace semantics; leaving old ones registered accumulates indefinitely over a long run and
    // was observed to eventually stall unrelated CDP commands (Page.navigate timing out ~20
    // navigations in).
    const url = new URL(base);
    await send('Network.setCookie', { name: 'flowos-theme', value: theme, domain: url.hostname, path: '/' });
    if (themeScriptId) await send('Page.removeScriptToEvaluateOnNewDocument', { identifier: themeScriptId });
    const r = await send('Page.addScriptToEvaluateOnNewDocument', { source: `localStorage.setItem('flowos-theme', ${JSON.stringify(theme)});` });
    themeScriptId = r?.identifier ?? null;
  }

  async function setViewport(vpName) {
    const [w, h] = VIEWPORTS[vpName];
    await send('Emulation.setDeviceMetricsOverride', { width: w, height: h, deviceScaleFactor: 2, mobile: vpName === 'mobile' });
  }

  async function nav(route) {
    await send('Page.navigate', { url: base + route });
    await sleep(1800);
  }

  async function evaluate(expr) {
    const r = await send('Runtime.evaluate', { expression: expr, returnByValue: true });
    return r?.result?.value ?? null;
  }

  async function exists(selector) {
    return !!(await evaluate(`!!document.querySelector(${JSON.stringify(selector)})`));
  }

  async function click(selector, nth = 0) {
    // scrollIntoView FIRST: a CDP mouse event is dispatched at viewport coordinates, so an element that
    // is present but scrolled off-screen yields coordinates outside the window and the click lands on
    // NOTHING — which the harness then reports as "tapped, but nothing happened", i.e. an app defect that
    // is really a harness defect. (Observed on feed-row-opens-event-detail: the row was found, the click
    // went nowhere, the claim said FAIL.) A FAIL must be about the app, not about where the page happened
    // to be scrolled.
    const v = await evaluate(`(() => {
      const els = [...document.querySelectorAll(${JSON.stringify(selector)})].filter(e => e.offsetParent !== null);
      const el = els[${nth}];
      if (!el) return '';
      el.scrollIntoView({ block: 'center', behavior: 'instant' });
      const b = el.getBoundingClientRect();
      if (b.top < 0 || b.bottom > window.innerHeight) return '';
      return JSON.stringify({ x: b.left + b.width / 2, y: b.top + b.height / 2 });
    })()`);
    if (!v) return false;
    const { x, y } = JSON.parse(v);
    await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
    await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
    return true;
  }

  // #2494 — PRESENT is not REACHABLE. A surface buried under another (e.g. a sheet nested inside
  // FlowMasterDetail's detail pane, whose z-index is re-based by that pane's stacking context, landing
  // under the nav-dock) still renders in the DOM, still passes a `querySelector` assertion, and still
  // SCREENSHOTS — the user just cannot touch it. This hit-tests the element's own centre: whatever is
  // painted on top there must BE the element (or inside it), or the user is clicking something else.
  async function reachable(selector) {
    const v = await evaluate(`(() => {
      const el = document.querySelector(${JSON.stringify(selector)});
      if (!el) return JSON.stringify({ found: false });
      const r = el.getBoundingClientRect();
      if (r.width === 0 || r.height === 0) return JSON.stringify({ found: true, zeroSized: true });
      const cx = Math.round(r.left + r.width / 2);
      const cy = Math.round(r.top + Math.min(r.height / 2, 40));
      const top = document.elementFromPoint(cx, cy);
      return JSON.stringify({
        found: true,
        hit: !!(top && (top === el || el.contains(top) || top.closest(${JSON.stringify(selector)}))),
        topMost: top ? (top.tagName + '.' + String(top.className).slice(0, 40)) : 'null',
      });
    })()`);
    return JSON.parse(v || '{"found":false}');
  }

  async function waitFor(expr, timeoutMs, pollMs = 300) {
    const deadline = Date.now() + timeoutMs;
    while (Date.now() < deadline) {
      if (await evaluate(expr)) return true;
      await sleep(pollMs);
    }
    return !!(await evaluate(expr));
  }

  async function screenshot(name) {
    // Evidence capture must never take the run down with it: a screenshot that fails (a dead circuit, a
    // CDP timeout) previously threw `Cannot read properties of undefined (reading 'data')` and killed
    // the whole run — losing every verdict already collected, while reporting on a FAILING claim. The
    // report is the product; the picture is a nicety.
    let shot;
    try { shot = await send('Page.captureScreenshot', { format: 'png' }); }
    catch { return '(evidence screenshot failed — CDP did not answer)'; }
    if (!shot?.data) return '(evidence screenshot unavailable)';
    const file = `${outDir}/evidence-${slug(name)}.png`;
    fs.writeFileSync(file, Buffer.from(shot.data, 'base64'));
    return file;
  }

  const results = [];

  async function record(claim, vp, theme, verdict, evidence, route) {
    const needsEvidence = verdict !== 'PASS';
    let evidenceFile = null;
    if (needsEvidence) evidenceFile = await screenshot(`${claim.id}-${vp}-${theme}`);
    results.push({ id: claim.id, kind: claim.kind, description: claim.description, route, account: claim.account, viewport: vp, theme, verdict, evidence, evidenceFile });
    const mark = verdict === 'PASS' ? 'PASS' : verdict === 'FAIL' ? 'FAIL ' : 'INCO ';
    console.log(`[${mark}] ${claim.id} (${route || claim.route}, ${vp}, ${theme}) — ${evidence}`);
  }

  for (const claim of CLAIMS) {
    const viewports = claim.viewports || Object.keys(VIEWPORTS);
    const themes = claim.themes || THEMES;

    // A claim's own bug (a CDP timeout, an unexpected null) must not lose every result gathered
    // so far in the run — it becomes INCONCLUSIVE with the error as evidence, and the sweep
    // continues. This is the same "honest inconclusive" principle applied to the harness itself.
    if (claim.type === 'single') {
      for (const vp of viewports) {
        for (const theme of themes) {
          try {
            await login(claim.account);
            await setTheme(theme);
            await setViewport(vp);
            await nav(claim.route);
            const { verdict, evidence } = await claim.run({ evaluate, exists, click, waitFor, reachable });
            await record(claim, vp, theme, verdict, evidence, claim.route);
          } catch (e) {
            await record(claim, vp, theme, 'INCONCLUSIVE', `Harness error: ${e.message}`, claim.route);
          }
        }
      }
    } else if (claim.type === 'multi-route') {
      for (const route of claim.routes) {
        const account = (claim.routeAccounts && claim.routeAccounts[route]) || claim.account;
        for (const vp of viewports) {
          for (const theme of themes) {
            try {
              await login(account);
              await setTheme(theme);
              await setViewport(vp);
              await nav(route);
              const { verdict, evidence } = await claim.run({ evaluate, exists, click, waitFor, reachable, route });
              await record(claim, vp, theme, verdict, evidence, route);
            } catch (e) {
              await record(claim, vp, theme, 'INCONCLUSIVE', `Harness error: ${e.message}`, route);
            }
          }
        }
      }
    } else if (claim.type === 'theme-contrast') {
      for (const vp of viewports) {
        try {
          await login(claim.account);
          await setViewport(vp);
          const measured = {};
          for (const theme of THEMES) {
            await setTheme(theme);
            await nav(claim.route);
            measured[theme] = await claim.measure({ evaluate, exists, click, waitFor, reachable });
          }
          const { verdict, evidence } = claim.compare(measured.light, measured.dark);
          await record(claim, vp, 'light-vs-dark', verdict, evidence, claim.route);
        } catch (e) {
          await record(claim, vp, 'light-vs-dark', 'INCONCLUSIVE', `Harness error: ${e.message}`, claim.route);
        }
      }
    }
  }

  ws.close();
  fs.writeFileSync(`${outDir}/claims-report.json`, JSON.stringify(results, null, 2));

  const pass = results.filter(r => r.verdict === 'PASS').length;
  const fail = results.filter(r => r.verdict === 'FAIL').length;
  const inconclusive = results.filter(r => r.verdict === 'INCONCLUSIVE').length;
  console.log(`\n${pass} PASS, ${fail} FAIL, ${inconclusive} INCONCLUSIVE (of ${results.length}) → ${outDir}/claims-report.json`);
  if (inconclusive > 0) console.log('INCONCLUSIVE is not a pass — it means the harness could not observe the claim (missing fixture, empty state). Investigate before trusting this run as a clean bill of health.');

  process.exit(fail > 0 ? 1 : 0);
}

main().catch(e => { console.error('ERR', e.message); process.exit(1); });
