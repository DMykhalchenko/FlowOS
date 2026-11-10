// SPDX-License-Identifier: Apache-2.0
// Claims — colour and ink across light and dark: AA contrast, theme-driven plates, the scrollbar canon. Split out of claims.js (#10046); the runner and the claim shapes are documented there.

module.exports = [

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
  //
  // #4347 — DisciplineChips was retired by FlowOS#4104/#4118 (owner ruling 2026-08-15):
  // DisciplineMultiSelect replaced the element-toned CHIP with a plain checkbox row plus a small
  // 8px `.dms-dot--<element>` identity dot (DisciplineMultiSelect.razor.css). The per-element,
  // theme-varying colour this claim guards moved from the chip's own background to the dot's — the
  // dot still reads `--wood`/`--fire`/`--earth`/`--metal`/`--water`, which still differ between the
  // light and dark theme blocks (radzen-theme.css), so the regression this claim protects against
  // (a hardcoded hex ignoring the theme) is still a live risk on the new element. Re-pointed, not
  // retired.
  {
    id: 'discipline-dot-color-changes-with-theme',
    kind: 'component',
    description: "A selected discipline row's identity dot computed background-color differs between light and dark (#2458 regression)",
    route: '/me/settings?active=disciplines',
    account: 'student',
    type: 'theme-contrast',
    async measure(ctx) {
      return ctx.evaluate(`(() => {
        const dot = document.querySelector('.dms-row.dms-on .dms-dot');
        if (!dot) return null;
        return getComputedStyle(dot).backgroundColor;
      })()`);
    },
    compare(light, dark) {
      if (light == null || dark == null)
        return { verdict: 'INCONCLUSIVE', evidence: 'No .dms-row.dms-on .dms-dot found in one or both themes — the seeded account may have no disciplines selected.' };
      if (light === dark)
        return { verdict: 'FAIL', evidence: `Selected row's identity dot background-color is identical in both themes (${light}) — it is not responding to the theme token.` };
      return { verdict: 'PASS', evidence: `Selected row's identity dot background-color differs: light=${light} dark=${dark}.` };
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
