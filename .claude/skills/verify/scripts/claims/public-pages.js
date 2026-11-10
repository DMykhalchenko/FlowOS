// SPDX-License-Identifier: Apache-2.0
// Claims — the public pages: identity, a way home, the locale switcher. Split out of claims.js (#10046); the runner and the claim shapes are documented there.

module.exports = [
  // Regression claim for #3590 — the WORST instance of a status ink under AA, which is why it gets its own
  // claim rather than relying on the page sweep: a validation message appears exactly when someone is
  // already stuck, and it was painted in --rose (4.33:1 light, 3.23:1 DARK) on a faint red wash.
  //
  // Two halves, because either alone is satisfiable by a dead page. The message must BE THERE — the route
  // renders it from the `error` query parameter, so absence means the fixture broke, not that contrast is
  // fine — and it must clear AA against the backdrop it really composites onto, which is not plain paper:
  // .auth-error sits on rgba(180,35,24,.08) over the page. A static token check cannot see that wash;
  // this reads the computed backdrop off the element.
  // #3600 — the locale switcher moved from Home's own nav into a LandingLayout corner tray, so ONE
  // control now serves every public page. That makes it a shared single point of failure: the tray is
  // `position: fixed`, and a fixed overlay is only as reachable as the page chrome it competes with.
  //
  // Both halves of this were live on the first push, and neither is visible to the tests that guard it.
  // A bUnit test asserting the layout renders the switcher passed throughout — bUnit has no layout
  // engine, so "in the DOM" is the most it can ever say. And a screenshot showed a homepage that looked
  // entirely normal: the switcher was simply absent from the picture, which reads as a design choice.
  //   1. Painted under: `.lp-nav` is sticky at z-index 10 and, living inside @Body, paints later in the
  //      same stacking order — at an equal index the header wins and the tray is untappable on `/`.
  //   2. Parked over: raise it and it lands on top of the nav's own CTA at narrow widths.
  // The verdict must therefore be a HIT-TEST plus a collision check, not the presence of an element.
  // #3612 — a visitor arriving on /p/{slug} or /practitioners from search saw a bare page: no product
  // identity, no way back to /. Only `/` had a header, because it had authored one for itself. The
  // static guard (PublicChromeOwnershipGuardTests) stops a page re-authoring one; this is the other
  // half — that the shared bar actually renders and its brand link actually goes home, on the routes
  // a stranger really lands on. A layout regression (a page moved off LandingLayout, a conditional
  // that hides the bar for anonymous visitors) is invisible to both the source scan and to bUnit.
  {
    id: 'public-pages-have-identity-and-a-way-home',
    kind: 'page',
    description: 'Every public page renders the shared banner with a working way back to / (#3612)',
    routes: ['/', '/privacy', '/practitioners', '/bring-flowos'],
    account: 'public',
    type: 'multi-route',
    viewports: ['mobile', 'desktop'],
    async run(ctx) {
      const r = JSON.parse(await ctx.evaluate(`(() => {
        const bar = document.querySelector('header.lp-nav');
        if (!bar) return JSON.stringify({ ok: false, why: 'no header.lp-nav on this page' });
        const brand = bar.querySelector('a.lp-brand');
        if (!brand) return JSON.stringify({ ok: false, why: 'the banner carries no brand link' });

        // A link is not a way home if it is invisible or unreachable — this page's whole complaint
        // was a visitor with nowhere to go, and display:none satisfies "the element exists".
        const b = brand.getBoundingClientRect();
        if (!b.width || !b.height) return JSON.stringify({ ok: false, why: 'the brand link has a zero-sized box' });
        const hit = document.elementFromPoint(b.left + b.width / 2, b.top + b.height / 2);
        if (!(hit === brand || brand.contains(hit))) return JSON.stringify({ ok: false, why: 'the brand link is covered at its own centre' });

        const href = brand.getAttribute('href');
        if (href !== '/') return JSON.stringify({ ok: false, why: 'the brand link points at ' + href + ', not /' });
        if (!brand.querySelector('svg')) return JSON.stringify({ ok: false, why: 'the brand link renders no wordmark' });

        // Exactly ONE identity above the content, and this half is not hypothetical: moving the
        // banner into the layout (#3612) left /bring-flowos rendering its own cf-brand link from
        // the days when no public page had chrome, so the route served two wordmarks. The static
        // guard could not see it — it matches the banner's own classes, and a page-authored brand
        // link wears whatever class the page chose. The footer is excluded because a wordmark down
        // there is legitimate page content (Home has one), not a competing identity.
        // NB: NO BACKTICKS in this comment — it lives inside a JS template literal, and a stray
        // backtick closes the string, turning the rest of the probe into code (cost a full run).
        const marks = [...document.querySelectorAll('a[href="/"]')]
          .filter(a => a.querySelector('svg') && !a.closest('footer'));
        if (marks.length !== 1)
          return JSON.stringify({ ok: false, why: marks.length + ' brand marks link home above the footer; the banner should be the only one' });

        return JSON.stringify({ ok: true, label: brand.getAttribute('aria-label') });
      })()`));

      if (!r.ok)
        return { verdict: 'FAIL', evidence: `This public page gives a visitor no way home: ${r.why}. #3612 — a stranger arriving here from search has neither product identity nor navigation.` };

      // Control, in the same run: the checks above are all satisfiable by a probe that is looking at
      // the wrong thing, so make the page prove the assertion can fail. Hide the bar, require the
      // reading to flip, restore it, require it to come back.
      const control = JSON.parse(await ctx.evaluate(`(() => {
        const bar = document.querySelector('header.lp-nav');
        const prev = bar.style.display;
        bar.style.display = 'none';
        const gone = !document.querySelector('header.lp-nav a.lp-brand').getBoundingClientRect().width;
        bar.style.display = prev;
        const back = !!document.querySelector('header.lp-nav a.lp-brand').getBoundingClientRect().width;
        return JSON.stringify({ gone, back });
      })()`));
      if (!control.gone || !control.back)
        return { verdict: 'INCONCLUSIVE', evidence: `The probe could not be shown to respond: hiding the banner ${control.gone ? 'was' : 'was NOT'} detected and restoring it ${control.back ? 'brought the reading back' : 'did NOT'}. A pass from an instrument that cannot answer "no" means nothing.` };

      return { verdict: 'PASS', evidence: `The shared banner renders with a wordmark link to / (aria-label: ${r.label}), reachable at its own centre.` };
    },
  },

  {
    id: 'locale-switcher-reachable-on-every-public-page',
    kind: 'page',
    description: 'LandingLayout\'s locale switcher is tappable and clear of other chrome on every public page (#3600/#3612)',
    routes: ['/', '/privacy', '/practitioners'],
    account: 'public',
    type: 'multi-route',
    viewports: ['mobile', 'desktop'],
    async run(ctx) {
      if (!await ctx.exists('.lp-root button.flow-lang-cycle'))
        return { verdict: 'FAIL', evidence: 'No locale switcher in the DOM on this public page — LandingLayout is supposed to render one, in its banner, for every page it wraps (#3600/#3612).' };

      const probe = `(() => {
        const btn = document.querySelector('.lp-root button.flow-lang-cycle');
        const b = btn.getBoundingClientRect();
        if (!b.width || !b.height) return JSON.stringify({ ok: false, why: 'the switcher has a zero-sized box' });

        const hit = document.elementFromPoint(b.left + b.width / 2, b.top + b.height / 2);
        const desc = el => el ? el.tagName.toLowerCase() + (typeof el.className === 'string' && el.className ? '.' + el.className.trim().split(/\\s+/).slice(0, 2).join('.') : '') : 'nothing';
        if (!(hit === btn || btn.contains(hit)))
          return JSON.stringify({ ok: false, why: 'painted under ' + desc(hit) + ' — a tap at the switcher reaches that instead' });

        // The mirror failure: on top, but sitting over a control it now hides.
        const over = [...document.querySelectorAll('header a, header button, nav a, nav button')].filter(el => {
          // Since #3612 the switcher sits INSIDE the banner, so it overlaps itself and its own form.
          // Excluding by relationship rather than by selector keeps this true wherever it moves next.
          if (el === btn || el.contains(btn) || btn.contains(el)) return false;
          const q = el.getBoundingClientRect();
          return q.width && q.height && q.left < b.right && q.right > b.left && q.top < b.bottom && q.bottom > b.top;
        }).map(el => (el.innerText || el.getAttribute('aria-label') || el.tagName).trim().slice(0, 30));
        if (over.length) return JSON.stringify({ ok: false, why: 'parked over page chrome: ' + over.join(' | ') });

        return JSON.stringify({ ok: true, at: desc(hit) });
      })()`;

      const r = JSON.parse(await ctx.evaluate(probe));

      // The control, in the same run: an "it is on top" verdict passes just as happily when the hit-test
      // is measuring nothing at all. Cover the switcher deliberately and require the probe to NOTICE —
      // an instrument that cannot return a failure is not evidence of a success (AGENTS.md → Evidence).
      //
      // It asserts the reading CHANGES and comes back, never that the switcher is topmost: the first
      // version demanded exactly that, and so went INCONCLUSIVE on the very defect this claim exists to
      // catch — where the baseline hit is the nav, not the button. Caught by re-running the claim against
      // a build with the z-index reverted; an INCONCLUSIVE does not fail a run, so the guard would have
      // sat there green-adjacent and silent. A control must be independent of the verdict it guards.
      const control = JSON.parse(await ctx.evaluate(`(() => {
        const btn = document.querySelector('.lp-root button.flow-lang-cycle');
        const b = btn.getBoundingClientRect();
        const at = () => document.elementFromPoint(b.left + b.width / 2, b.top + b.height / 2);
        const before = at();
        const lid = document.createElement('div');
        lid.setAttribute('style', 'position:fixed;z-index:2147483647;left:' + b.left + 'px;top:' + b.top + 'px;width:' + b.width + 'px;height:' + b.height + 'px;');
        document.body.appendChild(lid);
        const blocked = at() === lid;
        lid.remove();
        return JSON.stringify({ blocked, restored: at() === before });
      })()`));
      if (!control.blocked || !control.restored)
        return { verdict: 'INCONCLUSIVE', evidence: `The hit-test could not be shown to respond: covering the switcher ${control.blocked ? 'was' : 'was NOT'} detected, and uncovering it ${control.restored ? 'restored the previous reading' : 'did NOT restore the previous reading'}. A verdict from an instrument that cannot answer "no" would mean nothing, so none is given.` };

      return r.ok
        ? { verdict: 'PASS', evidence: `The locale switcher is the topmost element at its own centre (${r.at}) and overlaps no page chrome.` }
        : { verdict: 'FAIL', evidence: `The locale switcher cannot be used on this page: ${r.why}. Since #3600 this is the ONLY locale control on the public surface, so this page has no way to switch language.` };
    },
  },
];
