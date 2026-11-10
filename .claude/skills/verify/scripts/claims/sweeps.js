// SPDX-License-Identifier: Apache-2.0
// Claims — whole-app sweeps: no crash banner on any route, no surface scrolls horizontally. Split out of claims.js (#10046); the runner and the claim shapes are documented there.

const { CRASH_BANNER_SELECTOR } = require('./_shared');

module.exports = [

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
  // Regression claim for #3589: the calendar's WEEK view scrolled horizontally on mobile. The whole app
  // is one mobile-width column (page-canon §1), so a page that drags sideways is always a defect.
  //
  // What this asserts, precisely: the PAGE'S OWN scroller must not scroll horizontally. Not "no element
  // scrolls horizontally" — the feed ring is a legitimate horizontal swipe and a blanket rule would fail
  // on it, which is how a guard gets switched off. The offender here was `main.flow-content` at 408 vs a
  // 390 viewport.
  //
  // Note WHY this needs to be a live claim and not a static one: nothing in the CSS says 380. The width
  // came from a grid item's automatic minimum size resolving to the min-content of a `white-space: nowrap`
  // title — a number that only exists once real text is laid out at a real viewport width. A static reader
  // sees `grid-template-columns: 1fr` and concludes the column fits.
  //
  // It also has to reach WEEK mode, which /calendar does not open in. A claim that measured the default
  // month grid would have passed on the shipped defect — month mode was measured and never overflowed.
  {
    id: 'no-surface-scrolls-horizontally',
    kind: 'page',
    description: "The page's own scroll container never scrolls horizontally at mobile width (#3589)",
    routes: ['/calendar', '/me/feed', '/admin/schedule', '/me/settings'],
    account: 'studio',
    routeAccounts: { '/me/feed': 'student', '/me/settings': 'student' },
    type: 'multi-route',
    async run(ctx) {
      // /calendar opens in MONTH mode; the defect lives in WEEK. The segment's first item is Тиждень
      // (FlowCalendar's _modeIndex: Week = 0), selected structurally so it survives localization.
      if (ctx.route === '/calendar') {
        if (!await ctx.click('.fcal-seg .seg-item', 0))
          return { verdict: 'INCONCLUSIVE', evidence: 'Could not reach WEEK mode on /calendar — the Тиждень/Місяць segment was not clickable, so the mode this claim exists for was never measured.' };
        await ctx.waitFor('false', 1500);
        if (!await ctx.exists('.fcal-week'))
          return { verdict: 'INCONCLUSIVE', evidence: 'WEEK mode did not render (.fcal-week absent) after clicking the segment — nothing to measure.' };
      }

      const probe = `(() => {
        // The app's own scroller, then the document's. Either dragging sideways is the defect.
        const scrollers = [document.querySelector('main.flow-content'), document.scrollingElement]
          .filter(Boolean)
          .map(el => ({
            sel: el.tagName.toLowerCase() + (typeof el.className === 'string' && el.className ? '.' + el.className.trim().split(/\\s+/)[0] : ''),
            scrollW: el.scrollWidth, clientW: el.clientWidth, over: el.scrollWidth - el.clientWidth,
          }));
        const vw = document.documentElement.clientWidth;
        // On failure, NAME the node — this bug was only diagnosable because the offender was identified
        // rather than inferred from the page total.
        const sticking = [];
        for (const el of document.body.querySelectorAll('*')) {
          const r = el.getBoundingClientRect();
          if (r.width === 0 && r.height === 0) continue;
          if (Math.round(r.right) <= vw + 1) continue;
          sticking.push(el.tagName.toLowerCase() + (typeof el.className === 'string' && el.className ? '.' + el.className.trim().split(/\\s+/).slice(0, 2).join('.') : '')
            + ' right=' + Math.round(r.right) + ' w=' + Math.round(r.width));
        }
        return JSON.stringify({ vw, scrollers, sticking: sticking.slice(0, 8), stickingCount: sticking.length });
      })()`;

      const r = JSON.parse(await ctx.evaluate(probe));

      // The control, in the SAME run and in BOTH directions: plant a node wider than the viewport and
      // confirm the probe reports the overflow, then remove it and confirm the reading returns. Without
      // this, "no overflow" is equally satisfied by a probe that measured nothing — and this claim's whole
      // subject is a measurement that only exists at layout time.
      const control = JSON.parse(await ctx.evaluate(`(() => {
        const host = document.querySelector('main.flow-content') || document.body;
        const bait = document.createElement('div');
        bait.id = 'h-overflow-control';
        bait.setAttribute('style', 'width: 3000px; height: 4px;');
        host.appendChild(bait);
        const seen = host.scrollWidth > host.clientWidth + 1;
        bait.remove();
        const gone = host.scrollWidth <= host.clientWidth + 1;
        return JSON.stringify({ seen, gone });
      })()`));

      if (!control.seen)
        return { verdict: 'INCONCLUSIVE', evidence: `The probe's own control did not register a planted 3000px node on ${ctx.route} — the measurement is not trustworthy, so neither is a clean result.` };

      const offenders = r.scrollers.filter(s => s.over > 1);
      if (offenders.length > 0)
        return {
          verdict: 'FAIL',
          evidence: `${ctx.route} scrolls horizontally at ${r.vw}px (#3589): `
            + offenders.map(s => `${s.sel} scrollWidth ${s.scrollW} vs clientWidth ${s.clientW} (+${s.over})`).join('; ')
            + (r.stickingCount ? `. ${r.stickingCount} nodes stick out past the viewport, first: ${r.sticking.join(' | ')}` : '. No node sticks out past the viewport, so the width comes from an inner scroller rather than an escaping child.'),
        };

      // A control that could not be UNDONE means the reading below is about a page this claim mutated.
      if (!control.gone)
        return { verdict: 'INCONCLUSIVE', evidence: `The control node could not be removed cleanly on ${ctx.route}, so the clean reading is about a mutated page.` };

      return { verdict: 'PASS', evidence: `${ctx.route} does not scroll horizontally at ${r.vw}px (${r.scrollers.map(s => `${s.sel} ${s.scrollW}/${s.clientW}`).join(', ')}); the planted 3000px control was correctly detected and removed.` };
    },
  },
];
