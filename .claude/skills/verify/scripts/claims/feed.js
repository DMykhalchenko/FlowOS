// SPDX-License-Identifier: Apache-2.0
// Claims — the feed: row opens detail, create triggers, record-payment row, the cover input. Split out of claims.js (#10046); the runner and the claim shapes are documented there.

const { openBookableEvent } = require('./_shared');

module.exports = [
  // 'create-menu-types-are-reachable' is RETIRED, not re-pointed — #4347 (`check-drift.js` flagged
  // `.ftb-sheet` as absent anywhere under src/Web). It asserted that pressing the feed toolbar's
  // «Створити» opened a `.ftb-scrim`/`.ftb-sheet` event-type picker (Заняття · Серія занять ·
  // Майстер-клас) that was not buried under the dock — the same nested-sheet stacking-context trap
  // #2494 outlawed elsewhere. #2497 itself is what removed the surface this claim tests:
  // FlowFeedToolbar.razor no longer carries a «Створити» button or ANY sheet at all
  // ("It no longer carries «Створити» — that opened its own scrim+sheet inside the master, the
  // stacking trap §6b now forbids; the law-abiding assist row below is the one create affordance").
  // The one create affordance today is a plain `<AssistRow Href="/admin/schedule/new">` — navigation,
  // not a sheet — so the concern this claim protected (an event-type picker BURIED under the dock) has
  // no remaining subject: a navigation link cannot be buried the way a nested sheet could, by
  // construction. `ctx.evaluate` finding no `.ftb-create` button means `pressed` is always false, so
  // this claim could only ever return INCONCLUSIVE — the same designed-honest-degrade SEED 3 warned
  // about, except here the flow it degraded FOR no longer exists to re-point at.
  {
    id: 'feed-row-opens-event-detail',
    kind: 'page',
    description: 'Tapping a feed row opens the detail it promises',
    // ?group=discover, not the bare feed: a student's DEFAULT group (Favorites) has no rows, so this
    // claim spent its whole life reporting INCONCLUSIVE about an empty list and never once tapped
    // anything (#2717). A claim that cannot reach its subject is not a guard.
    route: '/me/feed?group=discover',
    account: 'student',
    type: 'single',
    viewports: ['mobile'], // interaction claim — one viewport is enough, both themes still run
    async run(ctx) {
      const failed = await openBookableEvent(ctx);
      if (failed.verdict) return failed;
      return { verdict: 'PASS', evidence: 'A Discover row opened the practitioner detail, and a class row inside it opened the event detail.' };
    },
  },
  // #2768 — THE CLAIM THAT ASSERTS A LAW, NOT A LIST.
  //
  // Eleven create triggers across the feed groups had each hand-rolled their own pill (.fd-ct-new,
  // .fd-pay-record, .fd-pay-checkout — three copies of one design under three names) while the canon
  // component for exactly this (AssistRow: "the one action that wears the row", component-canon §6a)
  // already existed and was already used by «Додати подію» one tab over. Nothing was broken. Everything
  // rendered, everything clicked, the whole suite was green — because NO ASSERTION CAN FAIL on "there
  // are two design systems on this screen". The only detector was a human looking at it.
  //
  // So this claim does not check my eleven. It checks the LAW: inside a group's trigger area, a create
  // control that is not an AssistRow must not exist. That catches the TWELFTH pill — the one someone
  // adds next month, for a good reason, without knowing AssistRow is there. A list of fixed offenders
  // guards the past; a law guards the future.
  {
    id: 'feed-create-triggers-are-assist-rows',
    kind: 'component',
    description: 'Every feed group-level create trigger IS the canon AssistRow — no page-local pill (#2768)',
    // The host groups are where the create triggers live. This route is reachable at all only because
    // the demo seed now puts a host IN the Host facet (#2768): with a null ActiveFacetRole the shell
    // falls back to held[0] = Student, and this whole half of the product renders as the student's feed
    // — which is why no automated run had ever laid eyes on it.
    routes: ['/me/feed?group=payments', '/me/feed?group=clients', '/me/feed?group=slots', '/me/feed?group=memberships'],
    account: 'host',
    type: 'multi-route',
    viewports: ['mobile'],
    async run(ctx) {
      const gated = await ctx.exists('.disc-gate');
      if (gated) return { verdict: 'INCONCLUSIVE', evidence: `Redirected to the disciplines gate — ${ctx.route} is unobservable for this account.` };

      // A trigger area with nothing in it proves nothing: say so rather than passing. (The guard-over-an-
      // empty-set trap this file has been bitten by twice.)
      const areas = await ctx.evaluate(`document.querySelectorAll('.fd-ct, .fd-pay').length`);
      if (!areas) return { verdict: 'INCONCLUSIVE', evidence: `No group trigger area (.fd-ct/.fd-pay) on ${ctx.route} — the wrong facet is active, or this group has no create trigger.` };

      // #4347 — was also `.fd-ct > .cm, .fd-pay > .cm` / `!e.closest('.cm')`. `check-drift.js` flagged
      // `.cm` as a token absent from all of src/**: CreateMenu is referenced only in prose (the
      // interaction-idiom precedent FlowAccountMenu/DisciplineMultiSelect cite), never as a rendered
      // `.cm`-classed element anywhere in the current tree — every group trigger converged on AssistRow
      // alone. Dropping the dead branch changed nothing about what this claim catches (`.closest('.cm')`
      // always returned null, so the exclusion it fed was already a no-op); kept only because a selector
      // naming a component that does not exist is exactly the drift #4347 was filed to stop.
      const rows = await ctx.evaluate(`document.querySelectorAll('.fd-ct > .asr, .fd-pay > .asr').length`);
      // Structural, not by class name: ANY link/button sitting directly in the trigger area that is not
      // an AssistRow (.asr) is a second design. Naming the offending classes here would only guard the
      // three names we happen to have seen.
      const rogue = await ctx.evaluate(`JSON.stringify([...document.querySelectorAll('.fd-ct > a, .fd-ct > button, .fd-pay > a, .fd-pay > button')].filter(e => !e.closest('.asr')).map(e => e.tagName.toLowerCase() + '.' + String(e.className)))`);
      const offenders = JSON.parse(rogue || '[]');

      if (offenders.length)
        return { verdict: 'FAIL', evidence: `${ctx.route}: ${offenders.length} create control(s) in the trigger area are not AssistRow — a second «add» design has reappeared: ${offenders.join(', ')}` };
      if (!rows)
        return { verdict: 'INCONCLUSIVE', evidence: `${ctx.route}: trigger area present but holds no AssistRow and no rogue control — nothing to judge.` };
      return { verdict: 'PASS', evidence: `${ctx.route}: all ${rows} group trigger(s) are AssistRow; no page-local pill.` };
    },
  },
  {
    // The half a screenshot cannot prove. Three of the eleven triggers were <button @onclick> and became
    // <AssistRow OnClick> — the row now renders through a different component, and a row that LOOKS right
    // while its handler no longer fires is precisely the failure this repo keeps re-learning: a
    // screenshot shows a key that EXISTS, never a key that WORKS.
    id: 'feed-record-payment-row-opens-its-sheet',
    kind: 'component',
    description: 'The «Record payment» AssistRow still opens the record sheet after the pill→row swap (#2768)',
    route: '/me/feed?group=payments',
    account: 'host',
    type: 'single',
    viewports: ['mobile'],
    async run(ctx) {
      if (await ctx.exists('.disc-gate'))
        return { verdict: 'INCONCLUSIVE', evidence: 'Disciplines gate — the payments group is unobservable for this account.' };
      if (!await ctx.waitFor(`document.querySelectorAll('.fd-pay > .asr').length > 0`, 8000))
        return { verdict: 'INCONCLUSIVE', evidence: 'No AssistRow trigger in the payments group — wrong facet, or the trigger is gone entirely.' };
      // nth=0 is «Записати» (the sheet); nth=1 is «Новий чек» (a plain link out). Positional, because
      // the titles are localized and this harness has been burned by text selectors before.
      if (!await ctx.click('.fd-pay > .asr', 0))
        return { verdict: 'INCONCLUSIVE', evidence: 'The record trigger could not be scrolled into view to click.' };

      // #2964 moved this form off its bespoke `.pay-sheet[role="dialog"]` chrome into the detail-sheet
      // family, and this claim was not updated with it — so it spent that release reporting FAIL at a
      // feature that works, which is the most expensive kind of red: it teaches you to ignore the runner.
      // Assert the sheet's own root plus the pane that now carries it (#2975 found this).
      if (!await ctx.waitFor(`!!document.querySelector('.rps-shell') && !!document.querySelector('.fmd-detail-open')`, 4000))
        return { verdict: 'FAIL', evidence: 'The row was clicked and NO record sheet opened in the detail pane — the trigger renders but does nothing.' };

      const hit = await ctx.reachable('.rps-shell');
      return hit.hit
        ? { verdict: 'PASS', evidence: 'The «Record payment» row opened the record sheet, and the sheet is hit-testable (not buried).' }
        : { verdict: 'FAIL', evidence: `The sheet opened but is BURIED — elementFromPoint at its centre hits "${hit.topMost}".` };
    },
  },
  // #2764 — CSS PRESENT is not CSS APPLIED. The cover-image <input type="file"> is meant to be visually
  // hidden behind the styled «Додати зображення» trigger. The #2757 hiding rule was correct CSS but
  // scoped to CreateSlotPage — and InputFile renders its <input> from its OWN component, so the input
  // never carried the page's b-* attribute and the rule never matched (fixed with ::deep in #2764). A
  // screenshot review "confirmed the fix" once already while the raw control was still on screen; only a
  // computed-style assertion catches this class (#2459). So: the input must be OFFSCREEN/invisible, not
  // merely present. Reachable via route-facet reconciliation (/admin/* → Host), no seeded facet needed.
  {
    id: 'cover-file-input-is-visually-hidden',
    kind: 'component',
    description: 'The create-slot cover-image file input is visually hidden, not doubled raw beneath the trigger (#2764)',
    route: '/admin/schedule/new?type=series',
    account: 'host',
    type: 'single',
    viewports: ['desktop'],
    async run(ctx) {
      if (await ctx.exists('.disc-gate'))
        return { verdict: 'INCONCLUSIVE', evidence: 'Disciplines gate — the create-slot form is unobservable for this account.' };
      if (!await ctx.waitFor(`!!document.querySelector('.cs-cover-input')`, 6000))
        return { verdict: 'INCONCLUSIVE', evidence: 'No .cs-cover-input on the page — form did not render or the control was removed.' };

      const hidden = await ctx.evaluate(`(() => {
        const el = document.querySelector('.cs-cover-input');
        const cs = getComputedStyle(el);
        const r = el.getBoundingClientRect();
        // Hidden by the visually-hidden idiom (opacity:0 + 1px clip) OR display:none — any is fine.
        const invisible = cs.opacity === '0' || cs.display === 'none' || cs.visibility === 'hidden'
          || (r.width <= 1 && r.height <= 1);
        return JSON.stringify({ invisible, opacity: cs.opacity, position: cs.position, w: Math.round(r.width), h: Math.round(r.height) });
      })()`);
      const s = JSON.parse(hidden);
      return s.invisible
        ? { verdict: 'PASS', evidence: `Cover-image input is visually hidden (opacity=${s.opacity}, ${s.w}×${s.h}px, position=${s.position}).` }
        : { verdict: 'FAIL', evidence: `Cover-image input is VISIBLE — the raw "Choose File" control is doubled beneath the styled trigger (opacity=${s.opacity}, ${s.w}×${s.h}px, position=${s.position}). The scoped rule is not reaching InputFile's element.` };
    },
  },
];
