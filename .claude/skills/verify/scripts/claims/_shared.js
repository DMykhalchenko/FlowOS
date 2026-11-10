// SPDX-License-Identifier: Apache-2.0
// Helpers used by more than one claims area (split out of claims.js, #10046).

// ── Claim definitions ──────────────────────────────────────────────────────────────────────────
// Selectors are structural (CSS classes / ARIA roles), never localized text — text-regex matching
// silently breaks under Ukrainian localization or copy edits (the lesson already learned once in
// cdpshot.js's disciplines-gate pass).
const CRASH_BANNER_SELECTOR = 'main.flow-content section.flow-page-empty[role="alert"]';

async function openBookableEvent(ctx) {
  // Wait for the rows to EXIST before tapping. A tap dispatched into a list that is still rendering lands
  // on nothing, the sheet never opens, and the claim then blames the app for a race it caused itself.
  // A FAIL must be about the app, never about the harness being early.
  if (!await ctx.waitFor(`document.querySelectorAll('.fc-card--clickable').length > 0`, 8000))
    return { verdict: 'INCONCLUSIVE', evidence: 'Discover has no rows — nothing to open (seed the demo profile).' };

  // One retry, for the same reason: a swallowed click is a harness artifact. Two swallowed clicks are not.
  let sheet = false;
  for (let attempt = 0; attempt < 2 && !sheet; attempt++) {
    if (!await ctx.click('.fc-card--clickable', 0))
      return { verdict: 'INCONCLUSIVE', evidence: 'A Discover row could not be brought into view to tap.' };
    sheet = await ctx.waitFor(`!!document.querySelector('.prd-shell')`, 8000);
  }
  if (!sheet)
    return { verdict: 'FAIL', evidence: 'A Discover row was tapped TWICE and no practitioner detail opened.' };

  if (!await ctx.waitFor(`document.querySelectorAll('.prd-row').length > 0`, 4000))
    return { verdict: 'INCONCLUSIVE', evidence: 'That practitioner has no upcoming class to book.' };

  // #3306 — the LAST row, not the first. The rows are chronological, so the first one is the SOONEST
  // class — and the demo's soonest is inside the 24h cancellation window, where the domain rightly
  // refuses a cancel (booking.cancellation_window_expired). A booking claim that cannot undo itself
  // leaves the seat taken, and every booking claim after it then finds «already booked» and goes quiet:
  // one run of the harness disarmed the booking guards until the next re-seed. Verified live —
  // `window-closed` came back from the cancel, on this exact walk. The furthest-out class is the one
  // that can be booked AND given back, which is what makes these claims repeatable.
  //
  // Walk BACKWARDS rather than trusting one index: `ctx.click` addresses the VISIBLE rows (it filters on
  // `offsetParent`) and refuses a row it cannot bring fully into the viewport, so a count taken over all
  // of them can name a row that click cannot reach — observed live as «that practitioner has no upcoming
  // class to book» against a practitioner who plainly had several. Falling back towards the first row
  // keeps a reachable class rather than reporting an empty one.
  const rows = Number(await ctx.evaluate(
    `[...document.querySelectorAll('.prd-row')].filter(e => e.offsetParent !== null).length`)) || 0;
  let tapped = false, opened = false;
  for (let i = rows - 1; i >= 0 && !opened; i--) {
    if (!await ctx.click('.prd-row', i)) continue;
    tapped = true;
    opened = await ctx.waitFor(`!!document.querySelector('.ev-shell')`, 8000);
  }
  if (!tapped)
    return { verdict: 'INCONCLUSIVE', evidence: 'That practitioner has no upcoming class to book.' };
  if (!opened)
    return { verdict: 'FAIL', evidence: `A class row was tapped and no event detail opened (all ${rows} row(s) tried).` };

  // #3306 — the shell renders before the slot's numbers do, and both booking claims read the capacity
  // meter as their FIRST act. Reading it a beat too early returned «could not read the capacity meter»
  // — an INCONCLUSIVE about the harness's timing dressed as one about the fixture. Best-effort: a slot
  // that genuinely has no meter still falls through, and the claims say so on their own.
  await ctx.waitFor(`!!document.querySelector('.ev-cap-track[role=progressbar]')`, 4000);

  return {};
}

module.exports = { CRASH_BANNER_SELECTOR, openBookableEvent };
