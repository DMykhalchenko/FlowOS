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

const fs = require('fs');
const path = require('path');
const { execSync } = require('child_process');
const { connect: connectCdp, sleep, fillAndSubmitLogin, readPointerMedia } = require('./_cdp');

const [port, base, outDir, only] = process.argv.slice(2);
if (!port || !base || !outDir) {
  console.error('usage: node claims.js <port> <baseUrl> <outDir> [idSubstring]');
  process.exit(2);
}

const ACCOUNTS = {
  public: null,
  student: { email: 's2.student@demo.flowos.ua', password: 'Demo!S2#2026' },
  host: { email: 's7.host@demo.flowos.ua', password: 'Demo!S7#2026' },
  // Added with the profile-nebula claim (#2490): a claim naming an account that does not exist here
  // logs in nowhere and reports INCONCLUSIVE — honest, but silently blind. Keep this map complete.
  teacher: { email: 's6.teacher@demo.flowos.ua', password: 'Demo!S6#2026' },
  // The S5 cast (#2599/#2726): the one class in the demo that was really CONDUCTED and SEALED.
  // s5.teacher is the only teacher who actually teaches; s5.student1 is the only person with a live
  // reflection to answer. Their claims were added in #2728 and named accounts that were never added
  // HERE — so the runner logged in nowhere and both claims quietly measured the sign-in page. Exactly
  // the trap this map's own note warns about. Keep it complete.
  s5teacher: { email: 's5.teacher@demo.flowos.ua', password: 'Demo!S5#2026' },
  s5student: { email: 's5.student1@demo.flowos.ua', password: 'Demo!S5#2026' },
  // The S10 pair (#3294): the only two accounts in the demo that can observe the free-trial decision.
  // They differ in exactly ONE fact — a confirmed booking in Hatha — so the badge claim below and its
  // control read the same slot on the same route and can only disagree because of who is looking.
  s10newcomer: { email: 's10.student.newcomer@demo.flowos.ua', password: 'Demo!S10#2026' },
  s10returning: { email: 's10.student.returning@demo.flowos.ua', password: 'Demo!S10#2026' },
  // The populated STUDIO host (#3285): the scenario hosts own one or two slots each, so a claim that
  // needs a page with real content on it reads an almost-empty surface from them and reports
  // INCONCLUSIVE forever. flow.kyiv carries 16 future + 5 past slots.
  studio: { email: 'flow.kyiv@demo.flowos.ua', password: 'Demo!Studio#2026' },
};
const VIEWPORTS = { mobile: [390, 844], desktop: [1440, 900] };
const THEMES = ['light', 'dark'];

const slug = s => s.replace(/[^a-z0-9]+/gi, '-').replace(/^-|-$/g, '').toLowerCase() || 'root';

