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

// ── Claim definitions ──────────────────────────────────────────────────────────────────────────
// Selectors are structural (CSS classes / ARIA roles), never localized text — text-regex matching
// silently breaks under Ukrainian localization or copy edits (the lesson already learned once in
// cdpshot.js's disciplines-gate pass).
const CRASH_BANNER_SELECTOR = 'main.flow-content section.flow-page-empty[role="alert"]';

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

const CLAIMS = [
  // #4086 — THE SLOT THAT WAS SPECCED FOR A YEAR AND NEVER EXISTED.
  //
  // `pages/s/[Slug]/spec.md` has required a studio mark in region 1 since #3629, and its mockup has
  // always drawn one. The live hero was text-only — no <img>, no initial disc, nothing — and neither the
  // spec, the mockup, nor any test said so. #4086's own issue body even located the gap on the wrong
  // route, reporting the mark as present-but-generic on `/s/{slug}` when the thing it had seen was
  // `/s/{slug}/classes`' own avatar. That is precisely the shape a live claim catches and a document
  // review does not: everybody was reading about a slot nobody had looked at.
  //
  // The claim is deliberately about the FALLBACK, not about an uploaded logo. Every demo tenant has
  // `logo_ref = null`, so the initial disc is the state this suite can always assert; a claim needing an
  // uploaded asset would be permanently INCONCLUSIVE and would decay into noise. What is guarded is that
  // the slot EXISTS and is FILLED on both public surfaces — the regression that actually happened.
  {
    id: 'studio-mark-slot-is-filled',
    kind: 'page',
    description: 'Both public studio surfaces render a filled mark slot — the studio logo, or its initial (#4086)',
    routes: ['/s/demo-flow-kyiv', '/s/demo-flow-kyiv/classes'],
    account: 'public',
    type: 'multi-route',
    viewports: ['mobile', 'desktop'],
    async run(ctx) {
      const r = JSON.parse(await ctx.evaluate(`(() => {
        // Each surface owns its own slot, at its own size and shape on purpose: a 96px squircle in the
        // front door's centred hero, a 56px circle in the schedule's compact header row.
        const slot = document.querySelector('.sh-mark') || document.querySelector('.cls-studio-avatar');
        if (!slot) return JSON.stringify({ ok: false, why: 'no studio mark slot on this page at all — the #4086 regression' });

        // Presence is not enough, and this is the empty-guard lesson applied: a 0x0 slot satisfies
        // querySelector while showing the visitor nothing.
        const b = slot.getBoundingClientRect();
        if (!b.width || !b.height) return JSON.stringify({ ok: false, why: 'the mark slot has a zero-sized box' });

        // Filled by exactly one of the two states. Both empty is the bug; both at once would mean the
        // fallback is rendering underneath a logo.
        const img = slot.querySelector('img.sh-mark-img, img.cls-studio-logo');
        const initial = (slot.querySelector('.sh-mark-initial')?.textContent || slot.textContent || '').trim();
        if (img && initial) return JSON.stringify({ ok: false, why: 'the slot renders a logo AND an initial at the same time' });
        if (!img && !initial) return JSON.stringify({ ok: false, why: 'the mark slot is present but empty — neither a logo nor an initial' });

        if (img) {
          const src = img.getAttribute('src') || '';
          // LogoRef is an opaque media key; a src that is not /media/ means someone stored a URL on the
          // aggregate, which CSP img-src self would then refuse in a way nothing logs.
          if (!src.startsWith('/media/')) return JSON.stringify({ ok: false, why: 'the mark img src is ' + src + ', not a /media/ ref' });
          if (!img.complete || !img.naturalWidth) return JSON.stringify({ ok: false, why: 'the mark img is present but decoded no pixels (a broken ref)' });
        }

        // Decorative: the studio name beside or below it is the accessible identity.
        if (slot.getAttribute('aria-hidden') !== 'true') return JSON.stringify({ ok: false, why: 'the mark is not aria-hidden, so it is announced twice with the name' });
        if (slot.querySelector('a')) return JSON.stringify({ ok: false, why: 'the mark is a link, competing with the page CTA' });

        return JSON.stringify({ ok: true, state: img ? 'logo' : 'initial:' + initial });
      })()`));
      return r.ok
        ? { verdict: 'PASS', evidence: 'Mark slot filled (' + r.state + '), decorative, correctly sized.' }
        : { verdict: 'FAIL', evidence: r.why };
    },
  },
  // #2721/#2726 — the pending-reflection row is the ONLY navigation site to /me/reflection/{id} in the
  // whole application. It has been lost twice, for different reasons: a DbContext race that SafeLoadAsync
  // swallowed (the cell went quietly empty), and a seed whose sealed act expired after 24h and was never
  // remade. Both were invisible — a feed with no reflection row looks exactly like a feed with nothing to
  // reflect on. This claim is the difference between those two.
  {
    id: 'reflection-door-exists',
    kind: 'page',
    description: 'A student with a sealed act sees the reflection row, and it opens the trust form',
    route: '/me/feed',
    account: 's5student',
    type: 'single',
    viewports: ['mobile'],
    async run(ctx) {
      // A FAIL must be about the APP. This runner's own known limitation (see the header) is a stalled
      // circuit after a repeat login, which renders nothing at all — so prove the feed is actually THERE
      // before reading "no rows" as "no door". A dead harness must report INCONCLUSIVE, never FAIL.
      if (!await ctx.waitFor(`!!document.querySelector('.dk-key') || document.querySelectorAll('.fc-card').length > 0`, 10000))
        return { verdict: 'INCONCLUSIVE', evidence: 'The feed never rendered for this account (a stalled circuit — see the runner\'s known limitation), so nothing can be concluded about the reflection row.' };
      if (!await ctx.waitFor(`document.querySelectorAll('.fc-card').length > 0`, 6000))
        return { verdict: 'FAIL', evidence: 'The feed rendered, the S5 student has a sealed act inside the reflection window, and their feed carries NO row — the trust form has no door (#2721/#2726).' };
      // #3293 — tap the REFLECTION row, not `.fc-card` index 0. Tapping whatever happened to be first made
      // this claim fail whenever an upcoming or booked class outranked the reflection row: that row opens
      // event detail, so the claim reported "the door does not open" about an application doing exactly
      // what it should. The row is structurally identifiable — FlowCard renders .fc-trust-label inside the
      // card for FeedItemKind.Trust (#2601), added precisely so the row reads as a question.
      const door = '.fc-card:has(.fc-trust-label)';
      // And a feed with rows but NO reflection row is the state this claim exists to tell apart from a
      // missing door (see the header): the 24h window closed, or the seed's sealed act aged out. That is a
      // missing FIXTURE, not a missing door, so it is INCONCLUSIVE — reporting FAIL here is the same lie
      // the old tap produced, just one step earlier.
      if (!await ctx.waitFor(`document.querySelectorAll('${door}').length > 0`, 4000))
        return { verdict: 'INCONCLUSIVE', evidence: 'The feed rendered rows, but none of them is a pending-reflection row — no sealed act inside the 24h window for this account. Re-seed the demo profile (the S5 scenario) before reading this as a defect.' };
      // #3682 — one retry on the click, same as openBookableEvent (line ~92): this claim is `s5student`'s
      // ONLY claim in the whole suite, so this is that account's very first click of the run, dispatched
      // moments after login() lands it on this exact page. The row can be present in the DOM (a Blazor
      // Server prerender) before its circuit has actually wired the click handler — the door element
      // EXISTS, the tap is dispatched, and nothing happens, because nothing was listening yet. Every other
      // claim in the suite avoids this because its account already has a warm, connected circuit from an
      // earlier claim's login. A swallowed click here is a harness artifact, not a defect in the door — but
      // a SECOND swallowed click, on a circuit that has now had a full navigation to settle, is not.
      let moved = false;
      for (let attempt = 0; attempt < 2 && !moved; attempt++) {
        if (!await ctx.click(door, 0))
          return { verdict: 'INCONCLUSIVE', evidence: 'The reflection row could not be brought into view to tap.' };
        // #3293 — assert the route the door ACTUALLY opens. Since #3144 the feed row navigates straight to
        // /me/close/{OccurrenceId} (FeedPage.razor: "point the live door straight at the canonical URL");
        // /me/reflection/{id} survives only as a redirect for older links. This claim still demanded the
        // old path, so it reported "the door does not open" about a door that opens correctly — the same
        // shape as the tap-target above, one assertion further along. Both routes are accepted: the
        // redirect is a legitimate way to arrive, and pinning only the canonical one would re-break this
        // the next time a stale link is exercised.
        moved = await ctx.waitFor(`location.pathname.startsWith('/me/close/') || location.pathname.startsWith('/me/reflection/')`, 8000);
      }
      if (!moved)
        return { verdict: 'FAIL', evidence: 'The reflection row was tapped TWICE and opened neither /me/close/{id} nor /me/reflection/{id} — the trust form has no working door.' };
      const asks = await ctx.waitFor(`document.querySelectorAll('main button').length >= 2`, 5000);
      return asks
        ? { verdict: 'PASS', evidence: 'The reflection row opened the trust form, and it offers the two answers.' }
        : { verdict: 'FAIL', evidence: 'The reflection route opened but offers nothing to answer with.' };
    },
  },

  // #2719 — the app offered a teacher «Book» on the class HE was teaching, because the ownership check
  // compared a studio-instructor ROW id with the person's actor id and so could never be true. The spec
  // (EventDetail, "You cannot attend the thing you are running", #2523) forbids exactly this. No screenshot
  // could catch it: the key looked perfectly normal, and it worked.
  //
  // This claim USED to also require the sheet to say WHY, matching «Ви проводите це заняття». #3353
  // RETIRED that banner on the owner's ruling (staging walkthrough 2026-07-28): the pane a host or
  // instructor sees is already their own run-context — the edit and conduct dock keys, the auto-loaded
  // sign-up list — so a line restating "you run this" was noise on a fact the surface already carries.
  // EventDetail/spec.md §"the key is withheld silently" records it. Do NOT re-add the assertion: the
  // explanation surface is gone by design, and a claim that demands it is permanently red about an app
  // behaving as ruled (#3370).
  //
  // What replaces it is a CONTROL, not nothing. "No booking key" is an absence, and an absence passes for
  // every reason it could hold — a dock that never rendered, a contextual dock that fell back to the
  // primary nav, a detail pane that opened empty. So the claim now requires the contextual dock to be
  // present with visible keys FIRST; only then is a missing booking key evidence of a withheld key
  // rather than of a missing dock.
  {
    id: 'teacher-cannot-book-their-own-class',
    kind: 'component',
    description: 'A teacher opening a class they teach is offered no booking key, on a dock that is otherwise live',
    route: '/me/feed?group=schedule',
    account: 's5teacher',
    type: 'single',
    viewports: ['mobile'],
    async run(ctx) {
      if (!await ctx.waitFor(`document.querySelectorAll('.fc-card--clickable').length > 0`, 8000))
        return { verdict: 'INCONCLUSIVE', evidence: 'This teacher has no class in their own Розклад — nothing to open (seed the demo profile).' };
      // The first tap after login can land before the circuit has wired the row's handler — observed
      // once as a light-theme-only FAIL that the very next run did not reproduce (#3370). One retry,
      // because a claim that fails at random teaches the same "skip the FAIL lines" habit as one that
      // fails always. It is a retry of the PRECONDITION (open the sheet), never of the assertion.
      let opened = await ctx.waitFor(`!!document.querySelector('.ev-shell')`, 8000);
      if (!opened) {
        await ctx.click('.fc-card--clickable', 0);
        opened = await ctx.waitFor(`!!document.querySelector('.ev-shell')`, 8000);
      }
      if (!opened)
        return { verdict: 'FAIL', evidence: 'A class row in the teacher own schedule was tapped twice and no event detail opened.' };

      const labels = await ctx.evaluate(`(() => JSON.stringify([...document.querySelectorAll('.dk-act')].filter(e => e.offsetParent).map(e => e.textContent.trim())))()`);
      const keys = JSON.parse(labels || '[]');
      if (keys.length === 0)
        return { verdict: 'INCONCLUSIVE', evidence: 'The event detail opened but the contextual dock shows no visible key at all — a missing booking key cannot be told apart from a missing dock.' };

      const booking = await ctx.evaluate(`(() => [...document.querySelectorAll('.dk-act')].filter(e => e.offsetParent && /записатися|book|долучитись|join/i.test(e.textContent)).length)()`);
      if (Number(booking) > 0)
        return { verdict: 'FAIL', evidence: 'The teacher is offered a BOOKING key on the class they are teaching — you cannot attend the thing you are running (#2523/#2719).' };

      return { verdict: 'PASS', evidence: `No booking key on the class this teacher runs, on a live contextual dock offering ${JSON.stringify(keys)}. The «Ви проводите це заняття» explanation was deliberately retired in #3353 and is no longer asserted (#3370).` };
    },
  },

  // #3860 — the authorization boundary on the privacy queue, asserted from the side that must NOT see
  // it. The rows carry OTHER PEOPLE's email addresses, and PlatformAdmin is authorization rather than a
  // facet, so nothing about a Host's own studio membership keeps them out: only the in-page gate does.
  // A regression here leaks subject identities to every studio owner, and it would look like nothing —
  // the page renders fine, just with rows on it. Needs no fixture: an empty queue and a denied one are
  // told apart by the denied STATE, not by a row count, which is exactly the empty-guard trap.
  {
    id: 'host-cannot-see-privacy-requests',
    kind: 'page',
    description: 'A studio Host is refused /platform/privacy-requests and is shown no subject identity at all',
    route: '/platform/privacy-requests',
    account: 'host',
    type: 'single',
    async run(ctx) {
      const crashed = await ctx.exists(CRASH_BANNER_SELECTOR);
      if (crashed) return { verdict: 'INCONCLUSIVE', evidence: 'The page rendered the ErrorBoundary fallback, so the gate never got to decide — fix the crash before reading this claim.' };

      const denied = await ctx.waitFor(`!!document.querySelector('.pq-state')`, 6000);
      const rows = Number(await ctx.evaluate(`document.querySelectorAll('.pq-row-item').length`));

      if (rows > 0)
        return { verdict: 'FAIL', evidence: `A Host sees ${rows} privacy request row(s). These are other people's export/deletion requests and carry their email — the platform gate is not holding (#3860, DEC-075).` };
      if (!denied)
        return { verdict: 'FAIL', evidence: 'No rows, but no permission-denied state either — the Host is being shown a blank page instead of being told the platform owns these requests, and "empty" is indistinguishable from "gated" for the next reader.' };

      return { verdict: 'PASS', evidence: 'The Host gets the permission-denied state and zero rows.' };
    },
  },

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

  {
    id: 'validation-message-ink-clears-aa',
    kind: 'page',
    description: 'The sign-in validation message renders and clears AA on its own tinted backdrop (#3590)',
    route: '/account/sign-in?error=invalid',
    account: 'public',
    type: 'single',
    async run(ctx) {
      if (!await ctx.exists('.auth-error'))
        return { verdict: 'INCONCLUSIVE', evidence: 'No .auth-error rendered on /account/sign-in?error=invalid — the ERROR MESSAGE this claim is about is absent, so a clean contrast reading would be about nothing. Check that the `error` query parameter still drives ErrorMessage.' };

      const r = JSON.parse(await ctx.evaluate(`(() => {
        const parse = (c) => { const m = String(c).match(/[\\d.]+/g); return m ? { r: +m[0], g: +m[1], b: +m[2], a: m.length > 3 ? +m[3] : 1 } : null; };
        const lum = (c) => { const ch = (v) => { v /= 255; return v <= 0.03928 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4); };
          return 0.2126 * ch(c.r) + 0.7152 * ch(c.g) + 0.0722 * ch(c.b); };
        const ratio = (f, b) => { const [hi, lo] = lum(f) > lum(b) ? [lum(f), lum(b)] : [lum(b), lum(f)]; return (hi + 0.05) / (lo + 0.05); };
        const over = (fg, bg, a) => ({ r: fg.r * a + bg.r * (1 - a), g: fg.g * a + bg.g * (1 - a), b: fg.b * a + bg.b * (1 - a) });
        const el = document.querySelector('.auth-error');
        const cs = getComputedStyle(el);
        // The element's OWN background is a translucent wash, so the effective backdrop is that wash
        // composited over the nearest opaque ancestor — exactly what a static token check cannot compute.
        let opaque = null;
        for (let n = el.parentElement; n; n = n.parentElement) {
          const c = parse(getComputedStyle(n).backgroundColor);
          if (c && c.a === 1) { opaque = c; break; }
        }
        opaque = opaque || parse(getComputedStyle(document.body).backgroundColor) || { r: 255, g: 255, b: 255, a: 1 };
        const own = parse(cs.backgroundColor);
        const backdrop = own && own.a > 0 && own.a < 1 ? over(own, opaque, own.a) : (own && own.a === 1 ? own : opaque);
        const fg = parse(cs.color);
        return JSON.stringify({
          text: el.textContent.trim().slice(0, 40),
          color: cs.color, backdrop: [Math.round(backdrop.r), Math.round(backdrop.g), Math.round(backdrop.b)],
          ratio: ratio(over(fg, backdrop, fg.a), backdrop),
          // The control: the same maths on a deliberately terrible pair must come out under the floor.
          control: ratio({ r: 179, g: 166, b: 141 }, { r: 232, g: 221, b: 200 }),
        });
      })()`));

      if (!(r.control < 4.5))
        return { verdict: 'INCONCLUSIVE', evidence: `The probe's own control did not fail: a known 1.78:1 pair measured ${r.control} — the arithmetic is wrong, so a clean result means nothing.` };
      if (r.ratio < 4.5)
        return { verdict: 'FAIL', evidence: `The validation message «${r.text}» reads ${r.ratio.toFixed(2)}:1 against its composited backdrop rgb(${r.backdrop.join(',')}) — under AA (#3590). Ink: ${r.color}.` };

      return { verdict: 'PASS', evidence: `The validation message «${r.text}» reads ${r.ratio.toFixed(2)}:1 against its composited backdrop rgb(${r.backdrop.join(',')}) (ink ${r.color}); the control pair correctly measured ${r.control.toFixed(2)}:1.` };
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
  // #3595 — the chip above is the same element, one layer down: it responded to the theme correctly
  // (that claim passed for months) while its LABEL sat at 2.01-3.01:1 on its own plane in light. A
  // claim that a value CHANGES says nothing about whether either value is readable.
  {
    id: 'discipline-chip-label-clears-aa-on-its-own-plane',
    kind: 'component',
    description: "A selected discipline chip's LABEL clears AA against its own element-toned plane (#3595)",
    route: '/me/settings?active=disciplines',
    account: 'student',
    type: 'single',
    async run(ctx) {
      if (!await ctx.exists('.chip.chip--on'))
        return { verdict: 'INCONCLUSIVE', evidence: 'No .chip.chip--on rendered on /me/settings?active=disciplines — the SELECTED chip this claim is about is absent, so a clean reading would be about nothing. Check the seeded account still has disciplines.' };

      const r = JSON.parse(await ctx.evaluate(`(() => {
        // A color-mix() computes to the CSS Color 4 form — "color(srgb 0.43 0.54 0.30 / 0.14)" — whose
        // channels are 0..1, not 0..255. Reading them on the rgb() scale yields a near-black plane and a
        // FAIL on a surface that is fine; that is how this claim's first run failed (#3595). Both forms
        // are parsed, and the unit test for that is the control pair below.
        const parse = (c) => {
          const s = String(c);
          const m = s.match(/[\\d.]+(?:e[-+]?\\d+)?/g);
          if (!m) return null;
          const unit = s.startsWith('color(') ? 255 : 1;
          return { r: +m[0] * unit, g: +m[1] * unit, b: +m[2] * unit, a: m.length > 3 ? +m[3] : 1 };
        };
        const lum = (c) => { const ch = (v) => { v /= 255; return v <= 0.03928 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4); };
          return 0.2126 * ch(c.r) + 0.7152 * ch(c.g) + 0.0722 * ch(c.b); };
        const ratio = (f, b) => { const [hi, lo] = lum(f) > lum(b) ? [lum(f), lum(b)] : [lum(b), lum(f)]; return (hi + 0.05) / (lo + 0.05); };
        const over = (fg, bg, a) => ({ r: fg.r * a + bg.r * (1 - a), g: fg.g * a + bg.g * (1 - a), b: fg.b * a + bg.b * (1 - a) });
        const opaqueBehind = (el) => {
          for (let n = el.parentElement; n; n = n.parentElement) {
            const c = parse(getComputedStyle(n).backgroundColor);
            if (c && c.a === 1) return c;
          }
          return parse(getComputedStyle(document.body).backgroundColor) || { r: 255, g: 255, b: 255, a: 1 };
        };
        // EVERY selected chip, not the first one: the elements differ per discipline and --metal was the
        // worst of the five. Enumerating the surface is the whole lesson of #3577/#3590.
        const rows = [...document.querySelectorAll('.chip.chip--on')].map((chip) => {
          const cs = getComputedStyle(chip);
          const own = parse(cs.backgroundColor);
          const opaque = opaqueBehind(chip);
          const backdrop = own && own.a > 0 && own.a < 1 ? over(own, opaque, own.a) : (own && own.a === 1 ? own : opaque);
          const fg = parse(cs.color);
          return {
            label: chip.textContent.trim().slice(0, 24),
            element: [...chip.classList].find((c) => c.startsWith('chip--') && c !== 'chip--on') || '?',
            color: cs.color,
            backdrop: [Math.round(backdrop.r), Math.round(backdrop.g), Math.round(backdrop.b)],
            ratio: ratio(over(fg, backdrop, fg.a), backdrop),
          };
        });
        const pc = parse('color(srgb 1 0.5 0 / 0.25)');
        return JSON.stringify({
          theme: document.documentElement.getAttribute('data-theme'),
          rows,
          // The control: a known-bad pair must come out under the floor, or a clean result means nothing.
          control: ratio({ r: 179, g: 166, b: 141 }, { r: 232, g: 221, b: 200 }),
          // …and a control for the PARSER itself, because it is what got this claim wrong the first time.
          parseControl: [Math.round(pc.r), Math.round(pc.g), Math.round(pc.b), pc.a],
        });
      })()`));

      if (!(r.control < 4.5))
        return { verdict: 'INCONCLUSIVE', evidence: `The probe's own control did not fail: a known 1.78:1 pair measured ${r.control} — the arithmetic is wrong, so a clean result means nothing.` };
      if (String(r.parseControl) !== String([255, 128, 0, 0.25]))
        return { verdict: 'INCONCLUSIVE', evidence: `The colour parser mis-read the CSS Color 4 form: color(srgb 1 0.5 0 / 0.25) came out as [${r.parseControl}], expected [255,128,0,0.25]. Every ratio below would be about the wrong colour.` };
      if (!r.rows.length)
        return { verdict: 'INCONCLUSIVE', evidence: 'The selector matched but produced no readable rows.' };

      const worst = r.rows.reduce((a, b) => (a.ratio <= b.ratio ? a : b));
      const under = r.rows.filter((x) => x.ratio < 4.5);
      if (under.length)
        return { verdict: 'FAIL', evidence: `${under.length} of ${r.rows.length} selected chip labels are under AA in the ${r.theme} theme: ` + under.map((x) => `«${x.label}» (${x.element}) ${x.ratio.toFixed(2)}:1, ink ${x.color} on rgb(${x.backdrop.join(',')})`).join('; ') };

      return { verdict: 'PASS', evidence: `All ${r.rows.length} selected chip labels clear AA in the ${r.theme} theme; worst «${worst.label}» (${worst.element}) ${worst.ratio.toFixed(2)}:1, ink ${worst.color} on its own plane rgb(${worst.backdrop.join(',')}). Control pair measured ${r.control.toFixed(2)}:1.` };
    },
  },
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

      const nested = await ctx.evaluate(`document.querySelectorAll('.ev-scrim, .ev-sheet').length`);
      const hit = await ctx.reachable('.ev-step');

      if (!hit.found)
        return {
          verdict: 'FAIL',
          evidence: 'The dock key was pressed and NOTHING came back — no step rendered, and bookingLanded found no '
            + `confirmation text${seats !== null ? ' and no capacity movement' : ' (no capacity meter was readable to check against)'}. `
            + 'The input has nowhere to live and the key did not act either.',
        };
      if (nested > 0)
        return { verdict: 'FAIL', evidence: `A nested sheet came back: .ev-scrim/.ev-sheet = ${nested} (component-canon §6b forbids a detail sheet opening a sheet).` };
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
    // #3866 — .pub-av-img is an absolutely-positioned REPLACED element (an <img>) sized only via
    // `inset: 14px`. Inset alone does not size a replaced element (its width/height fall back to
    // intrinsic size), so the photo rendered at its own upload resolution and got clipped down to a
    // sliver by .pub-hero's overflow:hidden — invisible under the placeholder ring. Guards that the
    // avatar image is constrained to the 68px circle (96px wrap minus 2×14px inset), not its
    // intrinsic size.
    id: 'public-profile-avatar-is-cropped-to-the-ring-not-its-intrinsic-size',
    kind: 'component',
    description: 'The public profile avatar photo is sized into the 68px ring, not left at its raw upload resolution',
    route: '/p/marharyta-mykhalchenko',
    account: 'public',
    type: 'single',
    async run(ctx) {
      const v = await ctx.evaluate(`(() => {
        const img = document.querySelector('.pub-av-img');
        if (!img) return '';
        const r = img.getBoundingClientRect();
        return JSON.stringify({
          w: Math.round(r.width), h: Math.round(r.height),
          naturalW: img.naturalWidth, naturalH: img.naturalHeight,
        });
      })()`);
      if (!v) return { verdict: 'INCONCLUSIVE', evidence: 'No .pub-av-img on this profile — cannot observe (no avatar set?).' };
      const { w, h, naturalW, naturalH } = JSON.parse(v);
      const croppedToRing = w > 0 && w <= 70 && h > 0 && h <= 70;
      return croppedToRing
        ? { verdict: 'PASS', evidence: `Rendered ${w}x${h}px (intrinsic ${naturalW}x${naturalH}) — cropped into the ring.` }
        : { verdict: 'FAIL', evidence: `Rendered ${w}x${h}px against a 96px wrap — expected ~68x68px; intrinsic ${naturalW}x${naturalH} suggests the image is unconstrained and clipped by an ancestor instead of sized into the circle.` };
    },
  },
  {
    // #3303 — the horizontal photo drum must open landed on its FOCUS tile (the cell marked
    // data-gallery-focus, today the middle one — owner ruling: NOT the first), its neighbours peeking to
    // either side, the same resting-focus logic the feed drum (data-fd-now) and FlowRing follow. Its
    // 42%-of-width side padding only lands a tile dead-centre at one exact viewport width, and no browser
    // performs an initial scroll-snap — so before #3303 the drum opened at scrollLeft=0, flush-left. This
    // measures the MARKED focus tile, not the first, and guards the exact thing a screenshot pass keeps
    // re-reporting as "не отцентрована".
    id: 'gallery-drum-opens-on-focus',
    kind: 'component',
    description: 'The profile photo drum opens landed on its focus tile (the middle one), not flush-left',
    route: '/practitioner/profile',
    account: 'teacher',
    type: 'single',
    themes: ['light'], // centring is theme-independent — one theme is enough, halves the runs
    async run(ctx) {
      const v = await ctx.evaluate(`(() => {
        const g = document.querySelector('.gallery');
        if (!g) return '';
        const cells = g.querySelectorAll('.gallery-cell');
        const focus = g.querySelector('.gallery-cell[data-gallery-focus]');
        if (!focus) return JSON.stringify({ unmarked: true, cells: cells.length });
        // The focus tile's centre, in scrollport coordinates, vs the scrollport's own centre.
        const delta = (focus.offsetLeft + focus.offsetWidth / 2 - g.scrollLeft) - g.clientWidth / 2;
        const idx = [...cells].indexOf(focus);
        return JSON.stringify({
          delta: Math.round(delta),
          scrollLeft: Math.round(g.scrollLeft),
          cells: cells.length,
          focusIndex: idx,
        });
      })()`);
      if (!v)
        return { verdict: 'INCONCLUSIVE', evidence: 'No .gallery / .gallery-cell on this profile — the drum has no photos to centre.' };
      const p = JSON.parse(v);
      if (p.unmarked)
        return { verdict: 'FAIL', evidence: `Drum of ${p.cells} tiles has no [data-gallery-focus] cell — nothing tells app.js which tile to land on.` };
      const { delta, scrollLeft, cells, focusIndex } = p;
      const expectedIndex = Math.floor((cells - 1) / 2); // must match Gallery.FocusIndex
      if (focusIndex !== expectedIndex)
        return { verdict: 'FAIL', evidence: `Focus is tile ${focusIndex} of ${cells} — expected the middle (${expectedIndex}); the drum would open on the wrong photo.` };
      // js/app.js lands the EXACT centre; then `scroll-snap-type: x mandatory` re-snaps by up to ~half
      // the 12px inter-tile gap (a Chromium flex-gap + snap-align:center quirk), so the rest sits within
      // ~6px of dead-centre. The guard's job is "landed ON the focus tile", not sub-pixel: a whole tile
      // is ~130px away and flush-left (the #3303 bug) is the tile's full offset (~160px), both far past 10.
      return Math.abs(delta) <= 10
        ? { verdict: 'PASS', evidence: `Middle tile (${focusIndex} of ${cells}) is centred (Δ=${delta}px within snap tolerance, scrollLeft=${scrollLeft}).` }
        : { verdict: 'FAIL', evidence: `Focus tile ${focusIndex} is ${delta}px off-centre (scrollLeft=${scrollLeft}) — the drum did not land on its resting tile.` };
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

      const rows = await ctx.evaluate(`document.querySelectorAll('.fd-ct > .asr, .fd-pay > .asr, .fd-ct > .cm, .fd-pay > .cm').length`);
      // Structural, not by class name: ANY link/button sitting directly in the trigger area that is not
      // an AssistRow (.asr) or a CreateMenu (.cm, whose trigger IS an AssistRow) is a second design.
      // Naming the offending classes here would only guard the three names we happen to have seen.
      const rogue = await ctx.evaluate(`JSON.stringify([...document.querySelectorAll('.fd-ct > a, .fd-ct > button, .fd-pay > a, .fd-pay > button')].filter(e => !e.closest('.asr') && !e.closest('.cm')).map(e => e.tagName.toLowerCase() + '.' + String(e.className)))`);
      const offenders = JSON.parse(rogue || '[]');

      if (offenders.length)
        return { verdict: 'FAIL', evidence: `${ctx.route}: ${offenders.length} create control(s) in the trigger area are not AssistRow — a second «add» design has reappeared: ${offenders.join(', ')}` };
      if (!rows)
        return { verdict: 'INCONCLUSIVE', evidence: `${ctx.route}: trigger area present but holds no AssistRow and no rogue control — nothing to judge.` };
      return { verdict: 'PASS', evidence: `${ctx.route}: all ${rows} group trigger(s) are AssistRow/CreateMenu; no page-local pill.` };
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

  // #2975 — the pinned feed-top plates must dissolve into the page tone at their edges, and this has now
  // been got wrong in BOTH directions, which is why it deserves a claim rather than another screenshot.
  // #2701 faded them with a `mask` — but they are sticky OCCLUDERS over a scrolling drum, and a mask
  // fades the element's own background, so scrolling rows bled THROUGH the bands at the sides. #2959
  // fixed that by deleting the fades outright, which left the plates ending in a hard straight edge —
  // a stroke drawn in tone, which §0.2 forbids and which canon §6a never stopped requiring a fade for.
  // The settled treatment is an opaque tone gradient. A screenshot cannot adjudicate this: a hard edge
  // 6/255 away from the page tone and a soft one look identical at a glance, which is exactly how the
  // regression survived three releases. So assert the two properties that distinguish them.
  {
    id: 'feed-top-plates-dissolve-by-tone',
    kind: 'component',
    description: 'The feed-top plates fade into the page tone via an opaque gradient, and carry no mask',
    route: '/me/feed',
    account: 'student',
    type: 'single',
    viewports: ['mobile', 'desktop'],
    async run(ctx) {
      if (!await ctx.waitFor(`!!document.querySelector('.fr')`, 8000))
        return { verdict: 'INCONCLUSIVE', evidence: 'The feed ring never rendered, so its edge treatment cannot be read.' };

      const raw = await ctx.evaluate(`(() => {
        const page = getComputedStyle(document.body).backgroundColor;
        const out = [];
        for (const sel of ['.fr', '.fgb-dots', '.ftb']) {
          const el = document.querySelector(sel);
          if (!el) continue;
          const cs = getComputedStyle(el);
          out.push({
            sel,
            gradient: cs.backgroundImage.includes('linear-gradient'),
            // The gradient must REACH the page tone — a gradient between two plate tones would still
            // end in a visible step at the plate's edge.
            reachesPage: cs.backgroundImage.includes(page),
            masked: cs.maskImage !== 'none' || cs.webkitMaskImage !== 'none',
          });
        }
        return JSON.stringify({ page, plates: out });
      })()`);
      const { page, plates } = JSON.parse(raw);
      if (!plates.length)
        return { verdict: 'INCONCLUSIVE', evidence: 'None of .fr/.fgb-dots/.ftb were present to measure.' };

      const masked = plates.filter(p => p.masked).map(p => p.sel);
      if (masked.length)
        return { verdict: 'FAIL', evidence: `${masked.join(', ')} carry a mask. A mask fades a pinned occluder's own background, so scrolling rows show through the plate at its edges (#2701 → #2959). Use an opaque tone gradient.` };

      const flat = plates.filter(p => !p.gradient || !p.reachesPage);
      if (flat.length)
        return { verdict: 'FAIL', evidence: `${flat.map(p => `${p.sel}(gradient=${p.gradient}, reachesPageTone=${p.reachesPage})`).join(', ')} — the plate does not dissolve into the page tone ${page}, so it ends in a hard tonal edge (#2959 → #2975).` };

      return { verdict: 'PASS', evidence: `${plates.map(p => p.sel).join(', ')} each carry an opaque gradient reaching the page tone ${page}, and none is masked.` };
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

  // #3355 — the canon's Scrollbar rule (component-canon §4) was WRITTEN AND INERT: honoured by four
  // hand-copied blocks and nowhere else, with the hover half in none of the four. Hoisting it onto the
  // universal selector fixes that once; this claim is what stops it decaying back, because the failure
  // mode is silent — a surface drifts by simply not re-typing four lines, and nothing goes red.
  //
  // Asserted on a container the claim CREATES rather than on whatever happens to overflow today: the
  // rule's subject is "any scrolling surface", so a fixture-dependent probe would report INCONCLUSIVE
  // on a quiet page and tell us nothing about the rule. The control is in the same measurement — a
  // plain container against a .scroll-chrome-none one — so "the opt-out works" cannot pass for the
  // reason "nothing is styled at all" (an absence assertion needs a control).
  //
  // On the 6-vs-10px gutter, and why this claim does not assert a pixel width: where the standard
  // properties are supported they WIN and ::-webkit-scrollbar is ignored, so Chromium paints its own
  // `thin` (10px) while older WebKit paints our 6px. Both are correct; pinning either number would make
  // this claim fail on a browser that is honouring the rule.
  {
    id: 'scrollbar-canon-is-one-global-rule',
    kind: 'component',
    description: 'Any scrolling surface gets the canon scrollbar by existing — thin, --take-lo thumb, transparent track, --take on hover — and .scroll-chrome-none opts out (#3355)',
    route: '/me/settings',
    account: 'student',
    type: 'single',
    viewports: ['desktop'],
    // #4053 — the hover half below is now guarded by `@media (hover: hover)` (component-canon §1a), so
    // in the default container it is inert BY DESIGN and this claim would report FAIL for a scrollbar
    // that is entirely correct. Declaring the requirement makes that an INCONCLUSIVE with the launch
    // line instead of a false red. The resting half is not split out into a second unguarded claim on
    // purpose: two claims where the greener one runs everywhere is how the hover half gets ignored
    // again, which is the exact decay #3355 existed to stop.
    requiresHover: true,
    async run(ctx) {
      const probe = `(() => {
        const mk = cls => {
          const d = document.createElement('div');
          d.className = cls; d.id = cls || 'probe-plain';
          d.style.cssText = 'position:fixed;left:40px;top:300px;width:240px;height:160px;overflow:auto;z-index:99999';
          d.innerHTML = '<div style="height:1200px"></div>';
          document.body.appendChild(d); return d;
        };
        const read = el => ({
          scrollbarWidth: getComputedStyle(el).scrollbarWidth,
          thumb: getComputedStyle(el).scrollbarColor.split(') ')[0] + ')',
          track: getComputedStyle(el).scrollbarColor.split(') ')[1],
          webkitThumb: getComputedStyle(el, '::-webkit-scrollbar-thumb').backgroundColor,
          gutter: el.offsetWidth - el.clientWidth,
        });
        const plain = mk(''), optOut = mk('scroll-chrome-none');
        const r = { plain: read(plain), optOut: read(optOut) };
        plain.remove(); optOut.remove();
        return JSON.stringify(r);
      })()`;
      const raw = await ctx.evaluate(probe);
      if (!raw) return { verdict: 'INCONCLUSIVE', evidence: 'The probe container could not be created — the page never rendered a body to attach it to.' };
      const { plain, optOut } = JSON.parse(raw);

      // The token itself must resolve — an unresolved var() leaves the property at its initial value,
      // which reads as "not styled" rather than erroring.
      if (plain.scrollbarWidth !== 'thin')
        return { verdict: 'FAIL', evidence: `A plain scrolling container computes scrollbar-width: ${plain.scrollbarWidth}, not thin — the global rule in app.css is not reaching arbitrary surfaces (#3355).` };
      if (!/^rgba?\(/.test(plain.thumb) || /rgba\(0, 0, 0, 0\)/.test(plain.thumb))
        return { verdict: 'FAIL', evidence: `The thumb colour resolves to ${plain.thumb} — the --take-lo token is not resolving on an arbitrary surface.` };
      if (!/rgba\(0, 0, 0, 0\)/.test(String(plain.track)))
        return { verdict: 'FAIL', evidence: `The track is ${plain.track}, not transparent — canon §4 calls for a --take-lo thumb on a TRANSPARENT track.` };

      // The opt-out, measured against the control above: same page, same moment.
      if (optOut.scrollbarWidth !== 'none' || optOut.gutter !== 0)
        return { verdict: 'FAIL', evidence: `.scroll-chrome-none computes scrollbar-width: ${optOut.scrollbarWidth} with a ${optOut.gutter}px gutter — the named opt-out the feed and the Gallery drum depend on is not hiding the scroll chrome (#3355).` };

      // The hover half — the one that was in the canon and in NO css file before #3355. Move a real
      // pointer onto a real container and read the colour back; a rule nobody can trigger is the same
      // written-and-inert failure this whole claim exists to catch.
      await ctx.evaluate(`(() => { const d = document.createElement('div'); d.id = 'probe-hov';
        d.style.cssText = 'position:fixed;left:40px;top:300px;width:240px;height:160px;overflow:auto;z-index:99999';
        d.innerHTML = '<div style="height:1200px"></div>'; document.body.appendChild(d); })()`);
      const readHov = () => ctx.evaluate(`(() => { const e = document.getElementById('probe-hov');
        return getComputedStyle(e).scrollbarColor.split(') ')[0] + ')'; })()`);
      await ctx.mouseMove(1200, 800);
      const resting = await readHov();
      await ctx.mouseMove(160, 380);
      const hovered = await readHov();
      await ctx.evaluate(`(() => { const e = document.getElementById('probe-hov'); if (e) e.remove(); })()`);

      if (!hovered || hovered === resting)
        return { verdict: 'FAIL', evidence: `The thumb colour does not change on hover (resting ${resting}, hovered ${hovered}) — canon §4 asks for --take on hover, and before #3355 that half was implemented in zero CSS files. It is inert again.`, };
      return { verdict: 'PASS', evidence: `An arbitrary scrolling container is canon-compliant by existing (scrollbar-width thin, thumb ${resting} on a transparent track, ${hovered} on hover, ${plain.gutter}px gutter), and .scroll-chrome-none hides the chrome entirely.` };
    },
  },

  // #3381 — `.gallery` (Gallery.razor) uses overflow-x:auto with NO visible scrollbar
  // (.scroll-chrome-none, #3355 — the drum's edge mask would be cut by scrollbar chrome). Before this
  // fix that was the drum's ONLY mouse-reachable affordance: a plain desktop mouse has no horizontal
  // wheel and app.js carried no wheel/drag handler, only the centring logic — so a mouse-only desktop
  // user had no way at all to move the drum. A trackpad's own horizontal swipe (deltaX) was unaffected,
  // which is exactly why this went unnoticed until reported against a real desktop mouse. This claim
  // dispatches a real (untrusted-but-listener-visible) vertical wheel event — the shape a plain mouse
  // actually produces — and asserts scrollLeft moves.
  {
    id: 'gallery-scrolls-on-vertical-wheel',
    kind: 'component',
    description: 'The practitioner gallery drum scrolls horizontally on a plain vertical mouse-wheel gesture (no trackpad, no visible scrollbar)',
    route: '/practitioner/profile',
    account: 'teacher',
    type: 'single',
    viewports: ['desktop'],
    async run(ctx) {
      if (!await ctx.waitFor(`!!document.querySelector('.gallery')`, 8000))
        return { verdict: 'INCONCLUSIVE', evidence: 'No .gallery rendered for this account — s6.teacher needs at least one gallery photo in the demo seed to exercise this claim.' };

      const overflowing = await ctx.evaluate(`(() => {
        const g = document.querySelector('.gallery');
        return g.scrollWidth > g.clientWidth;
      })()`);
      if (!overflowing)
        return { verdict: 'INCONCLUSIVE', evidence: 'The gallery has too few photos to overflow its scrollport — nothing to scroll, so this claim cannot observe anything.' };

      const before = await ctx.evaluate(`document.querySelector('.gallery').scrollLeft`);
      await ctx.evaluate(`(() => {
        const g = document.querySelector('.gallery');
        g.dispatchEvent(new WheelEvent('wheel', { deltaX: 0, deltaY: 300, bubbles: true, cancelable: true }));
      })()`);
      const after = await ctx.waitFor(`document.querySelector('.gallery').scrollLeft !== ${before}`, 2000)
        ? await ctx.evaluate(`document.querySelector('.gallery').scrollLeft`)
        : before;

      return after !== before
        ? { verdict: 'PASS', evidence: `A vertical wheel gesture moved the gallery from scrollLeft ${before} to ${after}.` }
        : { verdict: 'FAIL', evidence: `A vertical wheel gesture over the gallery did not move it (scrollLeft stayed ${before}) — a plain desktop mouse has no way to scroll this drum (#3381).` };
    },
  },
  // #3571 — the muted ink ladder shipped below WCAG AA: --sumi-3 measured 2.96:1 in light while being
  // the app's default muted body ink, and --take 3.60:1 while tinting status TEXT.
  //
  // The token VALUES and their call sites are now checked statically by InkContrastGuardTests, which is
  // where that half belongs — it needs no browser and cannot be skipped. This claim exists for the half
  // no static reader can see: what the pixel ACTUALLY composites to. A row-level `opacity` multiplies
  // every ink beneath it — on /platform/legal a superseded row combined an AA-failing token with
  // opacity .78 and measured 1.55:1 (#3553) — and neither the token file nor the call site says so.
  //
  // So this measures the composited foreground against the nearest opaque background, walking the
  // opacity chain, on real rendered text.
  {
    id: 'muted-ink-clears-aa-when-composited',
    kind: 'page',
    description: 'Every rendered text node clears its WCAG floor against the background it actually composites onto (#3571)',
    // Text-dense surfaces with a fixture that actually populates them: a settings drum (labels,
    // sub-lines, row actions), a populated schedule feed, and a public profile. A route whose fixture
    // is empty measures nothing and reports INCONCLUSIVE — honest, but a guard over an empty set.
    routes: ['/me/settings', '/admin/schedule', '/privacy'],
    account: 'student',
    routeAccounts: { '/admin/schedule': 'studio', '/privacy': 'public' },
    type: 'multi-route',
    async run(ctx) {
      const probe = `(() => {
        const parse = (c) => {
          const m = String(c).match(/[\\d.]+/g);
          if (!m) return null;
          return { r: +m[0], g: +m[1], b: +m[2], a: m.length > 3 ? +m[3] : 1 };
        };
        const lum = (c) => {
          const ch = (v) => { v /= 255; return v <= 0.03928 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4); };
          return 0.2126 * ch(c.r) + 0.7152 * ch(c.g) + 0.0722 * ch(c.b);
        };
        const ratio = (f, b) => {
          const [hi, lo] = lum(f) > lum(b) ? [lum(f), lum(b)] : [lum(b), lum(f)];
          return (hi + 0.05) / (lo + 0.05);
        };
        const over = (fg, bg, alpha) => ({
          r: fg.r * alpha + bg.r * (1 - alpha),
          g: fg.g * alpha + bg.g * (1 - alpha),
          b: fg.b * alpha + bg.b * (1 - alpha),
        });
        // The nearest ancestor painting an opaque background — what this text really sits on.
        const backdrop = (el) => {
          for (let n = el; n; n = n.parentElement) {
            const c = parse(getComputedStyle(n).backgroundColor);
            if (c && c.a === 1) return c;
          }
          return parse(getComputedStyle(document.body).backgroundColor) || { r: 255, g: 255, b: 255 };
        };
        // Every opacity between this element and the root multiplies its ink.
        const chainOpacity = (el) => {
          let o = 1;
          for (let n = el; n && n !== document.documentElement; n = n.parentElement)
            o *= parseFloat(getComputedStyle(n).opacity || '1');
          return o;
        };
        const measure = (el) => {
          const cs = getComputedStyle(el);
          const size = parseFloat(cs.fontSize);
          const bold = (parseInt(cs.fontWeight, 10) || 400) >= 700;
          const floor = (size >= 24 || (bold && size >= 18.66)) ? 3.0 : 4.5;
          const bg = backdrop(el);
          const fg = parse(cs.color);
          if (!fg) return null;
          const composited = over(fg, bg, Math.max(0, Math.min(1, fg.a * chainOpacity(el))));
          return { ratio: ratio(composited, bg), floor, size, color: cs.color };
        };
        const visible = (el) => {
          const cs = getComputedStyle(el);
          if (cs.visibility === 'hidden' || cs.display === 'none' || parseFloat(cs.opacity) === 0) return false;
          const r = el.getBoundingClientRect();
          return r.width > 0 && r.height > 0;
        };
        const owns = (el) => Array.from(el.childNodes)
          .some((n) => n.nodeType === 3 && n.textContent.trim().length > 1);
        // Excluded, and COUNTED so the exclusion is visible in the verdict rather than silent:
        // aria-hidden glyphs and disabled controls (WCAG 1.4.3 exempts them).
        //
        // The feed's DEPTH LADDER is no longer blanket-excluded (#3572 ruled "raise the floor"): the
        // ladder now floors at .68, the lowest alpha at which --sumi still clears AA on --paper in
        // both themes, so a faded row's PRIMARY text is in scope and must pass like any other text.
        // Two shapes, one rule — in a dated timeline the card carries a static .fc-depth-N class;
        // inside the Стрічка belt the card emits none and a scroll-driven view() timeline animates
        // the opacity instead (FeedPage fd-depth). Detect both by what they have in common: an
        // ancestor that is BOTH dimmed and animated, or dimmed and depth-classed.
        // Scoped to the ladder's OWN elements. The first version of this asked only "is any ancestor
        // both dimmed and animated", which is true of anything that pulses or fades in — it was
        // excluding the top bar's notification badge (white on --take, 2.77:1 in dark) as though it
        // were a feed row, on a surface with no feed on it. A heuristic that broad does not identify
        // the exemption, it just names whatever happens to be moving.
        // DERIVED from the live tokens, never pinned. A literal .68 here would rebuild the exact defect
        // this claim exists to catch, one layer up: if an ink moves so the true floor becomes .80, a
        // pinned .68 keeps classifying a genuinely-failing title in a .68 row as the known residual and
        // returns PASS — the guard manufacturing the pass it was written to prevent. The C# CSS guard
        // derives the same number from the same tokens; this reads them off the rendered page, so the two
        // cannot drift apart. Falls back to the shipped .68 only if the tokens cannot be read at all.
        const canonFloor = (() => {
          // A custom property resolves to its AUTHORED form — these are hex literals, not rgb(), so
          // parse() (which scrapes digits) would read #2a2620 as a number and be confidently wrong.
          const token = (name) => {
            const v = getComputedStyle(document.documentElement).getPropertyValue(name).trim();
            const h = v.match(/^#([0-9a-f]{6})$/i);
            if (h) return { r: parseInt(h[1].slice(0, 2), 16), g: parseInt(h[1].slice(2, 4), 16), b: parseInt(h[1].slice(4, 6), 16), a: 1 };
            return v.startsWith('rgb') ? parse(v) : null;
          };
          const ink = token('--sumi');
          const paper = token('--paper');
          if (!ink || !paper) return 0.68;
          for (let i = 1; i <= 1000; i++) {
            const a = i / 1000;
            if (ratio(over(ink, paper, a), paper) >= 4.5) return a;
          }
          return 1;
        })();
        const depthFaded = (el) => {
          const row = el.closest('.fd-item, .fc-depth-1, .fc-depth-2, .fc-depth-3, .fc-depth-4');
          if (!row) return false;
          return parseFloat(getComputedStyle(row).opacity || '1') < 1;
        };
        // What survives the ruling, and ONLY this. It used to be the row's whole SECONDARY line
        // (--sumi-2 needs .87, --sumi-3 needs .997 in light) — ~60 elements on a populated feed. #3577
        // closed that by ruling every NEUTRAL run in a row to --sumi, since --sumi is the top of the ink
        // ladder and a ladder offers no tonal headroom (canon §6a-ink); measured 0 residuals afterwards.
        // What is left is SEMANTIC ink, which may not be flattened without erasing the signal it carries:
        // --take-ink (booked / trust / «✓ Відвідано») and --ouchre («Пропущено» / «Заповнено»). --ouchre
        // fails AA as text at opacity 1 in light regardless (2.82:1), a token defect tracked as #3590 —
        // so it does NOT pass the innocent-unfaded test below and is correctly reported as a real
        // offender rather than excused here. A known, named gap, not a pass this claim may invent.
        // The test is deliberately narrow — an element counts as residual only if (a) its ink clears AA
        // unfaded, so the token itself is innocent (#3571 fixed those), and (b) the ladder that dimmed
        // it is obeying the canon floor. A depth-faded element dimmed BELOW .68 is the ladder breaking
        // its own floor — the exact regression #3572 fixed — and is reported as a real offender.
        const residual = (el, m) => {
          const cs = getComputedStyle(el);
          const bg = backdrop(el);
          const fg = parse(cs.color);
          if (!fg) return false;
          const unfaded = ratio(over(fg, bg, fg.a), bg);
          return unfaded >= m.floor && chainOpacity(el) >= canonFloor - 0.005;
        };
        const skip = (el) => el.closest('[aria-hidden="true"]') !== null
          || el.closest(':disabled, [disabled], [aria-disabled="true"]') !== null;

        const offenders = [];
        let measured = 0;
        let excludedByDepth = 0;
        const residuals = [];
        for (const el of document.body.querySelectorAll('*')) {
          if (!owns(el) || !visible(el) || skip(el)) continue;
          const m = measure(el);
          if (!m) continue;
          measured++;
          if (m.ratio >= m.floor) continue;
          const desc = el.className + ' "' + el.textContent.trim().slice(0, 24) + '" ' +
            m.ratio.toFixed(2) + ':1 < ' + m.floor + ' (' + m.color + ', ' + m.size + 'px)';
          if (depthFaded(el) && residual(el, m)) {
            excludedByDepth++;
            residuals.push(desc + ' @opacity ' + chainOpacity(el).toFixed(2));
            continue;
          }
          offenders.push(desc);
        }

        // The control, in the SAME run: plant text that MUST fail, and confirm the probe says so.
        // Without it, "no offenders" also means "the probe measured nothing" — the two are
        // indistinguishable from the verdict alone.
        const bait = document.createElement('div');
        bait.setAttribute('style', 'color: #b3a68d; background: #e8ddc8; font-size: 13px;');
        bait.textContent = 'contrast control';
        document.body.appendChild(bait);
        const baitMeasured = measure(bait);
        bait.remove();
        const baitRatio = baitMeasured ? baitMeasured.ratio : null;

        // A page measured MID-ENTRANCE reports every ink as failing, because a fade-in ancestor is
        // transiently dimming the whole subtree — 17 of 19 elements on /me/settings, all of them inks
        // that clear AA at rest. The old blanket depth-exclusion was hiding this by accident (a
        // fading-in ancestor is "dimmed and animated"), so narrowing it to the feed ladder exposed a
        // flake that was always there. The honest fix is to WAIT for the page to settle, not to exempt
        // whatever happens to be moving: only time-driven animations are counted, since a scroll-driven
        // one (fd-depth on its view() timeline) is never "finished" and waiting on it would hang forever.
        const unsettled = document.getAnimations().filter((a) =>
          a.playState === 'running' && a.timeline instanceof DocumentTimeline).length;

        return JSON.stringify({ measured, excludedByDepth, unsettled, residuals: residuals.slice(0, 80), residualsShown: Math.min(residuals.length, 80), offenders: offenders.slice(0, 12), total: offenders.length, baitRatio });
      })()`;

      // A route measured mid-render looks exactly like a route with nothing on it, and both land as
      // INCONCLUSIVE — so retry before concluding the page is thin. Observed live: /admin/schedule
      // measured 7 elements on one viewport and 34 on the other three, same build, same fixture.
      // A probe evaluated DURING a navigation returns null rather than a payload — /admin/schedule
      // redirects to /me/feed, so it hits this window routinely. Reading `.measured` off that null threw
      // out of the retry loop and landed as a harness-error INCONCLUSIVE, i.e. the one case the retry
      // exists for was the one case it could not retry (seen live once in 12, not reproducible on re-run).
      // A caught error is kept, not swallowed: a renamed helper or a syntax slip in the probe would
      // otherwise be reported as "the page was never measurable", pointing the reader at the fixture
      // when the defect is in this file.
      let probeError = null;
      const evaluate = async () => {
        try {
          const raw = await ctx.evaluate(probe);
          const parsed = raw === null || raw === undefined ? null : JSON.parse(String(raw));
          return parsed && typeof parsed.measured === 'number' ? parsed : null;
        } catch (e) {
          probeError = e && e.message ? e.message : String(e);
          return null;
        }
      };
      // Retry while the page is thin OR still animating — an entrance fade makes every ink read as
      // failing, and that is a fact about the moment of measurement, not about the ink.
      let r = await evaluate();
      for (let attempt = 0; attempt < 4 && (r === null || r.measured < 15 || r.unsettled > 0); attempt++) {
        await ctx.waitFor('false', 1000);
        r = await evaluate();
      }
      if (r !== null && r.unsettled > 0)
        return { verdict: 'INCONCLUSIVE', evidence: `${r.unsettled} time-driven animations were still running on ${ctx.route} after 5 attempts — measuring mid-transition reports settled ink as failing, so this is a timing result, not a verdict.` };

      if (r === null)
        return { verdict: 'INCONCLUSIVE', evidence: `The probe returned nothing on ${ctx.route} across 4 attempts — a harness result, not a verdict on the ink.${probeError ? ` Last probe error: ${probeError}` : ' No error was thrown, so the page never reached a measurable state.'}` };
      if (!(r.baitRatio !== null && r.baitRatio < 4.5))
        return { verdict: 'INCONCLUSIVE', evidence: `The probe's own control did not fail: planted 1.78:1 text measured ${r.baitRatio} — the measurement is not trustworthy, so neither is a clean result.` };
      if (r.measured < 15)
        return { verdict: 'INCONCLUSIVE', evidence: `Only ${r.measured} text elements were measurable on ${ctx.route} — too thin a page to conclude anything about the ink ladder.` };
      // Built BEFORE the FAIL branch: a run with both real offenders and residuals is exactly the run
      // where you need to know which sub-AA elements were not counted against the verdict, and returning
      // early used to drop them.
      const depthNote = r.excludedByDepth > 0
        ? ` ${r.excludedByDepth} further elements are the KNOWN residual — SEMANTIC ink inside a row faded no lower than the derived AA floor, which #3577 could not flatten to --sumi without erasing what the colour means (#3590 for --ouchre) — and are outside this verdict:\n  ${(r.residuals || []).join('\n  ')}`
        : '';

      if (r.total > 0)
        return { verdict: 'FAIL', evidence: `${r.total} of ${r.measured} text elements on ${ctx.route} composite below their WCAG floor (#3571):\n  ${r.offenders.join('\n  ')}${depthNote}` };

      // The depth ladder is now MEASURED, not excluded (#3572): what remains outside the verdict is
      // only the named residual — secondary ink (--sumi-2/--sumi-3) inside a row the ladder dimmed
      // legally. Naming the elements, not just counting them, is what keeps this an acknowledged gap
      // rather than a number nobody can act on.
      return { verdict: 'PASS', evidence: `All ${r.measured} rendered text elements on ${ctx.route} clear their WCAG floor composited, depth-faded feed rows included (control text correctly measured ${r.baitRatio.toFixed(2)}:1).${depthNote}` };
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
    const landedOn = route || '/me/feed';
    for (let attempt = 1; attempt <= 4; attempt++) {
      await send('Page.navigate', { url: base + landedOn });
      await sleep(2000);
      const filled = await fillAndSubmitLogin(send, acct.email, acct.password);
      if (filled === 'no-form') return { fresh: false, landedOn }; // already signed in

      for (let waited = 0; waited < 8000; waited += 400) {
        await sleep(400);
        const gone = await send('Runtime.evaluate', {
          returnByValue: true,
          expression: `!document.querySelector('input[name="Email"]')`,
        });
        if (gone?.result?.value === true) return { fresh: true, landedOn };
      }
      console.error(`  … login as ${acctName}: the sign-in form did not clear (attempt ${attempt}/4) — the circuit was probably not connected yet; retrying.`);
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
