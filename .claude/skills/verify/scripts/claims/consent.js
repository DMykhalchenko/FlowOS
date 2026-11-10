// SPDX-License-Identifier: Apache-2.0
// Claims — the consent line and the cookie banner: readable policy, never capturing a dock, a version bump re-asks. Split out of claims.js (#10046); the runner and the claim shapes are documented there.

// #2717 — the walk to a bookable event, structural at every hop. A fresh student's DEFAULT feed group
// (Favorites) is EMPTY, so any claim entering through it observes nothing and reports INCONCLUSIVE
// forever. Discover is the group that has rows.
// flowos-ops#1118. A `reaches()` probe reports two different things through one `ok: false`: the
// control was hit-tested and something else was on top of it (a real finding), or the control was
// never there to hit-test (nothing measured). Six surfaces across three consent claims branched
// straight from `!ok` to FAIL, and exactly one of them — the consent key in
// `consent-banner-does-not-capture-the-save-dock` — checked `why` first.
//
// So a run where the save dock simply never rendered returned:
//
//   FAIL · "the consent notice is capturing the primary action of every create form" ·
//          dock rect undefined, dock/banner overlap null% of the save key
//
// A confident mechanism, named in a sentence, from a run that measured no overlap at all. `undefined`
// and `null` are right there in its own evidence.
//
// This is the harness committing, about its own precondition, the error it exists to catch in the
// product: SKILL.md → *an absence assertion needs its positive half in the SAME run*. "The click did
// not land on the dock" passes for every reason it could fail to land, including the dock not
// existing. And it is load-bearing rather than cosmetic — FAIL is what the runner exits non-zero on,
// so this is the difference between a gate that blocks and a gate that reports.
//
// One helper, checked before any FAIL branch, so the guard cannot survive in one claim and go missing
// from its five siblings again.
function unmeasured(surfaces) {
  for (const [label, s] of Object.entries(surfaces)) {
    for (const probe of Array.isArray(s) ? s : [s]) {
      if (!probe || probe.ok || !probe.why) continue;
      // `missing` — no element. `zero-rect` — an element with no area, which cannot be hit-tested
      // either: elementFromPoint at the centre of a 0x0 box says nothing about occlusion.
      if (probe.why === 'missing' || probe.why === 'zero-rect')
        return { label, why: probe.why, name: probe.label };
    }
  }
  return null;
}

// The verdict for that case, phrased so the reader learns what was NOT measured rather than being
// told a mechanism. Deliberately never mentions occlusion, the consent notice, or a defect number:
// this run has no evidence about any of them.
function unmeasuredVerdict(gap, route) {
  const where = route ? `on ${route}` : 'on this route/state';
  const which = gap.name ? `${gap.label} ("${gap.name}")` : gap.label;
  return {
    verdict: 'INCONCLUSIVE',
    evidence: gap.why === 'missing'
      ? `The ${which} surface was not present ${where}, so occlusion could not be measured. This is a precondition failure, not a finding about the consent notice.`
      : `The ${which} surface was present ${where} but had a zero rect, so a hit test at its centre measures nothing. Precondition failure, not a finding.`,
  };
}

