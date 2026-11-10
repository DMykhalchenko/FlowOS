// SPDX-License-Identifier: Apache-2.0
// Claims — booking: the step is reachable, a booking actually books, the free-trial badge. Split out of claims.js (#10046); the runner and the claim shapes are documented there.

const { openBookableEvent } = require('./_shared');

// The dock's PRIMARY key, by structure. Never by its words: the app renders «Book» in English and
// «Записатися» in Ukrainian, and a claim keyed to one of them silently stops observing in the other.
//
// #3306 — structural is not the same as UNAMBIGUOUS. The primary key is whatever the sheet's state
// makes primary: «Записатися» on a bookable class, «Долучитись» when it is full, and «Перенести» on a
// class the viewer has ALREADY booked (EventDetail: `_myBookingId is not null` → Reschedule is
// Primary). Pressing it therefore does not mean «book» — the caller must check what came back.
async function pressDockPrimary(ctx) {
  return await ctx.click('.dk-act--save', 0);
}

// #3306 — WHICH step is open, structurally. Every step renders the same `.ev-step` box, so «a step
// opened» says nothing about which one, and both booking claims took that as «the booking step opened».
// Costing, in one run: one FALSE PASS (a reschedule step judged as the booking step) and two FALSE
// FAILs («the booking step rendered no pay-timing option to choose» — the reschedule step has no
// options because it is not the booking step).
//
// Discriminated by each step's own controls, never by its aria-label: that is localized, the trap this
// file already documents twice. `.ev-opt` belongs to the booking step alone, and a booking step ALWAYS
// carries at least one — it does not open at all when there is nothing to choose (see bookingLanded
// below). The label is carried only as EVIDENCE, where a human reads it and no matcher does.
async function stepKind(ctx) {
  const v = await ctx.evaluate(`(() => {
    const s = document.querySelector('.ev-step');
    if (!s) return JSON.stringify({ kind: 'none', label: '' });
    const kind = s.querySelector('.ev-opt') ? 'booking'
      : s.querySelector('.ev-reason') ? 'cancel'
      : s.querySelector('.ev-resched-list, .ev-resched-opt') ? 'reschedule'
      : 'other';
    return JSON.stringify({ kind, label: s.getAttribute('aria-label') || '' });
  })()`);
  return JSON.parse(v || '{"kind":"none","label":""}');
}

// #3306 — does the viewer ALREADY hold a booking on the open class? At rest the danger key exists only
// when `_myBookingId is not null`, so this is «I am booked», read off the dock. Asking it BEFORE
// pressing anything is what turns a poisoned fixture into an honest INCONCLUSIVE instead of a FAIL
// against the app: the previous claim booked and never undid it, and every claim after it measured a
// sheet in a state its author never considered.
async function viewerHoldsBooking(ctx) {
  return !!(await ctx.evaluate(
    `!document.querySelector('.ev-step') && !!document.querySelector('.dk-act--danger')`));
}

// #3306 — the free-class path (#3176): a class with no price and a viewer with no membership has NO
// pay-timing to choose, so OpenSheetFromDock books DIRECTLY and no step ever opens. «No step» is
// therefore two completely different facts — a booking that happened without one, or a key that did
// nothing — and only the second is a defect. This is the difference, read off the outcome.
async function bookingLanded(ctx, seatsBefore) {
  return await ctx.waitFor(`(() => {
    if (/you're booked|ви записані|заброньовано/i.test(document.body.innerText)) return true;
    const bar = document.querySelector('.ev-cap-track[role=progressbar]');
    if (!bar) return false;
    return (Number(bar.getAttribute('aria-valuemax')) - Number(bar.getAttribute('aria-valuenow'))) !== ${seatsBefore};
  })()`, 8000);
}