// The claims themselves live in claims/<area>.js (split out of this file, #10046); claims/index.js states the order.
const CLAIMS = require('./claims/index');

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
  const repoRoot = path.resolve(__dirname, '../../../..');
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

  // Resolve the server by the PORT IT OWNS, not by a name match. `pgrep -f 'FlowOS.Web'` matches any
  // command line containing the string — and every machine here is also a build node, so a concurrent
  // CI job running `dotnet publish ./src/Web/FlowOS.Web/FlowOS.Web.csproj` wins `head -1` and the
  // preflight then reports the DEV SERVER as stale, aborting a run whose server was seconds old (hit
  // live on #3552). The port owner is the process actually answering the claims, by definition.
  let started = 0, pid = '';
  try {
    const portUrl = new URL(base);
    pid = execSync(`ss -ltnp 2>/dev/null | grep ':${portUrl.port} ' | grep -oP 'pid=\\K[0-9]+' | head -1`, { encoding: 'utf8', shell: '/bin/bash' }).trim();
    if (!pid) pid = execSync("pgrep -f 'FlowOS.Web/bin/.*/FlowOS.Web$' | head -1", { encoding: 'utf8' }).trim();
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
  // #2475: a lost/dropped CDP response (observed live during design — a Blazor circuit
  // reconnect during a gate redirect orphaned an in-flight Runtime.evaluate) must never hang the
  // whole run forever. A claim that cannot get an answer is exactly the INCONCLUSIVE case this
  // harness exists to report honestly, not a silent stall. connectCdp()'s `send` already times out
  // a command after 15s for exactly this reason (see _cdp.js).
  const { ws, send } = await connectCdp(port);

  await send('Page.enable'); await send('Runtime.enable'); await send('Network.enable');

  // #3013 — see cdpshot.js: the reused browser container serves a CACHED CSS bundle after a rebuild,
  // so a screenshot can show the OLD styles while the server serves the new ones. A verification
  // shooter must never read a cache.
  await send('Network.setCacheDisabled', { cacheDisabled: true });

  // #3384 — CookieConsent (component-canon §12, #3340) renders `position: fixed; bottom: …` at
  // `z-index: 40`, explicitly ABOVE the dock's `z-index: 30` ("a first-visit consent choice
  // precedes navigation", CookieConsent.razor.css) — and `login()` below clears cookies per
  // account, so every claim run starts from a genuinely undecided consent state. consent.js only
  // shows the banner while `!state.decided` (read from localStorage, cookie as fallback) — with no
  // decision recorded, the banner sits over the dock for the WHOLE run, and a `ctx.click` dispatched
  // at the dock's own coordinates lands on the banner instead. This is what «the dock key was pressed
  // and NOTHING came back» and «confirm was pressed and nothing had happened 12s later» actually were:
  // the harness never reached the app's control. Seed a decided state before the FIRST navigation —
  // same technique as setTheme's registered script — so the banner never has anything to intercept.
  //
  // #3630 — the seed must carry the CURRENT policy version. consent.js now compares the stored `v`
  // against its own VERSION and rejects a mismatch, so a seed left on an old version is silently no
  // seed at all: the banner returns, sits over the dock, and every claim that clicks a dock key starts
  // failing for a reason nowhere near itself — the exact regression this seed exists to prevent, now
  // reachable by editing an unrelated file. It is exposed on `ctx` so a claim can ASSERT the two agree
  // (`consent-version-bump-actually-re-asks`), turning that drift from a silent breakage into a named
  // failure. Bump this whenever `VERSION` in wwwroot/js/consent.js is bumped.
  const CONSENT_SEED_VERSION = 2;
  const CONSENT_SEED = `try { localStorage.setItem('flowos-consent', JSON.stringify({ essential: true, analytics: false, marketing: false, decided: true, v: ${CONSENT_SEED_VERSION} })); } catch (e) {}`;
  let consentSeedId = (await send('Page.addScriptToEvaluateOnNewDocument', { source: CONSENT_SEED }))?.identifier ?? null;

  // …with one exception: a claim ABOUT the banner has to be able to see it. The seed above re-runs on
  // every document, so a claim that merely clears localStorage is overwritten on its own reload and
  // concludes «the banner never appeared» — a false INCONCLUSIVE about a working banner, which is the
  // harness lying about itself (#3552; it cost an hour before the seed was found). withConsentBanner()
  // lifts the seed, runs the body, and re-arms it afterwards even if the body throws, so no other
  // claim inherits an un-suppressed banner over the dock.
  async function withConsentBanner(body) {
    if (consentSeedId) { await send('Page.removeScriptToEvaluateOnNewDocument', { identifier: consentSeedId }); consentSeedId = null; }
    try { return await body(); }
    finally {
      consentSeedId = (await send('Page.addScriptToEvaluateOnNewDocument', { source: CONSENT_SEED }))?.identifier ?? null;
    }
  }

  const currentAccount = { name: null };

  // #3682 — a claim whose account is used NOWHERE else in the suite (e.g. `s5student`, used only by
  // `reflection-door-exists`) forces login() through its real credentials flow every run, never the
  // no-op path. Immediately afterward the caller's own nav() re-navigates to the SAME route — a
  // second full page load / fresh Blazor Server circuit, fired back-to-back with the one login()
  // itself just paid for, on a circuit that has never rendered anything before. Every other claim on
  // `/me/feed` shares an account (`student`/`host`) an EARLIER claim already logged into, so its
  // nav() is that account's first real page load, not a second one stacked on a brand-new circuit —
  // this is the only claim in the suite structurally exposed to that double-hit, on every run, which
  // is exactly the "claim order decides who is exposed" shape this task was filed to name.
  // Two changes: (1) log in AT the claim's own target route — `RedirectToSignIn.razor` sends any
  // unauthenticated request to `/account/sign-in?returnUrl=<original>` and `AccountEndpoints.HandleLogin`
  // redirects to that sanitized `returnUrl` on success, so navigating straight to `route` lets the
  // app's own redirect chain carry the login form there directly. (2) the return value tells the
  // caller whether a REAL (not no-op) login just landed exactly on that route, so it can apply the
  // theme in place (`window.flowosTheme.set`, wwwroot/js/theme.js — no reload required) instead of
  // discarding the circuit login() just established with an immediate second navigate.
  async function login(acctName, route) {
    if (currentAccount.name === acctName) return { fresh: false, landedOn: null };
    await send('Network.clearBrowserCookies');
    currentAccount.name = acctName;
    const acct = ACCOUNTS[acctName];
    if (!acct) return { fresh: false, landedOn: null }; // public

    // A Blazor Server form is inert until its CIRCUIT connects. This used to navigate, wait a flat
    // 1200ms, click «Увійти» once, wait 3200ms and walk away — so a click dispatched into a page whose
    // circuit had not yet attached did NOTHING, and every claim for that account then ran against the
    // SIGN-IN PAGE and reported it as an empty feed. It survived only because the first accounts to log
    // in did so after the app was warm; the two claims added in #2728 happened to run FIRST, and the
    // harness quietly blamed the app for its own haste (the evidence screenshot showed the login form).
    //
    // So: submit, and CHECK. Retry while the form is still there — a form that will not go away after
    // several honest attempts is a real problem, and it says so instead of pretending to be logged in.
    // #5281 — the submit-and-check now lives in fillAndSubmitLogin, which throws rather than reporting
    // a code, so the retry here is a try/catch. Two stale reads were removed with it, and both had the
    // same cause: DEC-121 moved email/password into the auth sheet, so `input[name="Email"]` is absent
    // from the door itself. The helper's old 'no-form' was read HERE as "already signed in", and the
    // wait loop below asserted that same absent field had cleared — a condition true before anything
    // was typed. Between them, a failed login reported success twice and every claim for the account
    // then ran against a logged-out page while the harness called it fresh.
    const landedOn = route || '/me/feed';
    for (let attempt = 1; attempt <= 4; attempt++) {
      await send('Page.navigate', { url: base + landedOn });
      await sleep(2000);
      try {
        const result = await fillAndSubmitLogin(send, acct.email, acct.password);
        if (result === 'ok') return { fresh: true, landedOn };

        // 'already-signed-in' means no sign-in door on the page. Trusting that alone is how the old
        // bug read, so confirm we are not simply sitting ON the door with it not yet rendered.
        const onSignIn = await send('Runtime.evaluate', {
          returnByValue: true,
          expression: `location.pathname.startsWith('/account/sign-in')`,
        });
        if (onSignIn?.result?.value !== true) return { fresh: false, landedOn };
        console.error(`  … login as ${acctName}: still on the sign-in route with no door rendered (attempt ${attempt}/4) — the circuit was probably not connected yet; retrying.`);
      } catch (err) {
        console.error(`  … login as ${acctName} (attempt ${attempt}/4): ${err.message}`);
      }
    }
    console.error(`  ! login as ${acctName} FAILED after 4 attempts — every claim for this account will report INCONCLUSIVE, and that is the harness, not the app.`);
    return { fresh: false, landedOn };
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

  // #3682 — companion to setTheme() for the one case where a reload would be a wasted, racy second
  // circuit connect: right after login() lands FRESH on the exact page a claim wants (see login()'s
  // comment). Registering a script for the "next navigation" is useless when there won't be one, so
  // apply the theme directly against the page login() already rendered — same effect as a real user
  // hitting the toggle (`window.flowosTheme.set()`, wwwroot/js/theme.js), just invoked over CDP.
  // Still arms the registered script afterward, for whatever navigation this account's NEXT claim
  // (if any) performs.
  async function applyThemeNow(theme) {
    const url = new URL(base);
    await send('Network.setCookie', { name: 'flowos-theme', value: theme, domain: url.hostname, path: '/' });
    await send('Runtime.evaluate', {
      expression: `window.flowosTheme && window.flowosTheme.set(${JSON.stringify(theme)});`,
    });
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

  // A hover state cannot be asserted without a real pointer: :hover is not settable from script, and a
  // dispatched mouseover event does not change the computed style. So the runner needs to be able to
  // MOVE the mouse and leave it somewhere, separately from clicking (#3355 — the canon's "--take on
  // hover" had lived in zero CSS files, precisely the kind of rule nothing could check).
  async function mouseMove(x, y) {
    await send('Input.dispatchMouseEvent', { type: 'mouseMoved', x, y, button: 'none' });
    await sleep(250);
    return true;
  }

  // #4053 — moving a mouse is not the same as being a device that HOVERS. component-canon §1a puts
  // every hover rule behind `@media (hover: hover)`, and the default Chrome container reports
  // `hover: none` / `pointer: none`, so in it a guarded rule is inert no matter how real the pointer
  // events are. A claim about hover run there returns FAIL for a rule that is correct — the mirror of
  // #3997, where the harness reported PASS on a rule that was dead. Neither answer is about the rule.
  //
  // So: a claim declares `requiresHover: true`, and the runner turns a non-hovering browser into
  // INCONCLUSIVE with the launch line, rather than letting the claim produce a verdict about the
  // container. `Emulation.setEmulatedMedia` cannot rescue this — it accepts the hover feature and
  // ignores it (measured; see _cdp.js's readPointerMedia).
  async function pointerMedia() {
    return await readPointerMedia(send);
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

  // Optional 4th arg narrows the sweep to the claims whose id contains it — a full run is minutes,
  // and re-proving ONE claim green in both themes is the normal loop while fixing a claim (#3370).
  // It never widens the set, and the summary below still counts only what actually ran, so a filtered
  // run cannot be mistaken for a clean full one.
  const selected = only ? CLAIMS.filter(c => c.id.includes(only)) : CLAIMS;
  if (only) {
    if (selected.length === 0) {
      console.error(`no claim id contains "${only}" — nothing to run`);
      process.exit(2);
    }
    console.log(`filter "${only}" → ${selected.length} of ${CLAIMS.length} claims; this is NOT a full sweep`);
  }

  const HOVER_CONTAINER_HINT =
    'Start the desktop-pointer container and point the run at it: podman run -d --rm --name flowos-cdp-hover ' +
    '-p 127.0.0.1:9224:9222 --add-host=host.containers.internal:host-gateway docker.io/chromedp/headless-shell ' +
    '--no-sandbox --use-gl=angle --use-angle=swiftshader --remote-debugging-address=0.0.0.0 --remote-debugging-port=9223 ' +
    '--blink-settings=primaryHoverType=2,availableHoverTypes=2,primaryPointerType=4,availablePointerTypes=4';

  for (const claim of selected) {
    const viewports = claim.viewports || Object.keys(VIEWPORTS);
    const themes = claim.themes || THEMES;

    // The pointer is a property of the CONTAINER, not of the page, so this is read once per claim and
    // cannot change under it. A hover claim in a non-hovering browser is INCONCLUSIVE, never a verdict.
    if (claim.requiresHover) {
      const m = await pointerMedia();
      if (m.hover !== 'hover') {
        await record(claim, viewports[0], themes[0], 'INCONCLUSIVE',
          `This browser reports hover=${m.hover} pointer=${m.pointer}, so every rule inside @media (hover: hover) is inert in it (component-canon §1a) and any verdict here would be about the container, not the rule. ${HOVER_CONTAINER_HINT}`,
          claim.route || (claim.routes && claim.routes[0]));
        continue;
      }
    }

    // A claim's own bug (a CDP timeout, an unexpected null) must not lose every result gathered
    // so far in the run — it becomes INCONCLUSIVE with the error as evidence, and the sweep
    // continues. This is the same "honest inconclusive" principle applied to the harness itself.
    if (claim.type === 'single') {
      for (const vp of viewports) {
        for (const theme of themes) {
          try {
            const { fresh, landedOn } = await login(claim.account, claim.route);
            await setViewport(vp);
            if (fresh && landedOn === claim.route) {
              // login() just rendered this exact route for the first time on this account — a second
              // Page.navigate here would tear that circuit down and reconnect it seconds later for no
              // reason (#3682). Apply the theme in place instead of reloading to apply it.
              await applyThemeNow(theme);
            } else {
              await setTheme(theme);
              await nav(claim.route);
            }
            const { verdict, evidence } = await claim.run({ evaluate, exists, click, mouseMove, pointerMedia, waitFor, reachable, withConsentBanner, consentSeedVersion: CONSENT_SEED_VERSION });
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
              const { verdict, evidence } = await claim.run({ evaluate, exists, click, mouseMove, pointerMedia, waitFor, reachable, withConsentBanner, consentSeedVersion: CONSENT_SEED_VERSION, route });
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
            measured[theme] = await claim.measure({ evaluate, exists, click, mouseMove, pointerMedia, waitFor, reachable });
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
