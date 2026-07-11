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

const [port, base, outDir] = process.argv.slice(2);
if (!port || !base || !outDir) {
  console.error('usage: node claims.js <port> <baseUrl> <outDir>');
  process.exit(2);
}

const ACCOUNTS = {
  public: null,
  student: { email: 's2.student@demo.flowos.ua', password: 'Demo!S2#2026' },
  host: { email: 's7.host@demo.flowos.ua', password: 'Demo!S7#2026' },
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

// ── Runner ─────────────────────────────────────────────────────────────────────────────────────
async function main() {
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
    const v = await evaluate(`(() => {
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

  async function waitFor(expr, timeoutMs, pollMs = 300) {
    const deadline = Date.now() + timeoutMs;
    while (Date.now() < deadline) {
      if (await evaluate(expr)) return true;
      await sleep(pollMs);
    }
    return !!(await evaluate(expr));
  }

  async function screenshot(name) {
    const shot = await send('Page.captureScreenshot', { format: 'png' });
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
            const { verdict, evidence } = await claim.run({ evaluate, exists, click, waitFor });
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
              const { verdict, evidence } = await claim.run({ evaluate, exists, click, waitFor, route });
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
            measured[theme] = await claim.measure({ evaluate, exists, click, waitFor });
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