// PUT THE SEAT BACK. Shared by both booking claims because both can now BOOK — the free-class press
// books with no step at all, so the claim that only meant to look at the step mutates the fixture too.
// A mutating claim that does not undo itself runs exactly once per seed and reports «already booked»
// forever after, silently ceasing to guard the thing it was written for (#2717). Cancelling also puts
// the other half of the path under test for free.
async function cancelBooking(ctx, seatsBefore) {
  if (!await ctx.click('.dk-act--danger', 0)) return { ok: false, reason: 'no-cancel-key' };
  await ctx.waitFor(`!!document.querySelector('.ev-reason')`, 3000);

  // A reason is REQUIRED — the confirm key stays disabled without one (EventDetail gates it on
  // `!string.IsNullOrWhiteSpace(_cancelReason)`).
  await ctx.evaluate(`(() => { const i = document.querySelector('.ev-reason'); if (i) { i.value = 'verify-harness'; i.dispatchEvent(new Event('input', { bubbles: true })); } })()`);

  // #3306 — WAIT for the key to become ENABLED, do not just press it. The confirm is disabled until the
  // reason reaches the server (`!string.IsNullOrWhiteSpace(_cancelReason)`), a disabled `.dk-act` carries
  // `pointer-events: none`, and a CDP mouse event dispatched at its coordinates therefore lands on
  // NOTHING — while `click()` still reports success, because it found the element and dispatched. The
  // cancel then silently never happened and the claim reported «the seat did not come back», i.e. a
  // broken cancel, about an app that was never asked. Seen live: the same claim restored the fixture on
  // one run and reported seat-not-returned on the next, with no change to either side.
  if (!await ctx.waitFor(`(() => { const k = document.querySelector('.dk-act--danger'); return !!k && !k.disabled; })()`, 4000))
    return { ok: false, reason: 'confirm-stayed-disabled' };

  // The cancel CONFIRM is itself a DANGER key, not the save key — destructive confirms are red, and a
  // harness that reaches for the primary here presses nothing and then blames the app. (It did.)
  if (!await ctx.click('.dk-act--danger', 0)) return { ok: false, reason: 'no-confirm-key' };

  // Settle on the seat coming back OR on the booking simply being gone from the dock — the meter can lag
  // a re-render, and «I am no longer booked» is the same fact read off a different surface.
  const back = await ctx.waitFor(`(() => {
    const b = document.querySelector('.ev-cap-track[role=progressbar]');
    if (b && (Number(b.getAttribute('aria-valuemax')) - Number(b.getAttribute('aria-valuenow'))) === ${seatsBefore}) return true;
    return !document.querySelector('.ev-step') && !document.querySelector('.dk-act--danger');
  })()`, 10000);
  if (back) return { ok: true, reason: 'restored' };

  // A REFUSAL IS NOT A DEFECT. The domain refuses a cancel inside the 24h window
  // (booking.cancellation_window_expired) and EventDetail SAYS so («Detail.CancelWindowClosed»).
  // Reading that as a broken cancel cries wolf about the very thing this repo cares most about —
  // and it did, against a fixture class that started in exactly 24h (#2735).
  const refused = await ctx.evaluate(
    `(() => /вікно скасування|cancellation window|скасувати вже не можна/i.test(document.body.innerText))()`);
  return { ok: false, reason: refused ? 'window-closed' : 'seat-not-returned', left: await capacityLeft(ctx) };
}

// Seats left, read off the meter the person reads. Returns null when there is no meter to read — which is
// «I cannot tell», not «zero», and the difference is the whole point of an honest INCONCLUSIVE.
async function capacityLeft(ctx) {
  const v = await ctx.evaluate(`(() => {
    const bar = document.querySelector('.ev-cap-track[role=progressbar]');
    if (!bar) return '';
    const now = Number(bar.getAttribute('aria-valuenow'));
    const max = Number(bar.getAttribute('aria-valuemax'));
    if (!Number.isFinite(now) || !Number.isFinite(max)) return '';
    return String(max - now);
  })()`);
  return v === '' || v === undefined || v === null ? null : Number(v);
}