module.exports = [
  // #3595's claim ('discipline-chip-label-clears-aa-on-its-own-plane') is RETIRED, not re-pointed —
  // #4347. It asserted AA text-contrast for a chip LABEL sitting on its own element-toned plane. That
  // surface no longer exists: FlowOS#4118 (owner ruling 2026-08-15, "Discipline rows ARE checkbox
  // rows") moved the per-element colour onto a small 8px decorative dot and put the label
  // (`.dms-name`) on the row's plain, non-themed background — DisciplineMultiSelect.razor.css says
  // so explicitly ("§2's 'discipline identity token' — decorative only, so #3595's AA-contrast
  // -ink-twin rule (written for label TEXT) doesn't apply; the base tone alone clears the 3:1
  // non-text-contrast threshold"). A claim asserting AA-on-its-own-plane for a label that is no
  // longer on any element-toned plane would be permanently INCONCLUSIVE (or, worse, quietly start
  // measuring the row's ordinary background instead of the thing it was written to catch) — the
  // exact "reassuring and heard by no one" failure AGENTS.md → Evidence warns about. The regression
  // this claim protected against (hardcoded per-element hex, invisible to a single-theme check) is
  // covered on the new element by 'discipline-dot-color-changes-with-theme' above; there is no
  // remaining LABEL-on-themed-plane surface for a sibling AA claim to re-point at. Do not re-add one
  // unless a future change puts label text back on an element-toned background.
  // #3540 — the auth screen asserted "you accept the Terms and Privacy Policy" while NEITHER document
  // existed anywhere in the product and the sentence was not even a link. Consent collected against
  // something unreadable.
  //
  // The claim deliberately CLICKS THROUGH rather than checking the href. An href is a key that exists;
  // only following it shows a key that works — and the failure this guards against is precisely a link
  // that points at a document nobody published, which renders the "not available yet" state and looks
  // fine in a screenshot of the auth screen.
  {
    id: 'consent-line-reaches-a-readable-policy',
    kind: 'page',
    description: 'The registration consent line links to a Privacy Policy that actually renders',
    route: '/account/sign-in?mode=register',
    account: 'public',
    type: 'single',
    viewports: ['mobile'],
    async run(ctx) {
      const links = Number(await ctx.evaluate(`document.querySelectorAll('.auth-foot a').length`));
      if (!Number.isFinite(links))
        return { verdict: 'INCONCLUSIVE', evidence: 'The auth screen never rendered, so the consent line could not be read.' };
      if (links < 2)
        return { verdict: 'FAIL', evidence: `The consent line carries ${links} link(s); it must link to BOTH the Terms and the Privacy Policy (#3540).` };

      if (!await ctx.click('.auth-foot a[href="/privacy"]', 0))
        return { verdict: 'INCONCLUSIVE', evidence: 'The Privacy Policy link could not be brought into view to click.' };

      // The positive half: a published document renders a title AND body sections. Landing on the
      // "not available yet" state would satisfy "the route exists" while failing the actual claim.
      if (!await ctx.waitFor(`!!document.querySelector('.legal-title')`, 6000))
        return { verdict: 'FAIL', evidence: 'Following the consent link did not reach a rendered legal document (no .legal-title) — the route resolves but no policy is published.' };

      const sections = Number(await ctx.evaluate(`document.querySelectorAll('.legal-body h2').length`));
      const version = await ctx.evaluate(`(document.querySelector('.legal-version')||{}).textContent || ''`);
      if (!(sections > 0))
        return { verdict: 'FAIL', evidence: 'The policy page rendered a title but no body sections — the document is empty.' };
      if (!String(version).trim())
        return { verdict: 'FAIL', evidence: 'The policy rendered without a version. Consent is recorded against a version, so a document without one cannot be what a consent record points at.' };

      return { verdict: 'PASS', evidence: `Consent line links out; /privacy renders "${String(version).trim()}" with ${sections} sections.` };
    },
  },
  // #3552 — the SAME defect as #3540, one surface over: the cookie banner asserted "we use cookies…
  // for analytics" and linked to nothing. #3540 shipped /privacy, so the document existed and only the
  // banner was not pointing at it.
  //
  // Both surfaces are clicked through SEPARATELY. The manager is also reached by re-entry
  // (flowosConsent.open() from the footer / settings row) with the collapsed notice never rendered, so
  // one link shared between them would leave the returning visitor with none — and a single
  // `a[href="/privacy"]` check passes in exactly that broken case.
  {
    id: 'cookie-banner-reaches-a-readable-policy',
    kind: 'component',
    description: 'Both the collapsed cookie notice and the category manager link a Privacy Policy that renders',
    route: '/',
    account: 'public',
    type: 'single',
    viewports: ['mobile'],
    async run(ctx) {
      return ctx.withConsentBanner(async () => {
      // The banner only shows to a visitor with NO stored decision, and this browser profile is reused
      // across runs — so a previous run's «Прийняти всі» would hide it and the claim would be asserting
      // about a surface that is not on screen. withConsentBanner() above also lifts the harness's own
      // per-document consent seed (#3384), which would otherwise re-write the decision on this reload.
      const reset = `(() => {
        try { localStorage.removeItem('flowos-consent'); } catch (e) {}
        document.cookie = 'flowos-consent=; Max-Age=0; path=/';
        location.replace('/');
        return true;
      })()`;

      await ctx.evaluate(reset);
      // The positive control for the whole claim: the notice must actually be on screen. Without it,
      // every "the link is missing" verdict below would also be produced by a banner that never showed.
      if (!await ctx.waitFor(`(() => { const n = document.querySelector('[data-cc-notice]'); return !!n && !n.hidden; })()`, 8000))
        return { verdict: 'INCONCLUSIVE', evidence: `The collapsed consent notice never appeared, so neither link could be exercised. Check that consent.js loaded and no decision is stored. State: ${await ctx.evaluate(`JSON.stringify({href:location.href,api:typeof window.flowosConsent,stored:(()=>{try{return localStorage.getItem('flowos-consent')}catch(e){return 'ERR'}})(),root:!!document.querySelector('[data-cookie-consent]'),rootHidden:(document.querySelector('[data-cookie-consent]')||{}).hidden})`)}` };

      if (!await ctx.click('[data-cc-notice] a[href="/privacy"]', 0))
        return { verdict: 'FAIL', evidence: 'The collapsed notice renders no clickable Privacy Policy link — consent is being asked for terms the visitor cannot read (#3552).' };
      if (!await ctx.waitFor(`!!document.querySelector('.legal-title')`, 6000))
        return { verdict: 'FAIL', evidence: 'The notice link did not reach a rendered legal document (no .legal-title) — the href exists but leads nowhere readable.' };

      // Second surface, from scratch: re-entry is the path a visitor changing their mind takes.
      await ctx.evaluate(reset);
      if (!await ctx.waitFor(`(() => { const n = document.querySelector('[data-cc-notice]'); return !!n && !n.hidden; })()`, 8000))
        return { verdict: 'INCONCLUSIVE', evidence: 'The notice did not re-appear after returning to the landing page, so the manager could not be opened.' };
      if (!await ctx.click('[data-cc-manage]', 0))
        return { verdict: 'INCONCLUSIVE', evidence: 'The «Керувати» key could not be clicked, so the category manager was never opened.' };
      if (!await ctx.waitFor(`(() => { const m = document.querySelector('[data-cc-manager]'); return !!m && !m.hidden; })()`, 4000))
        return { verdict: 'INCONCLUSIVE', evidence: 'The category manager did not open after «Керувати».' };

      if (!await ctx.click('[data-cc-manager] a[href="/privacy"]', 0))
        return { verdict: 'FAIL', evidence: 'The category manager renders no Privacy Policy link — the re-entry path (footer / Приватність settings row) never shows the collapsed notice, so a returning visitor reaches no document at all (#3552).' };
      if (!await ctx.waitFor(`!!document.querySelector('.legal-title')`, 6000))
        return { verdict: 'FAIL', evidence: 'The manager link did not reach a rendered legal document (no .legal-title).' };

      const version = String(await ctx.evaluate(`(document.querySelector('.legal-version')||{}).textContent || ''`)).trim();
      return { verdict: 'PASS', evidence: `Both the collapsed notice and the category manager click through to a rendered /privacy ("${version}").` };
      });
    },
  },
  // #3623 — "non-blocking" is a HIT-TEST claim, not a z-order one. The notice was laid straight over
  // the dock: the overlap equalled the dock's button area exactly on all 10 create-route × viewport
  // combinations, so Save was not merely hidden but UNCLICKABLE — a host aiming for it pressed a
  // CONSENT key and silently recorded a privacy choice they never made.
  //
  // Both surfaces are asserted in the same run, and that pairing is the whole point: a "fix" that
  // merely raised the dock above the banner would satisfy a one-sided «Save is reachable» check while
  // burying the consent keys instead — the identical defect facing the other way. Reachability is read
  // with elementFromPoint at each control's own centre, never from rects: a rect comparison cannot
  // tell «behind» from «beside», and the overlap figure below is carried as evidence only.
  //
  // The hit is required to land anywhere inside .dock-wrap, not on .dk-act--save itself, because a
  // form opens with Save DISABLED and .dk-act:disabled carries pointer-events:none — a claim keyed to
  // the button would fail on an untouched form for a reason that has nothing to do with the banner.
  //
  // Every OTHER claim in this file runs with a decided consent seeded precisely because this banner
  // used to eat dock clicks (see withConsentBanner). So this one lifts the seed — and then has to
  // prove the banner is really on screen with a NON-ZERO rect: a dismissed banner stays in the DOM at
  // 0×0 (#3624), so element presence is true for a state that never existed, and the occlusion
  // arithmetic then returns a confident 0 for a measurement that never happened.
  {
    id: 'consent-banner-does-not-capture-the-save-dock',
    kind: 'component',
    description: 'While the consent notice is displayed, both the save dock and the notice keys stay hit-testable',
    route: '/admin/schedule/new',
    account: 'studio',
    type: 'single',
    themes: ['light'],
    async run(ctx) {
      return ctx.withConsentBanner(async () => {
        const reset = `(() => {
          try { localStorage.removeItem('flowos-consent'); } catch (e) {}
          document.cookie = 'flowos-consent=; Max-Age=0; path=/';
          location.replace('/admin/schedule/new');
          return true;
        })()`;
        await ctx.evaluate(reset);

        if (!await ctx.waitFor(`!!document.querySelector('.dk-act--save')`, 12000))
          return { verdict: 'INCONCLUSIVE', evidence: 'The create form never rendered its save dock, so there was nothing for the banner to cover. Check that the studio account still reaches /admin/schedule/new.' };
        if (!await ctx.waitFor(`(() => { const n = document.querySelector('[data-cc-notice]'); return !!n && !n.hidden && n.getBoundingClientRect().height > 0; })()`, 8000))
          return { verdict: 'INCONCLUSIVE', evidence: 'The consent notice never appeared with a non-zero rect, so the collision this claim is about never existed in this run. Both consent carriers must be clear — localStorage AND the cookie mirror (#3624).' };

        const probe = `(() => {
          const rect = el => { const r = el.getBoundingClientRect(); return { x: Math.round(r.left), y: Math.round(r.top), w: Math.round(r.width), h: Math.round(r.height) }; };
          const name = el => el ? (el.tagName + (el.className && el.className.baseVal === undefined ? '.' + String(el.className).trim().split(/\\s+/).join('.') : '')) : null;
          // Reaches: does a click at this control's own centre land anywhere inside the chrome it
          // belongs to? closest(), not identity — the top element is legitimately an inner span, and
          // a disabled key legitimately passes the hit through to its own pill.
          const reaches = (sel, ownerSel) => {
            const el = document.querySelector(sel);
            if (!el) return { ok: false, why: 'missing' };
            const r = el.getBoundingClientRect();
            if (!(r.width > 0 && r.height > 0)) return { ok: false, why: 'zero-rect', rect: rect(el) };
            const top = document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2);
            return { ok: !!top && !!top.closest(ownerSel), rect: rect(el), hit: name(top) };
          };
          const banner = document.querySelector('[data-cookie-consent]');
          const save = document.querySelector('.dk-act--save');
          let overlapPct = null;
          if (banner && save) {
            const a = banner.getBoundingClientRect(), b = save.getBoundingClientRect();
            const w = Math.max(0, Math.min(a.right, b.right) - Math.max(a.left, b.left));
            const h = Math.max(0, Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top));
            overlapPct = (b.width && b.height) ? Math.round((w * h) / (b.width * b.height) * 100) : null;
          }
          return JSON.stringify({
            dock: reaches('.dk-act--save', '.dock-wrap'),
            consent: reaches('[data-cc-accept-all]', '[data-cookie-consent]'),
            overlapPct
          });
        })()`;

        let m;
        try { m = JSON.parse(String(await ctx.evaluate(probe))); }
        catch { return { verdict: 'INCONCLUSIVE', evidence: 'The hit-test probe returned nothing readable, so neither surface was measured.' }; }

        // #1118: both surfaces, not just the consent key. The dock side reached FAIL with
        // `dock rect undefined` in its own evidence.
        const gap = unmeasured({ 'save dock': m.dock, 'consent accept key': m.consent });
        if (gap) return unmeasuredVerdict(gap, '/admin/schedule/new');

        const where = `dock rect ${JSON.stringify(m.dock.rect)}, consent rect ${JSON.stringify(m.consent.rect)}, dock/banner overlap ${m.overlapPct}% of the save key`;
        if (!m.dock.ok)
          return { verdict: 'FAIL', evidence: `A click at the save dock's centre lands on ${m.dock.hit || 'nothing'}, not the dock — the consent notice is capturing the primary action of every create form, so pressing Save records a consent choice instead (#3623). ${where}.` };
        if (!m.consent.ok)
          return { verdict: 'FAIL', evidence: `The dock is reachable but the consent notice is not: a click at «Прийняти всі» lands on ${m.consent.hit || 'nothing'}. The two surfaces must BOTH be operable — burying the banner under the dock is the same defect facing the other way (#3623). ${where}.` };

        return { verdict: 'PASS', evidence: `Both surfaces reachable with the notice displayed — ${where}.` };
      });
    },
  },
  // #3636 — the fix above (#3623) was keyed to `body:has(.dock-wrap)` alone, so the auth screen's
  // `.auth-dock` (a different fixed bottom bar, no `.dock-wrap` in sight — the first-time visitor's
  // FIRST action on the whole site) kept the old 12px floor and the notice covered all three keys on
  // every viewport measured. This claim regression-guards the RULE (any `.flow-bottom-bar`, not this
  // one instance): it is `account: 'public'` on purpose — an unauthenticated visitor with no consent
  // decision is not a corner case here, it is the definition of every first-time visitor.
  {
    id: 'consent-banner-does-not-capture-the-auth-dock',
    kind: 'component',
    description: 'While the consent notice is displayed on the auth screen, sign-in/register/socials stay hit-testable',
    route: '/account/sign-in',
    account: 'public',
    type: 'single',
    themes: ['light'],
    async run(ctx) {
      return ctx.withConsentBanner(async () => {
        const reset = `(() => {
          try { localStorage.removeItem('flowos-consent'); } catch (e) {}
          document.cookie = 'flowos-consent=; Max-Age=0; path=/';
          location.replace('/account/sign-in');
          return true;
        })()`;
        await ctx.evaluate(reset);

        if (!await ctx.waitFor(`!!document.querySelector('.auth-dock .adk-confirm')`, 12000))
          return { verdict: 'INCONCLUSIVE', evidence: 'The auth screen never rendered its dock, so there was nothing for the banner to cover.' };
        if (!await ctx.waitFor(`(() => { const n = document.querySelector('[data-cc-notice]'); return !!n && !n.hidden && n.getBoundingClientRect().height > 0; })()`, 8000))
          return { verdict: 'INCONCLUSIVE', evidence: 'The consent notice never appeared with a non-zero rect, so the collision this claim is about never existed in this run. Both consent carriers must be clear — localStorage AND the cookie mirror (#3624).' };

        const probe = `(() => {
          const rect = el => { const r = el.getBoundingClientRect(); return { x: Math.round(r.left), y: Math.round(r.top), w: Math.round(r.width), h: Math.round(r.height) }; };
          const name = el => el ? (el.tagName + (el.className && el.className.baseVal === undefined ? '.' + String(el.className).trim().split(/\\s+/).join('.') : '')) : null;
          const reaches = (el, ownerSel) => {
            if (!el) return { ok: false, why: 'missing' };
            const r = el.getBoundingClientRect();
            if (!(r.width > 0 && r.height > 0)) return { ok: false, why: 'zero-rect', rect: rect(el) };
            const top = document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2);
            return { ok: !!top && !!top.closest(ownerSel), rect: rect(el), hit: name(top) };
          };
          const keys = [...document.querySelectorAll('.auth-dock .adk')];
          return JSON.stringify({
            keyCount: keys.length,
            keys: keys.map(k => ({ label: k.getAttribute('aria-label') || k.type, ...reaches(k, '.auth-dock') })),
            consent: reaches(document.querySelector('[data-cc-accept-all]'), '[data-cookie-consent]'),
          });
        })()`;

        let m;
        try { m = JSON.parse(String(await ctx.evaluate(probe))); }
        catch { return { verdict: 'INCONCLUSIVE', evidence: 'The hit-test probe returned nothing readable, so neither surface was measured.' }; }

        if (m.keyCount === 0)
          return { verdict: 'INCONCLUSIVE', evidence: 'The auth dock rendered no keys, so reachability could not be read.' };

        // #1118: a key that is present-but-covered and a key that never rendered both arrive here as
        // `ok: false`. Only the first is this claim's subject.
        const gap = unmeasured({ 'auth dock key': m.keys, 'consent accept key': m.consent });
        if (gap) return unmeasuredVerdict(gap, '/account/sign-in');

        const dead = m.keys.filter(k => !k.ok);
        const where = `keys ${JSON.stringify(m.keys)}`;
        if (dead.length > 0)
          return { verdict: 'FAIL', evidence: `${dead.length}/${m.keyCount} auth-dock key(s) unreachable — a click at "${dead[0].label}" lands on ${dead[0].hit || 'nothing'}, not the dock. The consent notice is capturing the first action of every new visitor (#3636). ${where}.` };
        if (!m.consent.ok)
          return { verdict: 'FAIL', evidence: `The auth dock is reachable but the consent notice is not: a click at «Прийняти всі» lands on ${m.consent.hit || 'nothing'}. Both surfaces must be operable — burying the banner under the dock is the same defect facing the other way. ${where}.` };

        return { verdict: 'PASS', evidence: `All ${m.keyCount} auth-dock keys and the consent notice reachable — ${where}.` };
      });
    },
  },
  // #3930 — the third face of the same collision, and the one the two claims above cannot see: they ask
  // whether the notice covers a fixed bottom BAR, and the answer was no while it covered the in-flow
  // content just above one. The auth card is centred in 100dvh and `html, body` are `overflow: hidden`
  // globally, so what the notice covers there is UNREACHABLE, not below the fold — measured 390x844, the
  // EN|UA switcher hit-tested to `.cc-copy` on sign-in, register, forgot-password AND reset-password.
  // The control a visitor who cannot read the page needs first was behind a notice written in a language
  // they may not read.
  //
  // Both directions in one run, as its siblings do: the language keys reachable AND the notice's own keys
  // reachable, because clearing the switcher by burying the banner is the same defect facing the other
  // way. Asserts on the KEYS, never the `.auth-util` row — the row's rectangle overlapped the notice at
  // 1440 while both keys inside it were perfectly clickable, and reserving space against that phantom
  // moved the desktop dock into the notice for real.
  {
    id: 'consent-banner-does-not-capture-the-auth-language-switcher',
    kind: 'component',
    description: 'While the consent notice is displayed, the auth pages’ EN|UA keys stay hit-testable',
    // ALL FOUR form routes, not just the shortest one, and the auth-dock keys alongside the language
    // keys — because both things that actually broke here broke on a route this claim would otherwise
    // never visit: /account/register is the tall variant that overflows the reservation (871px in 844px),
    // and the first draft's over-reservation moved the dock INTO the notice, which only `.adk` sees.
    // A fix's own regressions live where the fix had to think hardest.
    routes: ['/account/forgot-password', '/account/sign-in', '/account/register', '/account/reset-password?token=probe&email=probe%40example.com'],
    account: 'public',
    type: 'multi-route',
    viewports: ['mobile'],
    themes: ['light'],
    async run(ctx) {
      return ctx.withConsentBanner(async () => {
        const route = ctx.route;
        // The marker is what makes the wait below about the RELOADED document. The switcher exists on the
        // page already on screen, so waiting for it alone is satisfied before `location.replace` has done
        // anything — and the notice is then read on the pre-reset document, where the harness's seed still
        // suppresses it. That is a false INCONCLUSIVE about a working banner, and it is order-dependent:
        // this claim passed every filtered run and reported it once, from a full sweep.
        await ctx.evaluate(`(() => {
          try { localStorage.removeItem('flowos-consent'); } catch (e) {}
          document.cookie = 'flowos-consent=; Max-Age=0; path=/';
          window.__ccSwitcherClaimPreReload = true;
          location.replace(${JSON.stringify(route)});
          return true;
        })()`);

        if (!await ctx.waitFor(`!window.__ccSwitcherClaimPreReload && document.querySelectorAll('.auth-util .flow-lang-opt').length > 0`, 15000))
          return { verdict: 'INCONCLUSIVE', evidence: `${route} never came back with a language switcher after the consent carriers were cleared, so there was nothing for the notice to cover.` };
        // Gate on the MECHANISM, not on the notice alone: the notice becomes visible one frame before
        // consent.js publishes --consent-h and the surface reserves it, so a probe admitted by
        // visibility alone can hit-test the pre-reservation layout and report a FAIL that is purely a
        // timing window. A non-zero band means both halves have happened.
        if (!await ctx.waitFor(`(() => {
              const n = document.querySelector('[data-cc-notice]');
              if (!n || n.hidden || !(n.getBoundingClientRect().height > 0)) return false;
              return parseFloat(getComputedStyle(document.documentElement).getPropertyValue('--consent-h')) > 0;
            })()`, 8000))
          return { verdict: 'INCONCLUSIVE', evidence: `On ${route} the consent notice never appeared with a non-zero rect AND a published --consent-h, so the collision this claim is about never existed in this run. Both consent carriers must be clear — localStorage AND the cookie mirror (#3624).` };

        const probe = `(() => {
          const nm = el => el ? (el.tagName + (el.className && el.className.baseVal === undefined ? '.' + String(el.className).trim().split(/\\s+/).join('.') : '')) : null;
          const reaches = (el, ownerSel) => {
            if (!el) return { ok: false, why: 'missing' };
            const r = el.getBoundingClientRect();
            if (!(r.width > 0 && r.height > 0)) return { ok: false, why: 'zero-rect' };
            const top = document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2);
            return { ok: !!top && !!top.closest(ownerSel), y: Math.round(r.top), hit: nm(top) };
          };
          const keys = [...document.querySelectorAll('.auth-util .flow-lang-opt')];
          const dock = [...document.querySelectorAll('.auth-dock .adk')];
          // Read the band off documentElement, where consent.js writes it: reading it off .account-shell
          // throws the whole probe away as "returned nothing readable" on any route that did not render
          // the shell — an INCONCLUSIVE pointing at the instrument instead of at the layout failure.
          return JSON.stringify({
            keyCount: keys.length,
            band: getComputedStyle(document.documentElement).getPropertyValue('--consent-h').trim(),
            keys: keys.map(k => ({ label: k.textContent.trim(), ...reaches(k, '.auth-util') })),
            dock: dock.map(k => ({ label: (k.textContent || '').trim().slice(0, 16) || k.type, ...reaches(k, '.auth-dock') })),
            consent: reaches(document.querySelector('[data-cc-accept-all]'), '[data-cookie-consent]'),
          });
        })()`;

        let m;
        try { m = JSON.parse(String(await ctx.evaluate(probe))); }
        catch { return { verdict: 'INCONCLUSIVE', evidence: `On ${route} the hit-test probe returned nothing readable, so no surface was measured.` }; }

        if (m.keyCount === 0)
          return { verdict: 'INCONCLUSIVE', evidence: `${route} rendered no language keys, so reachability could not be read.` };

        // #1118: same guard, and this claim needs it most — it measures three surface groups across
        // four routes, so a control missing on one route alone would have produced a FAIL naming a
        // notice that never covered anything.
        const gap = unmeasured({ 'language key': m.keys, 'auth dock key': m.dock, 'consent accept key': m.consent });
        if (gap) return unmeasuredVerdict(gap, route);

        const where = `${route}: band=${m.band || '(unset)'} keys ${JSON.stringify(m.keys)} dock ${JSON.stringify(m.dock)}`;
        const dead = m.keys.filter(k => !k.ok);
        if (dead.length > 0)
          return { verdict: 'FAIL', evidence: `${dead.length}/${m.keyCount} language key(s) unreachable — a click at "${dead[0].label}" lands on ${dead[0].hit || 'nothing'}. The notice is covering the one control a visitor who cannot read this page needs first, and this surface cannot scroll out from under it (#3930). ${where}.` };
        const deadDock = m.dock.filter(k => !k.ok);
        if (deadDock.length > 0)
          return { verdict: 'FAIL', evidence: `The language keys are reachable but ${deadDock.length}/${m.dock.length} auth-dock key(s) are not — a click at "${deadDock[0].label}" lands on ${deadDock[0].hit || 'nothing'}. Reserving space for the notice must not push the dock into it (#3930 first draft did exactly that). ${where}.` };
        if (!m.consent.ok)
          return { verdict: 'FAIL', evidence: `Every auth control is reachable but the consent notice is not: a click at «Прийняти всі» lands on ${m.consent.hit || 'nothing'}. Both surfaces must be operable. ${where}.` };

        return { verdict: 'PASS', evidence: `EN|UA keys, ${m.dock.length} dock key(s) and the consent notice all reachable with the notice displayed — ${where}.` };
      });
    },
  },
  // #3630 — the consent state carried a `v` that was WRITTEN on every save and COMPARED by nobody:
  // normalize() stamped the current VERSION onto whatever it read, erasing the difference. So bumping
  // VERSION invalidated nothing, the notice never re-appeared, and the one lever the product has for
  // "the policy changed, ask again" was inert. That is worse than having no lever — an absent mechanism
  // is visible, while this one would have been reached for at the next privacy-policy change and would
  // have silently kept every old consent.
  //
  // The claim asserts BOTH directions in one run, because either alone is satisfied by a broken banner:
  // "an old version re-asks" also passes for a notice that shows unconditionally, and "the current
  // version does not re-ask" also passes for a notice that never shows at all. Only the pair pins it.
  //
  // Third assertion, guarding the harness against itself: the app's live VERSION must equal the
  // CONSENT_SEED_VERSION this runner seeds. They are in different files, and a bump on one side alone
  // silently un-seeds every other claim — the banner returns over the dock and unrelated claims start
  // failing far from the edit that caused it (#3623/#3384). Checked here so the drift is named.
  {
    id: 'consent-version-bump-actually-re-asks',
    kind: 'component',
    description: 'A decision stored under an older policy version re-shows the notice; one under the current version does not',
    route: '/',
    account: 'public',
    type: 'single',
    viewports: ['mobile'],
    themes: ['light'],
    async run(ctx) {
      return ctx.withConsentBanner(async () => {
        // consent.js having run at all is the precondition for every verdict below: without it, both
        // halves would read "no notice" and the claim would report a working mechanism from a page whose
        // script never executed.
        if (!await ctx.waitFor(`!!(window.flowosConsent && window.flowosConsent.get)`, 8000))
          return { verdict: 'INCONCLUSIVE', evidence: 'consent.js never exposed window.flowosConsent, so nothing about versioning could be observed on this page.' };

        const live = Number(await ctx.evaluate(`(window.flowosConsent.get() || {}).v`));
        if (!Number.isFinite(live))
          return { verdict: 'FAIL', evidence: 'The consent state carries no version at all, so a policy change has no way to invalidate a stored decision (#3630).' };
        if (live !== ctx.consentSeedVersion)
          return { verdict: 'FAIL', evidence: `The app is on consent VERSION ${live} but this harness seeds v${ctx.consentSeedVersion} (CONSENT_SEED_VERSION in claims.js). The seed is therefore rejected as stale, the banner returns over the dock, and unrelated dock-clicking claims will fail for a reason nowhere near themselves. Bump both together (#3630).` };

        // Direction 1 — a decision from an older policy version must be re-asked.
        const seed = v => `(() => {
          const s = JSON.stringify({ essential: true, analytics: true, marketing: true, decided: true, v: ${v} });
          try { localStorage.setItem('flowos-consent', s); } catch (e) {}
          document.cookie = 'flowos-consent=' + encodeURIComponent(s) + '; Path=/; Max-Age=15552000; SameSite=Lax';
          location.replace('/');
          return true;
        })()`;
        const noticeShown = `(() => { const n = document.querySelector('[data-cc-notice]'); return !!n && !n.hidden && n.getBoundingClientRect().height > 0; })()`;

        await ctx.evaluate(seed(live - 1));
        if (!await ctx.waitFor(`!!(window.flowosConsent && window.flowosConsent.get)`, 8000))
          return { verdict: 'INCONCLUSIVE', evidence: 'The page did not come back after seeding an old-version decision.' };
        if (!await ctx.waitFor(noticeShown, 6000))
          return { verdict: 'FAIL', evidence: `A decision stored under v${live - 1} did NOT re-show the notice under v${live} — the version field is inert, so a privacy-policy change cannot invalidate a stored consent (#3630).` };

        // Direction 2 — and a current-version decision must be left alone, or the "fix" is just a banner
        // that always shows, which asks for consent already given and reads as a broken product.
        await ctx.evaluate(seed(live));
        if (!await ctx.waitFor(`!!(window.flowosConsent && window.flowosConsent.get)`, 8000))
          return { verdict: 'INCONCLUSIVE', evidence: 'The page did not come back after seeding a current-version decision.' };
        const decided = String(await ctx.evaluate(`String(!!(window.flowosConsent.get() || {}).decided)`)) === 'true';
        const shownAgain = String(await ctx.evaluate(noticeShown)) === 'true';
        if (!decided)
          return { verdict: 'FAIL', evidence: `A decision stored under the CURRENT version v${live} was not read back as decided — the version check is rejecting valid state (#3630).` };
        if (shownAgain)
          return { verdict: 'FAIL', evidence: `The notice re-appeared for a decision stored under the current version v${live}. The notice is showing unconditionally rather than on a version mismatch, which would re-ask every visitor on every visit (#3630).` };

        return { verdict: 'PASS', evidence: `Consent VERSION ${live} (harness seed agrees): a v${live - 1} decision re-shows the notice, a v${live} decision does not.` };
      });
    },
  },
];
