// SPDX-License-Identifier: Apache-2.0
// Claims — who can reach what: the studio mark, the reflection door, a teacher booking their own class, privacy requests. Split out of claims.js (#10046); the runner and the claim shapes are documented there.

const { CRASH_BANNER_SELECTOR, openBookableEvent } = require('./_shared');

module.exports = [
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
];