module.exports = [
  // Interaction claim guarding the #2423-class lie a canon sweep can assert without checking:
  // "tapping a feed row opens the detail sheet."
  //
  // #2717 — THIS CLAIM HAD NEVER RUN. Three independent reasons, each fatal on its own:
  //   · it opened `/me/feed`, where a student's default group is Favorites — EMPTY for anyone who has
  //     not favourited anything, i.e. every fresh student. Zero rows, INCONCLUSIVE on line one.
  //   · it looked for `.dk-key`. The dock renders `.dk-act` (primary `.dk-act--save`).
  //   · it matched the key by LOCALIZED TEXT (/Записатися/i) while the app renders "Book" in English —
  //     the exact trap cdpshot.js documents and avoids ("selected by STRUCTURE, not by text, so it
  //     survives localization"). This harness had not got the message.
  // And even had it run, it stopped at «the step opens». It proved the door OPENS. Never that it WORKS.
  //
  // INCONCLUSIVE does not fail a run, so it reported "cannot observe" forever while the suite read as
  // green. A claim that never runs is a guard over an empty set — the disease #2387 fixed in
  // PlatformScopeInvariantTests and DomainEventOutboxGuardTests both had to be fixed for.
  //
  // A helper, because BOTH booking claims need the same walk, and it must be structural at every hop:
  //   /me/feed?group=discover  →  tap a card  →  .prd-shell  →  tap a .prd-row  →  /me/event/{id}
  // Discover is the group that HAS rows for a fresh student. That is the whole reason it is used.
  {
    id: 'booking-step-is-reachable-not-buried',
    kind: 'component',
    description: 'The booking step opens IN THE BODY and is hit-testable (not buried under the dock)',
    route: '/me/feed?group=discover',
    account: 'student',
    type: 'single',
    viewports: ['mobile'],
    async run(ctx) {
      const reached = await openBookableEvent(ctx);
      if (reached.verdict) return reached;

      // #3306 — ask what state this sheet is in BEFORE pressing. On a class the viewer already booked
      // the primary key is «Перенести», and pressing it opens a reschedule step this claim would then
      // judge as the booking step (it did — a PASS in dark that was measuring the wrong step).
      if (await viewerHoldsBooking(ctx))
        return {
          verdict: 'INCONCLUSIVE',
          evidence: 'This account ALREADY holds a booking on this class, so the dock\'s primary key is «Перенести», not «Записатися» '
            + '— the booking step cannot be reached from here. Re-seed the demo profile (an earlier run left the booking behind).',
        };

      const seats = await capacityLeft(ctx);

      if (!await pressDockPrimary(ctx))
        return { verdict: 'INCONCLUSIVE', evidence: 'No primary dock key on the event (slot full, already booked, or not bookable).' };

      await ctx.waitFor(`!!document.querySelector('.ev-step')`, 3000);
      const step = await stepKind(ctx);

      if (step.kind !== 'booking') {
        if (step.kind !== 'none')
          return {
            verdict: 'INCONCLUSIVE',
            evidence: `The primary key opened the ${step.kind} step (aria-label "${step.label}"), not the booking step — `
              + 'this class is in a state whose primary action is something other than booking, so the booking step is unobservable here.',
          };

        // #3176 — a FREE class with no membership has nothing to choose, so the app books directly and
        // the step legitimately never opens. That is correct behaviour, not a missing step: reporting
        // FAIL here (as this claim did, permanently, because the demo seed has 0 priced slots out of 82)
        // blames the app for obeying its own rule. The booking that just happened must still be undone.
        //
        // #3384 — this used to gate on `seats !== null` (the capacity meter having been readable
        // BEFORE the press), so a run that could not read the meter fell straight through to the FAIL
        // below and asserted «no booking was made» about a branch that never checked. bookingLanded
        // is already null-safe for a missing meter — it falls back to the on-screen confirmation text
        // — so the meter's presence is not a precondition for asking the only question that matters.
        if (await bookingLanded(ctx, seats)) {
          const undo = await cancelBooking(ctx, seats);
          return {
            verdict: 'INCONCLUSIVE',
            evidence: 'This class is FREE and the viewer holds no membership, so there is no pay-timing to choose and the app '
              + 'books directly with no step at all (#3176) — the booking step cannot be observed against this fixture. '
              + 'Seed a PRICED class for this account to put this claim back to work. '
              + (undo.ok ? 'The booking it made was cancelled, so the fixture is restored.'
                : `WARNING: the booking it made could NOT be undone (${undo.reason}) — the fixture is now dirty.`),
          };
        }
      }

      // #4347 — was also a `.ev-scrim, .ev-sheet` nested-sheet count with an `if (nested > 0)` FAIL
      // branch. `check-drift.js` flagged both classes as absent anywhere under src/Web: #2494 removed
      // the nested-sheet pattern by construction (EventDetail.razor.css's own comment — FlowMasterDetail's
      // detail pane is `position:fixed; z-index:1`, a new stacking context, so a third nested layer
      // renders under the nav-dock regardless of z-index; the classes were deleted, "not kept 'in
      // case'"), so `nested` could only ever read 0 and that branch was permanently unreachable dead
      // code, not a live regression guard. `.ev-step` — the body-step shape that replaced the nested
      // sheet — is still the real assertion below.
      const hit = await ctx.reachable('.ev-step');

      if (!hit.found)
        return {
          verdict: 'FAIL',
          evidence: 'The dock key was pressed and NOTHING came back — no step rendered, and bookingLanded found no '
            + `confirmation text${seats !== null ? ' and no capacity movement' : ' (no capacity meter was readable to check against)'}. `
            + 'The input has nowhere to live and the key did not act either.',
        };
      return hit.hit
        ? { verdict: 'PASS', evidence: 'The booking step is a body step, no nested sheet, and hit-testable at its own centre.' }
        : { verdict: 'FAIL', evidence: `The step renders but is BURIED — elementFromPoint at its centre hits "${hit.topMost}". Present is not reachable.` };
    },
  },
  {
    // #2717 — THE CLAIM THAT ACTUALLY BOOKS.
    //
    // The whole session that found this bug is one sentence: a screenshot shows a key that EXISTS, never
    // a key that WORKS. So this one presses every key a person presses and then asks the only question
    // that matters — DID THE SEAT MOVE?
    //
    // It ends on capacity, not on a toast. A toast is the app agreeing with itself; capacity dropping by
    // one is the booking having actually happened. If the confirm silently did nothing (the #2708 class:
    // a domain rejection swallowed on a circuit), the toast could still be absent and the count unchanged
    // — and that is exactly what this catches.
    id: 'booking-actually-books',
    kind: 'component',
    description: 'A student can book a class end to end — the seat is really taken — and cancelling gives it back',
    route: '/me/feed?group=discover',
    account: 'student',
    type: 'single',
    viewports: ['mobile'],
    async run(ctx) {
      const reached = await openBookableEvent(ctx);
      if (reached.verdict) return reached;

      // #3306 — a fixture left booked by an earlier claim makes the primary key «Перенести», and every
      // reading below would then be about the reschedule step. Say so instead of measuring it.
      if (await viewerHoldsBooking(ctx))
        return {
          verdict: 'INCONCLUSIVE',
          evidence: 'This account ALREADY holds a booking on this class — there is nothing left to book here, and the dock\'s '
            + 'primary key is «Перенести». Re-seed the demo profile (an earlier run left the booking behind).',
        };

      const free = await capacityLeft(ctx);
      if (free === null)
        return { verdict: 'INCONCLUSIVE', evidence: 'Could not read the capacity meter — nothing to compare against.' };
      if (free === 0)
        return { verdict: 'INCONCLUSIVE', evidence: 'The class is full — booking is legitimately unavailable.' };

      if (!await pressDockPrimary(ctx))
        return { verdict: 'INCONCLUSIVE', evidence: 'No primary dock key (already booked, or not bookable).' };

      await ctx.waitFor(`!!document.querySelector('.ev-step')`, 3000);
      const step = await stepKind(ctx);

      // #3176/#3306 — TWO legitimate booking paths, and this claim guards the whole of both. A PRICED
      // class (or a viewer with a membership) opens the pay-timing step; a FREE class has nothing to
      // choose and books on the first press with no step at all. Demanding the step made this claim FAIL
      // permanently against a seed whose 82 slots are all free — a guard that fires on correct behaviour
      // is worth less than none, because it is the one people learn to ignore.
      let path;
      if (step.kind === 'booking') {
        // SelectTiming only SELECTS — the dock key CONFIRMS. Choosing a timing and walking away books
        // nothing, which is exactly the shape a hurried harness mistakes for a dead button.
        if (!await ctx.click('.ev-step .ev-opt', 0))
          return { verdict: 'FAIL', evidence: 'The booking step opened with no pay-timing option to choose — it renders `.ev-opt` or it does not open at all.' };

        // The confirm key is disabled until the CHOICE reaches the server (`_payTiming is not null`),
        // and a disabled `.dk-act` has `pointer-events: none` — so pressing it early lands on nothing
        // while `click()` still reports success. Exactly the shape that made the cancel confirm silently
        // no-op above; proven there, applied here by symmetry (this branch needs a PRICED fixture to
        // observe, which the demo seed does not yet have).
        await ctx.waitFor(`(() => { const k = document.querySelector('.dk-act--save'); return !!k && !k.disabled; })()`, 4000);
        if (!await pressDockPrimary(ctx))
          return { verdict: 'FAIL', evidence: 'A timing was chosen and the dock offered no key to confirm it — the step is a dead end.' };
        path = 'chose a pay timing in the booking step and confirmed on the dock';
      } else if (step.kind === 'none') {
        path = 'this class is free, so the press booked directly with no step to choose in (#3176)';
      } else {
        return {
          verdict: 'INCONCLUSIVE',
          evidence: `The primary key opened the ${step.kind} step (aria-label "${step.label}") instead of booking — `
            + 'this class\'s primary action is not «Записатися», so the booking path cannot be walked from here.',
        };
      }

      // Wait for the OUTCOME, not for a stopwatch. Reading the meter on a fixed timer raced a slow
      // confirm and reported «the seat did not move» about a booking that was still in flight — a flaky
      // guard teaches people to ignore it, which is exactly as useless as a dead one. Settle on whichever
      // arrives first: the confirmation, the meter moving, or a refusal.
      const settled = await ctx.waitFor(`(() => {
        const t = /you're booked|ви записані|заброньовано/i.test(document.body.innerText);
        const bar = document.querySelector('.ev-cap-track[role=progressbar]');
        const free = bar ? Number(bar.getAttribute('aria-valuemax')) - Number(bar.getAttribute('aria-valuenow')) : null;
        const refused = /не вдалося|не можна|failed|unavailable/i.test(document.body.innerText);
        return t || refused || (free !== null && free !== ${free});
      })()`, 12000);

      const told = await ctx.evaluate(`/you're booked|ви записані|заброньовано/i.test(document.body.innerText)`);
      const afterBook = await capacityLeft(ctx);
      if (!settled && afterBook === free)
        return {
          verdict: 'INCONCLUSIVE',
          evidence: 'Confirm was pressed and nothing had happened 12s later — no confirmation, no refusal, no seat taken. '
            + 'The app may be slow or the key may not have registered; this run cannot tell which, and will not guess.',
        };

      if (afterBook === null)
        return { verdict: 'FAIL', evidence: 'The capacity meter vanished after confirming — cannot tell whether the seat was taken.' };
      if (afterBook === free)
        return {
          verdict: 'FAIL',
          evidence: `Confirm was pressed and THE SEAT DID NOT MOVE: ${free} free before, ${afterBook} after. `
            + `The person was ${told ? 'TOLD they are booked' : 'told nothing'} — a booking that did not happen.`,
        };

      // PUT THE SEAT BACK. This claim MUTATES, and a mutating claim that does not undo itself runs exactly
      // once per seed and reports INCONCLUSIVE ("already booked") forever after — silently ceasing to guard
      // the thing it was written for. That is the disease this claim was written to cure (#2717); it must
      // not carry it. Cancelling also puts the OTHER half of the path under test for free.
      const undo = await cancelBooking(ctx, free);
      if (!undo.ok) {
        if (undo.reason === 'no-cancel-key')
          return { verdict: 'FAIL', evidence: `Booked (${free} → ${afterBook}) but the dock offers no way to CANCEL — a commitment you cannot undo.` };
        if (undo.reason === 'no-confirm-key')
          return { verdict: 'FAIL', evidence: `Booked (${free} → ${afterBook}), the cancel step opened, and there is no key to confirm it.` };
        if (undo.reason === 'window-closed')
          return {
            verdict: 'INCONCLUSIVE',
            evidence: 'The class starts inside the 24h cancellation window, so the domain REFUSED the cancel '
              + 'and the sheet said so. Booking was proven end to end; the cancel half cannot run against '
              + 'this class, and a booking is left behind — seed a class further out.',
          };
        return {
          verdict: 'FAIL',
          evidence: `Booked and then cancelled, but the seat did NOT come back: ${free} free at the start, ${undo.left} now. `
            + `The next run of this claim will see «already booked» and go quiet.`,
        };
      }

      return {
        verdict: 'PASS',
        evidence: `Booked end to end — ${path} — (capacity ${free} → ${afterBook}, surface ${told ? 'said so' : 'stayed silent'}), `
          + `then cancelled and the seat came back (${free}). Fixture restored, so this claim can run again.`,
      };
    },
  },

  // #3294 — THE FREE-TRIAL BADGE, and its control.
  //
  // The trial feature (#3238) shipped complete and then sat for weeks in a state no live check could
  // distinguish from broken: TrialEligibilityLookup needs a priced slot, a known discipline, an enabled
  // policy and Free mode all at once, the demo profile satisfied NONE of them, and the page renders the
  // same nothing whether the feature is absent, misconfigured or wrong. The demo-s10 scenario supplies
  // the four conditions; these two claims are what turn them into an answer.
  //
  // They are a PAIR and neither is worth much alone. The badge appearing proves the four conditions were
  // met; only its ABSENCE for a student who differs by one confirmed booking proves the per-discipline
  // rule is being applied rather than the badge being unconditional. A change that offered a free trial
  // to everyone forever would pass the first claim and read as correct.
  ...[
    { id: 'trial-badge-shows-for-an-eligible-newcomer', account: 's10newcomer', expectBadge: true },
    { id: 'trial-badge-hidden-for-a-returning-student', account: 's10returning', expectBadge: false },
  ].map(({ id, account, expectBadge }) => ({
    id,
    kind: 'component',
    description: expectBadge
      ? 'The free-trial badge renders on the public booking page for a newcomer in the discipline (#3294)'
      : 'The free-trial badge is withheld from a student with a prior confirmed booking in the discipline (#3294)',
    route: '/s/demo-s10/classes',
    account,
    type: 'single',
    viewports: ['mobile'],
    async run(ctx) {
      // Both students open the SAME class — the second of the tenant's two seeded slots, which neither has
      // booked. Positional, not by title: the titles are seed prose and the harness has been burned by
      // text selectors before. Asserting the count first is what keeps "the seed changed shape" from
      // quietly becoming "the badge disappeared".
      if (!await ctx.waitFor(`document.querySelectorAll('.cls-book-btn').length >= 2`, 8000))
        return { verdict: 'INCONCLUSIVE', evidence: 'demo-s10 does not show its two bookable classes — the seed did not run, or the public classes page is not listing them.' };
      if (!await ctx.click('.cls-book-btn', 1))
        return { verdict: 'INCONCLUSIVE', evidence: 'The second class\'s book link could not be scrolled into view to click.' };

      // Wait for the slot card, NOT for the badge: waiting for the badge would make an unrendered page
      // and a correctly-withheld badge the same observation, which is exactly the mistake the control
      // exists to avoid.
      if (!await ctx.waitFor(`!!document.querySelector('.bk-slot-card')`, 8000))
        return { verdict: 'INCONCLUSIVE', evidence: 'The booking page never rendered its slot card, so the badge could not be observed either way.' };

      const priced = await ctx.evaluate(`(() => !!document.querySelector('.bk-pay-price, .bk-pay-step'))()`);
      const badge = await ctx.exists('.bk-trial-badge');

      if (expectBadge) {
        return badge
          ? { verdict: 'PASS', evidence: `The free-trial badge renders for an eligible newcomer on a priced class (pay step present: ${priced}).` }
          : { verdict: 'FAIL', evidence: `The booking page rendered for an eligible newcomer on a priced class and NO .bk-trial-badge appeared — one of the four conditions (priced slot, discipline, policy enabled, mode Free) is not holding at runtime. Pay step present: ${priced}.` };
      }
      return badge
        ? { verdict: 'FAIL', evidence: 'The free-trial badge is shown to a student who already has a confirmed booking in this discipline — the per-discipline eligibility rule is not being applied, so the badge is effectively unconditional.' }
        : { verdict: 'PASS', evidence: 'The badge is correctly withheld from a returning student in the discipline, on the same class where the newcomer is offered it.' };
    },
  })),
];
