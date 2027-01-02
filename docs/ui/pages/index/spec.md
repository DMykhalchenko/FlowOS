# Landing (`/`) — page spec

> **D51 (DEC-357, DEC-358, owner 2026-10-13):** the texts and the examples are neutral across the directions; one section «Напрями» (nine tiles from the catalogue, «Для кого», the card for an own discipline) is added behind a default-off flag after the taxonomy v4; the structure of D35 is unchanged.

> **Copy v5 (#11809, owner audit 2026-11-30):** the newest words and the current hazard list are in *Copy v5* at the end of this file; where it disagrees with an earlier section, it wins. In the markup since #11809 layer 2 (boards: #11811).

| field | value |
|---|---|
| **Route** | `/` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Home.razor` |
| **Layout** | LandingLayout |
| **Auth** | anon (authenticated → `/dashboard`) |
| **Archetype** | Public-Marketing — see [`../../archetypes.md`](../../archetypes.md) |
| **Board** | `canvas/LandingPhoneHero.html`, `canvas/LandingPhoneTeacher.html`, `canvas/LandingPhoneFeatures.html`, `canvas/LandingPhoneDirections.html`, `canvas/LandingHero.html`, `canvas/LandingTeacher.html`, `canvas/LandingSpace.html`, `canvas/LandingStudent.html`, `canvas/LandingDirections.html`, `canvas/LandingFeatures.html`, `canvas/LandingTrust.html`, `canvas/CookieBanner.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-LANDING-001 |
| **Status** | dissolved from blueprint → spec; current shipped structure documented below (#3976, copy v2 #4002) |

---

## Copy v2 (#4002) — ty-register hero triptych, adapted manifesto-to-FAQ copy

Full copy pass, owner-approved (Yoda, PO session 2026-08-12), superseding the #3976 copy below within
the same section structure. Register switches to **ти** (informal singular) throughout — the earlier
#3976 copy used **ви** (formal/plural), inherited from the pre-pivot studio-owner framing.

1. **Hero eyebrow REMOVED entirely** (owner decision) — "Простір сталої взаємодії" duplicated the word
   "простір" that now lives in the triptych's third line; a redundant surface above the H1.
2. **Hero H1 becomes a triptych** naming all three stances at once instead of one generic promise:
   "Твоя цікавість. / Твої знання. / Твій простір." (curiosity / knowledge / space — Seeker /
   Transmitter / Space-maker). The lede names the same three stances explicitly and adds the
   trust-environment line. Promise line ("Одна платформа. Три ролі.") unchanged.
3. **Barrier section rewritten plainly** around the barrier-of-distrust mechanism — same structure
   (title/3 paragraphs, 3-step threshold, 3-instrument row), all-new copy grounded in
   narrative-foundation-the-why.md, ти-register.
4. **Feed panel section copy rewritten** (structure and diversified discipline set unchanged) —
   shorter eyebrow/title/body in ти-register.
5. **Roles (`lp-b3`) essences realigned to the hero triptych**: Учень (Student) essence
   Допитливість → **Цікавість**; Хост (Host) essence Гостинність → **Простір**, and Host's first
   bullet de-studio-fied ("Зали, штат і розклад студії" → "Простір, команда й розклад" — a Host runs a
   space, not necessarily a "studio"). Викладач (Teacher) essence **Знання** unchanged. All three
   roles' bullet lists refreshed to the approved copy (issue #4002 comment 1).
6. **Steps rewritten in ты-register, without the word "студія"** — "Створи свою практику" / "Запроси
   своїх людей" / "Викладай — решта працює сама". **Both `lp-step-connector` decorative SVG blocks
   removed** from steps 2 and 3 (`Home.razor` previously ~lines 190–204) and their CSS
   (`.lp-step-connector`, `Home.razor.css`) deleted — remnants of the flow-line system declined in
   #1120 (`_archive/ui/flow-line-system-spec_declined.md`). No other decorative curved lines remain on
   the landing page (`--wave-ink` on the sign-in screen is a design-token use, not a flow-line —
   unaffected).
7. **FAQ tightened** — same seven questions, answers shortened and moved to ти-register.
8. **Final CTA copy replaced**: "Твої знання. Твої люди. Твоя Довіра." / "Почни безкоштовно сьогодні.
   Усе, що ти напрацюєш, лишається з тобою."
9. **PageTitle / MetaDescription / MetaTwitterDescription updated** to trust-environment framing
   ("FlowOS — середовище, побудоване на довірі" and variants).
   *Title superseded 2026-12-30 (#13866):* it says what FlowOS does and for whom, in the words people
   search with: «FlowOS — програма для студій і викладачів: розклад, запис, оплати» / "FlowOS —
   scheduling, booking and payments for studios and teachers". The same text is `og:title` and
   `twitter:title`. No direction is named (D51). The slogan stays in the hero.
10. **Orphaned `Home.Values*`/`Home.Value1..4*` resx keys removed** (10 keys, uk + neutral) — this
    section was retired from `Home.razor` before #3976 and the keys were never cleaned up.
11. English (neutral) `PublicResource.resx` `Home.*` keys updated to match in meaning and directness of
    register (English has no ти/ви distinction; "you" singular direct address already matches).

---

## Copy v3 (#5616) — the capability layer, and «що» before «навіщо»

Owner-reported on staging 2026-09-13, for the fifth time in five weeks: the page says very little
about what FlowOS actually does. #3976, #4400, #4738 and #5096 each rewrote the prose and none of
them fixed it, which is what makes the cause structural rather than editorial. Two measurements,
both taken before a word was written:

1. **A feature inventory per role, resolved to files** (posted on #5616; DoD item 1). Every claim
   below is traceable to a command, an aggregate or a route, and the inventory's *hazard* list is
   load-bearing in the other direction — it names the claims this page may NOT make.
2. **A landing-page survey of eight competitors** (alteg.io, Momence, ABC Glofox, Arketa, bsport,
   Booksy Biz, EasyWeek, OfferingTree, plus Urban Sports Club as the marketplace case; Mindbody,
   ClassPass and Fitogram could not be fetched — 403/403/domain-parked — and nothing is claimed
   about them). Seven of eight open by naming the product category in the H1.

**The diagnosis the two measurements agree on.** The page answered «навіщо» before it answered
«що». A visitor met a triptych of stances and two screens of manifesto before a single capability,
and the capabilities, when they arrived, were three columns of three-to-four-word noun phrases
(«Оплати та нові учні»). Nothing on the page named online booking, a timetable, memberships or a
client base — the four words by which a studio owner recognises this category at all.

### What changed

1. **Hero keeps the #4002 triptych** — it is the product's own identity and the owner approved it —
   **and gains the category underneath it.** `Home.HeroLede` now names what the software is and for
   whom, in the vocabulary the market uses (measured on alteg.io/uk and easyweek.com.ua:
   **онлайн-запис** is the head term, not «бронювання»; **абонемент**, not «підписка», which in this
   market means the SaaS fee; **клієнтська база**; **розклад занять**; **тариф**, not «план»).
   `Home.HeroPromise` keeps «Одна платформа. Три ролі.» and adds the differentiator, because the
   survey found it unoccupied — see item 4.
2. **The role block becomes the capability layer and moves directly under the hero**, ahead of the
   barrier/manifesto section. Order is now hero → **what it does** → why it exists → breadth →
   steps → FAQ → final CTA. This is the order seven of the eight surveyed pages converge on, and it
   is the one the owner's own complaint asks for: a visitor who cannot yet recognise the product
   has no reason to read its philosophy.
3. **Each role column gains a lead sentence in the owner's «FlowOS допомагає» framing and eight
   concrete capabilities** drawn from the inventory, replacing the three-to-four-word noun
   phrases. Social-network integrations are placed in the role block they belong to rather than
   listed centrally, per the owner's instruction: sign-in providers with the student, the Telegram
   announcement group and two-way Google Calendar with the teacher, Facebook-Page and Instagram
   replies with the studio.

   **The lead is a whole sentence, not a continuation of the heading.** It was drafted lowercase so
   that «FlowOS допомагає» + «знайти, у кого вчитися…» read as one sentence — but the essence word
   («Цікавість») sits between them, and on the rendered page the lead reads as a fragment with no
   antecedent. Measured at 1440 before the fix. Each lead now stands on its own and the heading
   frames all three rather than grammatically owning one.
4. **The absence of advertising and of inflated ratings is stated, and stated student-side.** The
   survey's sharpest finding: none of the eight makes any claim about honest ranking. The two that
   come closest — alteg.io («застосунок, а не маркетплейс», «Ваша виручка залишається вашою») and
   StudioGrowth — phrase it **owner-side** ("your clients are yours"). Nobody phrases it toward the
   person choosing a teacher. So it appears twice, deliberately: in the hero promise, and as the
   closing line of the studio column, where it reads as a competitive promise («жодного платного
   просування») rather than as a boast.
5. **Column order now follows the hero triptych.** The hero names цікавість → знання → простір;
   the role block listed Хост → Викладач → Учень, the exact reverse. The two were four sections
   apart and the mismatch was invisible; moving the block directly under the hero made them
   adjacent. Columns are now Учень → Викладач → Хост. The essence and the elemental colour travel
   with the role, not with the position.

### The rule this section leaves behind

**Every capability line on this page is a claim about shipped code, and the inventory's hazard list
is part of the spec, not a note on the issue.** The copy may not say: a shop or merch (Pro-gated,
the storefront has no checkout, and `PricingPage` removed it from the Pro list on purpose, #4894);
courses or learning paths (module exists, zero Razor UI); "near me", a map or a radius (city chips
only — `Geo/GeoSuggestionEndpoints` is address autocomplete); one-tap subscription to a studio
calendar (the ICS link is owner-issued and linked from no public page, and studio-follow has a
command but no button); online card payments without naming the paid tariff; an "admin panel" or a
"dashboard" (`/admin` is a redirect — the product is a feed ring plus a settings ring); a Viber
integration (a profile link field); ratings or reviews in any positive sense; or a trust *score*
(trust is direction-only and the multiplier is forced neutral pre-community, INV-TRUST-008 — say
recorded, never scored).

> **Re-derived by #6674 (2026-09-30).** The list above is the #5616 snapshot. Two entries are no
> longer true (learning plans have Razor UI; studio follow is shipped), and several were added. The
> current list is under *Content diet (#6674) → Hazard list*. Read that one.

**One hazard was found in the inventory itself and is recorded here because it is the shape that
recurs.** The inventory reported anonymous self-booking from `[AllowAnonymous]` on
`Public/BookingPage.razor`. The attribute is real and the conclusion is false: the app's default
policy demands an authenticated user unless a page opts out, so the attribute is what lets the page
reach its own code **and redirect itself** at the branch that converts (`SignInUrl`,
`IsAuthenticated != true`, and page-canon §8's note on the public funnel). Anonymous visitors see
the class, the price and the detail; confirming needs an account. The copy therefore says the
booking is two taps and that the price is visible before signing in — never that no account is
needed.

---

## Copy pass 4 (#5709) — grammar and three corrections, not a restructure

An external copy-edit review (two revisions), triaged against this spec and the code by the owner on
2026-09-16. **Nothing ratified above moves:** the hero triptych, the hero promise, the role essence
words, eight bullets per role, «Жодного платного просування й накручених рейтингів», and the final CTA
rhyme all stay verbatim. The pass works only on surfaces no decision protects.

1. **Role leads move from a subjectless infinitive to the 2nd person** — «Знайти, у кого вчитися…» →
   «Знаходиш, у кого вчитися…», same for Викладач and Хост. #5616 already raised the leads to a capital
   letter to stop them reading as a continuation of the heading; a capital letter does not make a
   fragment a sentence, so the fragment survived that fix. Same words, ти-register kept.
2. **Bullets keep their count** and gain verbs and uneven length. One substantive change: the teacher's
   «…термінал ПриватБанку, безкоштовно» → «…без комісії платформи» — «безкоштовно» at the end read as
   "a free terminal", and a bank terminal carries the bank's own fee.
3. **Manifesto, barrier step 1, instrument cards 1 and 3, the three steps, the scope body, FAQ 1/2/3/6/7**
   — joined broken sentences; the antithesis «до нього ти — незнайомець зі словами, після нього —
   Учитель» and «не роздає бейджі й не рахує зірочки» are kept. Step 3's title «Викладай — решта працює
   сама» → «Веди заняття», because its body said "works by itself" a second time.

### Three corrections — each was a claim, not a style

- **Instrument card 2 (Зворотний зв'язок) duplicated card 1** («Тебе видно за справами» / «Довіру видно»).
  It now describes the post-lesson trust reflection, which is shipped (`TrustReflectionPage`,
  `IssueTrustSignalCommand`, `TrustSentiment`): «Чесно, бо не напоказ» — after a class you can
  strengthen or weaken your trust, and that answer is not published and does not become a score. **What
  the card may not say:** that Довіра as a whole is private (card 1 says it is visible — only the
  participant's reflection is private), or that the reflection moves Довіра (the multiplier is forced
  neutral pre-community, INV-TRUST-008). A title proposed in review, «Довіра лишається приватною», made
  the first of those claims and was rejected for it.
- **FAQ «Це безкоштовно?» contradicted the rest of the site.** It opened with self-hosting and said the
  cloud version was "a fixed monthly fee" — while the hero, the final CTA and `/pricing` («безкоштовний
  тариф назавжди… не пробний період») all say the opposite. It now answers the question in its first
  word, on the §18 / DEC-118 line: free forever is what you need to gather people and run classes;
  paid is automation, e.g. online card payments. **It names no prices** — `/pricing` is their single
  source. The self-hosting / Apache-2.0 sentence stays (#4534): it is the page's only mention of the
  open core.
- **Role glyphs join the role labels.** The role identity was carried by three things — the label, the
  elemental colour, and the essence word — and the product already had a fourth that the landing never
  used: the owner's own role drawings (`FlowIcon` `role-student` / `role-teacher` / `role-host`,
  #4798). Each role label now leads with its glyph at 24 px (md tier, so the outline weighting of
  #4798/#4839 applies), in the role's elemental colour via `currentColor`, `aria-hidden` because the
  label beside it already names the role. The essence words stay (owner, 2026-09-16) — whether the
  glyph lets them go is a question for after it has been seen on the page, not before.

### Left open, deliberately — owner questions, not editing

Moving the manifesto lower; whether «Одна стрічка: твої заняття, твої люди, твій розклад» is an
intended third «твої…» triad; whether «Практика» is a product term; and that Article II.2 is said about
a dozen times on this page while II.4, II.6 and II.7 are not said at all.

### Terminology fix — «ставка» → «ціна» (Host bullet 2, `Home.B3Role3Point2`)

«Зал здається погодинно: умови, **ставка** й облік оренди — у системі» named the hall's price with
the same word the market reads as "stake"/"wage rate"/"bid" — the concept is a price, and «ціна» is
already this spec's own convention (item 1 of Copy v3, above: «тариф, not «план»» — pick the term the
category uses, not a near-synonym with a different reading). Same correction as the sibling
`HostLease`/`ProposeHostLease` forms (`docs/ui/pages/practitioner/host-leases/new/spec.md`), which
already renamed the identical field from «Ставка» to «Ціна» to match `CreateProduct.PriceUah` /
`CreateMembershipPlan.PriceUah`. One word changes; the bullet's claim (hourly hall rental, terms and
rent tracking live in the system) is unchanged. `docs/ui/pages/platform/subscriptions/mockup.html`'s
«піврічна промо-ставка» is a genuine discount rate, not a price, and stays as-is — out of scope here.

---

## Copy pass 5 (#5855) — «FlowOS пропонує», and the section headings centre

Two changes to the capability section, both owner decisions, both driven by how the heading RENDERS
rather than by what it says.

**1. `Home.B3Title`: «FlowOS допомагає» → «FlowOS пропонує»** (en: «FlowOS helps you» → «FlowOS offers
you»). The owner looked at the rendered page and said «допомагає» read long and complicated at heading
size. That is a typographic objection, and it is sharper than it looks: the heading renders at
`font-weight: 700`, where the Cyrillic currently sets ~53% heavier in the stem than the Latin beside
it (see #5855 and the weight-remap note in `radzen-theme.css`). Letter density therefore costs more
here than elsewhere — and «допомагає» carries two of the dense forms (д, м) across a nine-letter run,
while «пропонує» carries none of ж/щ/ю/м/д at all. It is the lightest of the options considered,
including the shorter «Можливості», which is denser despite being one word.

**This does not disturb the grammar rule this spec already settled.** Copy v3 item 3 records that the
lead is a whole sentence and that the heading frames all three columns rather than grammatically
owning one; Copy pass 4 (#5709) completed that. So the heading's verb may change without any column
lead changing, and none did. The hazard list under *The rule this section leaves behind* was checked:
a framing heading makes no capability claim, so the claims all remain in the bullets, untouched.

**2. `lp-b3` and `lp-steps` headings centre — this is the CODE catching up to the mockup, not a new
decision.** The owner asked for the capability heading to be centred; checking the mockup afterwards
showed it had specified exactly that all along. `mockup.html` carries `text-align: center` on both
`.b3 h2` and `.how h2` (the steps block), and deliberately carries none on `.barrier-text h2`. The
implementation had drifted from all three. So the change restores canon rather than revising it, and
the barrier's left alignment is canon too, not an inference from its grid.

The rule lives on `.lp-section-inner > h2`, and the **child** combinator is load-bearing: the barrier's
`h2` sits one level deeper and is spared, which is what keeps its two-column grid (`1.15fr 0.85fr`)
reading correctly.

> **Still drifted, not fixed here.** `mockup.html`'s `.feed-head h2` — the block since renamed
> `lp-scope-head` (#5096) — has **no** `text-align`, so canon puts it left, while the implementation
> centres it. Opposite direction to the two above. Left alone deliberately: it was outside the owner's
> ask, and which side is right is a design question rather than a drift to silently resolve.

> **Warning for #5856.** That issue proposes replacing `>` with a descendant combinator, to reach
> three headings that currently match no size rule at all and fall to the UA default 21px. Doing that
> would also start matching `lp-barrier`'s heading and silently centre it, breaking the two-column
> layout. Whoever fixes #5856 must exclude the barrier explicitly.

---

## Section headings (#5856) — size is not alignment, and the mockup already said so

**One rule answered two questions, and coupling them is the whole defect.** `.lp-section-inner > h2`
set `font-size`, `font-weight` AND `text-align` through a child combinator, so a heading's SIZE
depended on how deeply it happened to be nested. `lp-barrier`, `lp-scope` and `lp-faq` each keep
their `h2` one level down inside a `-head` wrapper, so they matched no size rule whatsoever and fell
to the UA default `1.5em` — 21px against the 14px body — while `lp-b3` and `lp-steps`, which happen
to be direct children, rendered at 34px. The section thesis read smaller than the showcase line above
it.

The fix splits the rule in two: **size binds to the heading** (`.lp-section-inner h2`, so nesting
cannot change it), **alignment keeps the child combinator** and the identical selector it always had.
The warning above is therefore satisfied by construction rather than by an exclusion list — the
barrier stays left because the alignment selector still does not reach it, and `mockup.html`
deliberately carries no `text-align` on `.barrier-text h2` (it carries an explicit
`.barrier-text .eyebrow{text-align:left}` beside it).

**This raises three headings 21px → clamp(26px, 4vw, 34px). That is a visible change, and it moves
toward the mockup, not away from it.** The mockup is a scaled-down artboard (hero `h1` 26px, section
headings 19px), so its absolute numbers do not transfer — its *relationships* do, and they are
unambiguous: every section heading is one size (`.b3`/`.faq`/`.how`/`.feed-head h2` all 19px) and the
barrier is the LARGEST of them at 21px, never the smallest. The pre-fix implementation had the
barrier at the bottom of the hierarchy. Equal sizing restores the mockup's ordering; whether the
barrier should additionally sit a step above its peers is left open rather than guessed.

### Correction — `lp-scope-head` centring was never drift

Copy pass 5 above recorded, under *Still drifted, not fixed here*, that `mockup.html`'s `.feed-head
h2` carries no `text-align`, so canon puts the scope heading LEFT while the implementation centres
it. **That reading was wrong, and it is withdrawn.** The `h2` rule carries no `text-align` because
its parent already does: `.feed-head{text-align:center;max-width:560px;margin:0 auto 18px}`, which
the heading inherits. Canon centres it and the implementation agrees — there is no drift here and
nothing to decide.

The reusable half is why it read as a finding: the property was looked for on the element that
displays it rather than on the element that sets it, and an inherited property is invisible to that
search. An absence of `text-align` on an `h2` is not evidence of left alignment; the computed value
is, and the parent is where it came from.
## Hero CTA spacing (#5859) — the last lever left inside canon §3

The hero's key action and its alternative are both 17px/400 and are distinguished only by colour
(`--take-ink` vs `--sumi-2`) and by the primary's trailing chevron. That is not an accident to be
corrected: `component-canon.md` §3 *Buttons (NO fill)* forbids fill, bold weight and glow, and #4738
already spent the one remaining legal lever — a leading/trailing glyph — on that chevron. So when the
pair reads as one unit rather than as a choice, **spacing is the only instrument left**, and it
touches neither fill nor weight nor type.

`.lp-hero-cta` column gap 12px → **`--space-8` (32px)**. The row gap deliberately stays at 12px:

| viewport | layout | distance between the two keys |
|---|---|---|
| 1440 | side by side | 32px |
| 768 | side by side | 32px |
| 390 | wrapped | 12px vertical, unchanged |

Once the pair wraps on a phone it is already unmistakably sequential; widening the vertical gap there
would only push the second key further down and out of easy thumb reach. The final block reuses the
same class and moves with it.

**The header pair is deliberately NOT changed, and this is measured rather than assumed.**
*(Superseded by *The public bar by the boards (#7688)* below: the bar no longer has «Викладачі», «Почати» or a theme switch.)*
`.lp-nav-actions` is a four-item nav row — Викладачі · Увійти · Почати · UA — on a uniform 14px
rhythm, and «Увійти» is `display: none` below 480px, so at phone width the pair does not exist there
at all. It is not the hero's primary/ghost pair repeated; it is two of four siblings in a row with
documented overflow pressure. Widening one gap inside it is a separate design question about nav
grouping, not this one.

> **Superseded 2026-09-30 (owner ruling, #6670/#6671).** The refusal below is kept as history and no
> longer holds. `component-canon.md` §3a now allows the landing's ONE primary to be filled, and
> `mockup.html` draws it filled. The ruling reopened §3 on an external designer's review, not on the
> click-through count this paragraph asked for, and §3a says so, so that nobody cites this paragraph
> against it. The spacing above (32px column gap) still applies.

**What was refused, so it is not re-litigated.** A broader version of this — filled background, bold
weight, 48px min-height on the primary — was checked against canon and rejected on four grounds, all
recorded on #5859: §3 is an explicit owner ruling that supersedes an earlier filled-key rule; the
landing fill was already tried and reverted (#3393 → #3513, recorded in `app.css`); #4738 addressed
the resulting legibility problem; and the remaining grounds did not survive measurement — the hit
area is 51px, above the 44px floor, and hover and focus states are both present. If §3 is ever
reopened, the deciding evidence should be a click-through count on the hero primary, not a judgement
about affordance.

## Hero as an intent router (#6672) — one filled key, two role entries, «Увійти» header-only

An external designer's review, forwarded by the owner on 2026-09-30 (#6670), found that the page
names three roles and then offers one sign-up that fits only a teacher, next to «Увійти» at the
same weight. The owner ruled that the teacher is the primary audience (`docs/product/target-audience.md`,
DEC-094) and that the student and the host get visible secondary entries, not three equal CTAs. This
section is the hero that ruling produces. `component-canon.md` §3a governs the fill.

> **Superseded by #8453 (the boards win, owner 2026-10-21):** the landing's keys are the boards' pair — `.lp-btn-fill` is the solid `--cta-fill` / `--cta-ink` pill (48px, padding 0 16, radius 24, 14/700), `.lp-btn-glass` the transparent plate with a 1px hairline of `--sumi` at 25 % (same box, same type); hover and press mix toward black / ink, no shadow. Measured computed against `LandingHero`, `LandingPhoneHero`, `LandingTrust` at 390 and 1440, both themes. The anonymous header key is the boards' «Увійти» text pill (`.lp-nav-signin`: 42px / 14/700 at ≥600px, 36px / 13/700 on a phone, hairline at 30 %); the signed-in key stays the home icon.
>
> **#6688 (owner ruling 2026-09-30, on staging, retired by #8453):** the three keys are frosted glass. The primary is
> green-tinted glass, and the two role entries are clear glass (`.lp-btn-glass`, §3a's `--key-glass`)
> rather than ghost text keys, so all three read as keys and differ in colour only. The owner chose the
> material from a three-way mock (nav-dock `--dock`, a denser frost, and this lighter frost).

**Retired (#8569, owner 2026-10-26):** the three keys below no longer exist in code — the `lp-final` block that carried them was removed, and the first screen has its own keys (next section). Kept as the record of the #6672 ruling.

| Element | Class | Label (uk / neutral) | Destination |
|---|---|---|---|
| Primary, filled (§3a) | `.lp-btn .lp-btn-fill .lp-btn-lg` + trailing chevron | «Почати викладати» / "Start teaching" (`Home.HeroPrimary`) | `/account/sign-in?intent=teach` |
| Role entry, learn | `.lp-btn .lp-btn-glass .lp-btn-lg` | «Шукаю, у кого вчитися» / "I'm looking for a teacher" (`Home.RoleEntryLearn`) | `/practitioners?intent=learn` |
| Role entry, host | `.lp-btn .lp-btn-glass .lp-btn-lg` | «Маю зал чи студію» / "I have a hall or a studio" (`Home.RoleEntryHost`) | `/account/sign-in?intent=host` |

- **The label names the consequence**, not the product's noun. «Створити свою практику» asked a
  visitor to know what a «практика» is here; «Почати викладати» says what they will do, and
  the note answers the objections before the click. The «— безкоштовно» suffix was removed
  (#6693, owner review on staging 2026-09-30): the free / no-commission claim already sits in the
  note under the key, and the label reads cleaner as a verb. The note answers the objections: no studio is needed, and the platform takes no commission. The issue's working copy
  said «потрібен лише номер телефону». That is narrowed to *sign-in*: registration also asks for a
  name and an SMS code (`account/complete-phone-signup-form/spec.md`, #5205), so "only a phone
  number" would be a claim the next screen contradicts.
- **The two role entries have equal weight to each other and are below the primary.** They are §3a
  glass keys (#6688) in a row of their own under the note, 16px apart side by side and 10px apart
  when stacked on a phone.
  They are keys rather than a sentence with a link in it (the #3599 `Home.LookingForTeacher` line
  they replace), because a visitor who is not a teacher must see their own door at a glance. They
  carry no chevron, so the primary stays the only key that looks as if it leads on.
- **Every entry carries `intent`** (`teach | host | learn`). The parameter is read by #6673, which
  owns its meaning: the copy on the door, the round trip through each sign-in channel and the
  first screen after registration. Until that ships, an unknown query parameter changes nothing:
  the door and `/practitioners` ignore it. Intent is a UX hint and grants no role.
- **«Увійти» leaves the hero and the closing block.** A returning user looks for sign-in in the
  header, where it stays (`LandingLayout`, hidden below 480px as before), and in the footer's
  Продукт cluster. The old note sent them there by name («Оберіть „Увійти“»). That sentence is
  gone because the button it pointed at is gone.
- ~~**The closing block (`lp-final`) repeats the primary and the two role entries**~~ — **removed (owner 2026-10-26, #8569):** the landing ends with the trust block, whose closing card («Почати безкоштовно», «Ціни») is the last call to action; two endings do not exist. Its keys `Home.FinalTitle`, `Home.FinalSub`, `Home.HeroPrimary`, `Home.RoleEntryLearn` and `Home.RoleEntryHost` went with it.
- **Header «Почати»** (REMOVED by #6704 — see *Landing and header pass*): it keeps §3's text key: take ink, no fill. The header nav row is outside §3a.
  Its weight goes 400 → 500 to match its siblings «Викладачі» and «Увійти» (`.lp-link`, 500).
  Before this it was the lightest item in a row where it is the call to action. Its destination is
  unchanged here; #6673 decides the header's intent.
- **Hit areas.** All three keys are at least 48px tall (§3a geometry). All three keep the shared `.lp-root` focus ring: `2px solid --take`,
  offset 2px.
- **Not changed here:** the H1 triptych (owner-approved, #4002), the lede and the promise line, and
  the footer. The content diet is #6674.
- **The footer's «Створити свою практику» carries `intent=teach` (#6670).** #6672 left the footer
  alone, so its register link stayed the one door on the page with no intent, and the door it
  opened said nothing about a practice. Its label names the teacher's action, so it takes the
  hero primary's destination (`/account/sign-in?intent=teach`). No visual change.
  «Увійти» beside it is a sign-in, not a registration, and carries none.

Keys removed with this change: `Home.LookingForTeacher`, `Home.BrowsePractitioners` (their only
caller was the #3599 line). `Home.CreateYourPractice` and `Home.SignIn` stay, because the footer
still uses them.

## First screen by the boards (#7688, D35 W20-01 / W20-07, D51-L1)

The first screen is `LandingHero` (1440) / `LandingPhoneHero` (390). It **supersedes the #4002 triptych and the #6672 hero
router for the first screen only** — D35 (2026-10-13) is the later ruling than #6670/#6693 (2026-09-30). The closing
block that kept the #6672 router was removed in #8569; the landing ends with the trust block's closing card.

| Element | Class | Source |
|---|---|---|
| Wordmark, centred, 84px phone / 150px from 768px | `.lp-hero-mark` (`FlowWordmark` Splash, height reached with `::deep`) | `FlowWordmark`, no triskelion |
| Slogan `h1`, 34px / 64px, 500 | `.lp-hero h1` | `Home.HeroTitle` «Твої знання. Твої люди. Твоя Довіра.» |
| Rule | `.lp-hero-rule` | 80px / 120px |
| Subtitle: two versions, one shown per width | `.lp-hero-lede-phone` / `.lp-hero-lede-desk` | `Home.HeroLedePhone(+Strong)` / `Home.HeroLede(+Strong)` — D51-L1 |
| Primary, the board's solid pill (#8453) → teacher registration | `.lp-btn-fill` | `Home.HeroStart` «Почати безкоштовно» (the #6693 note on the suffix is superseded by D35) |
| Second key, the board's outlined pill (#8453) → learn door | `.lp-btn-glass` | `Home.HeroFind` «Знайти заняття» → `/practitioners?intent=learn` |
| Three roles: rows on the phone, cards from 768px — a name, a line, «→» (phone) / «Для … →» (desktop); **no role caption** («знання / гостинність / допитливість» are off the boards, owner 2026-10-24) | `.lp-hero-roles` / `.lp-hero-role` | `Home.HeroRole{Teacher,Space,Student}{,Sub,Go}` — the lines are the boards': «Ведіть своїх учнів де завгодно» · «Наповнюйте зали й розклад» · «Знайдіть своє заняття й своїх людей» |

- The role rows lead to the role's own screen below (`#lp-role-teacher|space|student`, set on `.lrs`).
- The keys are the boards' pair (#8453); the §3a glass material is retired on the landing.
- **Built in #7688 layer 3/4:** the landing menu of the board (Викладачам · Просторам · Учням · Напрями · Можливості · Ціни) and
  the absence of the small wordmark above the first screen — both live in the shared `LandingLayout`; see *The public bar by the boards* below.

## The three role screens by the boards (#7688, D35 W20-02…04, owner 2026-10-24)

Under the first screen, three screens in the hero's order — `LandingTeacher` / `LandingSpace` / `LandingStudent` (1440) and
their `LandingPhone*` twins (390) — all the one component `LandingRoleScreen` (`Components/Shared`), each with the id its
hero row points at. **The owner removed the comparison «Як зараз → Як з FlowOS» on 2026-10-24**; in its place is «Що
відкривається» — six blocks of the role, in plain sentences. The words are the boards', verbatim, in `PublicResource` (uk;
en is a faithful rendering). The old role cards of the capability block (`lp-b3`) are gone: these screens say the same
things in the boards' words.

| Element | Class | Source |
|---|---|---|
| Eyebrow — the role only («Викладачам» / «Просторам» / «Учням»), 12px, 0.14em, `--take-ink` | `.lrs-eyebrow` | `Home.{Teacher,Space,Student}Eyebrow` |
| Promise heading, 32px phone / 54px from 768px, 600, display face | `.lrs-title` | `Home.…Title` |
| Paragraph, 14px phone / 18px from 768px | `.lrs-lede` | `Home.…Lede` |
| «Що відкривається», 12px / 13px, 2px rule | `.lrs-head` | `Home.RoleOpensHeading` |
| Six blocks: a glyph, a 15/17px title, a 13/14px text; one column on the phone, two from 768px | `.lrs-block` | `Home.…Block{1…6}{Title,Text}`, the glyph = the nearest of the product's own icons |
| «· незабаром» after the title — **teacher block 3 «Зал на годину» and space block 2 «Оренда вільних годин» only, at every width** | `.lrs-soon-mark` | `Home.RoleSoon` |
| One key, 48px, `--cta-fill` / `--cta-ink`, **from 768px** → the role's door (teacher / host registration, the catalogue) | `.lrs-action` | `Home.{Teacher,Space,Student}Cta` |
| Product screen in a 290×440 phone, **from 1024px**, `aria-hidden` — «Мої учні» / «Зал «Світло»» / «Сьогодні», sample names | `.lp-phone` | `Home.…Mock*` |

Numbers are the boards' own, measured on them (light theme, 390 and 1440): the blocks are two columns with a 32px gap from
768px, a block is a 26px glyph and 12px gap with 13px padding (22px glyph and 10px padding on the phone), the text sits 3px
(2px) under the title; from 1024px the screen is the board's 1312px (64px sides) with the blocks and a 300px column, gap 44.
`app.css` gives every `p`, `span` and heading a 1.35 line height and −0.01em tracking directly, which the boards do not
have, so each element of the screen sets its own. The space phone marks «повно» in the danger ink (`lp-phone-meta-full`).

**Where the code is not the board's:**

- The glyphs are the registry's nearest (`trust` for the shield, `schedule`, `membership`, `guide`, `website`, `collaboration`):
  the board draws a few of its own (a browser-code, a dollar circle, a swap pair).
- The landing's keys (`.lp-btn-fill`, `.lp-btn-glass`) are the boards' 14/700 pill since #8453, as the role screens' key is.
- Hall rental has **two live modes** (owner, 2026-10-25): a one-off booking of free hours is hourly (`RentalTerms`, DEC-228:
  a 30-minute step, the evening window), and a long arrangement («ведіть у нас по вівторках») is a `HostLease` (DEC-098):
  a temporary host role for a term, a fixed price per class. Nothing is derived from one to the other and nothing is
  migrated. The words «Зал на годину» / «Оренда вільних годин» describe the hourly mode and stay, marked «незабаром»
  until the product ships them; the hazard list below that says «погодинно» was false is out of date.

## Content diet (#6674) — four lines per role, manifesto below the steps

The external designer's verdict (#6670) was «забагато всього». Measured before anything was cut: the
capability block was 24 bullets, eight per role, and about three phone screens stood between the hero
and the first «навіщо». The inventory was re-run against `main` first, as #5616 did, and posted on
#6674 before a word was written. It found **two false claims live on the page**. Both leave with this
change:

- «Зал здається **погодинно**»: said of the lease alone it was false (a `HostLease` rate is a flat price per class,
  copied into each rent charge), but hourly rental is live as its own mode (`RentalTerms`, DEC-228), so since
  2026-10-25 the claim is true for a one-off booking and is worded as that.
- «…**відповідями** з Facebook і Instagram»: Messenger and Instagram are connected for *outbound
  notifications* only (`MessengerSettingsBody`). There is no inbox and no reply UI.

### Section order

hero → **the three role screens** (`lrs`, replacing `lp-b3`) → breadth (`lp-scope`) → steps → **why it exists** (`lp-barrier`)
→ FAQ → final CTA.

Copy pass 4 (#5709) left the manifesto's position open as an owner question. #6674's task text asks
for the move, following the #6670 review. It moves below the steps. A visitor meets what the product does, what it is for and how to start before its
philosophy. The steps are the last thing that asks for a decision, and the manifesto becomes the
answer for someone who has already decided to read on. **Zones:** the barrier keeps `lp-zone-raised`,
and the FAQ gives it up. Two raised sections in a row would read as one band, and this way the zones
still alternate (plain → raised → plain → deep at the bottom of the page).

### Line budget — per role: one lead, four lines

The #5616 rule stands, and every line is a claim about shipped code. What changes is the budget: the
lead plus **four** lines. The first line in each column carries the category words by which a
visitor recognises the product (**онлайн-запис, розклад, абонементи, клієнтська база**, Copy v3
item 1). Leads, essences, glyphs and the heading are unchanged.

| Role | Line (uk) | Shipped as |
|---|---|---|
| Учень | Викладачі й студії вашого міста — в одному розкладі | public directory + studio/teacher schedules |
| | Онлайн-запис у два дотики: ціну й деталі видно ще до входу | `Public/BookingPage.razor` (see the anonymous-booking hazard above) |
| | Заняття заповнене — стаєте в чергу й отримуєте місце, щойно воно звільниться | waitlist, `WaitlistPromotionOnCancellationHandler` (promotion is automatic) |
| | Пропонуєте викладачеві заняття у зручний день, а він підтверджує чи відхиляє | session interest #6233–#6237 (`ProposeSessionSheet`, `SessionInterestDetail`) |
| Викладач | Розклад із повторюваними заняттями — у залі, у студії чи за адресою на мапі | recurring series (`CreateSlotPage`); studio-less event with the address picker (`CreateVenuelessEventPage`, #6479/#6506) |
| | Запрошуєте учнів посиланням або QR-кодом, і ваша база учнів іде з вами | `InviteStudentPage` (#6652) |
| | Навчальні плани з кроками, за якими учень бачить свій поступ | `LearningPathEditor`, `EnrollmentDetail` (#6305/#6306) |
| | Оплата на місці — готівкою, терміналом ПриватБанку чи monobank Tap-to-Phone, без комісії платформи | `RecordPaymentSheet`; monobank Tap-to-Phone #6406 is an in-person rail, not Pro |
| Хост | Один розклад по всіх залах, дисциплінах і викладачах — своїх і запрошених | studio timetable, instructors + collaborations |
| | Абонементи, за якими відвідування списуються самі, щойно заняття закрито | `SealedVisitConsumptionAdapter` |
| | Клієнтська база із запрошеннями й нотатками | `ClientDetail`, `CrmClientDetail` |
| | Жодного платного просування й накручених рейтингів | ratified verbatim (#5709) |

Sign-in left the student column rather than being corrected. The hero note already says a phone
number is enough (`Home.HeroNote`), so a sign-in line only repeated it. Step 3 dropped «оплати» from
«працюють самі» for «списання абонементів». Payments that run by themselves are online card
payments, a paid-tariff feature, and the hazard rule forbids implying that without naming the tariff.

### Lines that left, kept here so they are not re-derived

They were cut for budget, not because they are false (except where marked). If a per-role page or a
fuller `/pricing` wants them, start from this list. **The corrected wording is the one to use.**

- Учень: disciplines of your interest (the scope section says it); online membership purchase (**Pro**: it is an online card payment, so name the tariff); notifications in Telegram / email / in-app with quiet hours; post-class private trust reflection (instrument card 2 says it); ~~sign-in through Telegram, Google or Facebook~~ (**stale**: the phone number is primary since #6510, and the rest are reserve channels).
- Викладач: a class, series or masterclass in a few steps; finding a hall and agreeing the rent inside the platform; schedule import (paste/CSV); two-way Google Calendar and a public schedule link to share; Telegram group announcements; own page and blog.
- Хост: hall rental with terms and rent tracking — by the hour for a one-off booking (`RentalTerms`), **a price per class** for a long arrangement (`HostLease`); online card payments on the paid tariff, in-person free; studio page with a blog, indexed; ~~Facebook/Instagram replies~~ (**false**: outbound notifications only).

**Open, not decided here:** where these lines live now. `/pricing` is a tariff comparison with its own
spec, not a feature list, and no per-role pages exist. One `/pricing` drift was found on the way and is
left for its own change: `Pricing.Free.Cap6` lists cash and the PrivatBank terminal but not monobank
Tap-to-Phone.

### Hazard list — re-derived against `main` @ d4b791658

This list supersedes the #5616 list above. The copy may **not** say:

- a shop, merch or checkout (a public `/s/{slug}/shop` catalogue exists, with no buy button)
- a student-facing map, "near me" or a radius (the only map is the teacher's address picker, and students see its coordinates nowhere)
- one-tap subscription to a studio calendar, or a personal calendar feed per student (the ICS feed is a public-schedule link the owner shares)
- that following a studio or teacher subscribes you to anything. Follow **is** shipped (#6668), but it feeds «Мої студії» and nothing else
- online card payments, or an online membership purchase, without naming the paid tariff
- **one** rental model: hourly (`RentalTerms`) and a per-class lease (`HostLease`) are both live, so say neither is the only one
- Facebook or Instagram **replies** or an inbox (outbound notifications only)
- that a confirmed session proposal becomes a class or a booking **by itself** — confirming leads the practitioner into the create form, prefilled from the request (#6769), and nothing is scheduled until they save it. What may be said: a proposal the practitioner has answered shows the session it became on the student's «Інтерес» row, and the student is notified (#6796)
- that a student enrols in a learning plan by themselves (the teacher or studio enrols them)
- a Viber integration (a profile link field)
- an "admin panel" or a "dashboard" (`/admin` is a redirect)
- ratings or reviews in any positive sense, or a trust *score* (INV-TRUST-008)
- that SMS is the sign-in channel everywhere. It is the primary key only where SMS is configured and otherwise falls back to Telegram, so the page says "a phone number", never "SMS"

**No longer hazards:** learning plans (they have Razor UI now) and studio follow (the button is shipped).

### Measured

Words are counted over every string the page body renders, from the hero through the final CTA, footer
excluded. Collapsed FAQ answers are included, so this is not the count the issue quoted (778,
rendered-visible).

| | before | after |
|---|---|---|
| capability lines | 24 | 12 |
| body strings rendered | 95 | 83 |
| words (uk) | 860 | 759 |
| sections | 7 | 7 |

The section count is unchanged on purpose. #6674 asked for a shorter block and a lower manifesto, not
for fewer sections. Whether scope or FAQ should go is a separate question.

## Uppercase labels (#5858) — one base class, three modifiers, and a canon line corrected

The landing had three uppercase labels giving three different answers to one question:

| | family | size | weight | tracking | colour |
|---|---|---|---|---|---|
| canon, `washi-tokens.md:138` | **serif** | 11px | 600 | 0.10em | — |
| `.lp-eyebrow` | `--num` | 13px | 600 | 0.08em | `--take-ink` |
| `.lp-instrument-label` | `--num` | 11px | 700 | 0.08em | `--take-ink` |
| `.lp-footer-group-title` | *(none declared)* | 11px | 600 | 0.08em | `--sumi-3` |

**The canon line was the stale party, not the code** — owner ruling. When every live consumer
diverges from canon in the SAME direction (all three on `--num`, none on serif), the canon is what to
suspect. Three reasons, hardest first: `--serif` has no Cyrillic of its own, so before #5855 a serif
label fell through to whatever serif the visitor's OS supplied; even after it, a serif at 11–13px in
dark theme with a ~1px stem either disappears or smears, and uppercase-with-tracking is the worst case
for a serif because the extra spacing pulls apart details that are already weak; and *role* — serif is
the brand voice, the grotesque is utility, a label is metadata. Move labels to serif and the role
split disappears.

### The distinction between the two labels never reached a screen

`.lp-eyebrow` asked for `600` and `.lp-instrument-label` for `700`. Zen Kaku Gothic Antique declares
**400/500/700 only**, and for a target above 500 CSS font matching searches upward first — so `600`
resolved to the **700** face and the two rendered **identically**. The issue's own table was
describing a hierarchy that existed only in the stylesheet. Weight is now `500` explicitly, which is
the first time the section label is actually lighter than the card label.

### The shape

```css
.lp-label        { font-family: var(--num); font-weight: 500; text-transform: uppercase;
                   letter-spacing: .08em; color: var(--take-ink); }
.lp-label--section { font-size: 13px; }              /* above an h2 */
.lp-label--card    { font-size: 12px; letter-spacing: .10em; }   /* above an h3 */
.lp-label--nav     { font-size: 12px; letter-spacing: .10em; color: var(--sumi-3); }
```

**The base class earns its place for a reason beyond tidiness.** The global
`p, span, h1..h4 { letter-spacing: -0.01em }` means any FUTURE uppercase label that forgets its own
tracking gets **negative** tracking on capitals — precisely backwards. A base class closes that for
good rather than relying on each author remembering.

**Two sizes, not one,** because the ratio to the heading each introduces says so: the section label is
0.38 of a 34px `h2`, the card label 0.71 of a 17px `h3`. On 13px the card label would be 0.87 — a
label competing with the thing it labels. The card label is 12px rather than the old 11px because 11
was a *symptom*: the triptych `h3` was only 15px. The healthy pair is 12/17, so `.lp-instrument h3`
moved to 17px in the same change — raising the heading is what makes 12px right.

The wider tracking on the smaller tier is optical, not decorative: uppercase Cyrillic needs more air
than Latin at 11–12px, because Ж, Щ and Ю are denser than Latin capitals and collide sooner.

### Two deviations from the ruling's own sketch, both deliberate

- **`--take-ink`, not `--take-hi`.** `--take-hi` is the hover tone and a fill/line value; `--take-ink`
  is the text-safe twin, which is what both live labels already used and what the ink-twin rule in
  `washi-tokens.md` prescribes for small coloured text. Using the hover tone for 12px uppercase would
  reopen exactly the contrast split #3590 closed.
- **`--sumi-3`, not `--ink-muted`.** `--ink-muted` does not exist in this codebase — grepped, zero
  occurrences. `--sumi-3` is the muted ink and is what the footer label already carried.

### Still open

The footer label was asked about as possibly a third, deliberate choice. Measured, it was not: its
rule declared no `font-family` at all and simply inherited the body's `--sans`, so nobody had chosen a
third font. It joins the other two on `--num` here. Whether `.lp-label--nav` should instead be treated
as a *nav group heading* rather than a section label — a different component, on `--sans` on purpose —
is left open, exactly as the ruling left it.

Separately: **`--num` is a misnomer for this use.** It is the utility register, not "the font for
numbers"; `--meta` would describe it. That rename touches other call sites and is its own decision.
## FAQ row interaction states (#5857)

A `<summary>` is natively focusable and keyboard-operable, so it is an interactive element and
component-canon §3's state set applies to it in full. The rows carried no `:hover`, no
`:focus-visible` and no `:active` rule at all. `mockup.html` draws only the resting row, so canon was
silent rather than contradicted — this records the decision so it stays settled.

| state | treatment |
|---|---|
| hover | `background: var(--key-press)`, inside `@media (hover: hover)` |
| focus-visible | `2px solid var(--take)`, `outline-offset: -2px` |
| active | `background: var(--key-press)` |

Two details are deliberate, not incidental:

- **The ring is drawn INWARD** (`outline-offset: -2px`), unlike the landing's `.lp-btn` ring, which
  sits 2px outside. A FAQ row is full-bleed between two hairlines with no gap to draw into; an
  outward ring traces over the neighbouring row's border and reads as though two rows were focused.
- **Hover is gated on `@media (hover: hover)` and the ring is not.** A touch device must not inherit
  a background that sticks after a tap; a focus ring has no such hazard, and it is the accessibility
  half of this change while hover is polish.

**A correction to the issue's own premise, which reported "no visible indication".** The row was not
drawing nothing: with no authored rule it fell back to Chrome's own `1px auto rgb(16,16,16)` ring.
The defect is that this is the BROWSER's ring rather than the product's, and it does not vary with
theme while the page's background does. After the fix a focused row reports the identical outline to
the `.lp-btn` beside it in each theme (`94,122,63` light / `136,165,95` dark) — which is what the
probe asserts, rather than the much weaker "an outline exists".

---

## Footer — company social accounts, and the marks that are NOT there (#5617)

The owner asked for two additions: the marks of Monobank, Hetzner and Cloudflare, and links to the
company's own LinkedIn / Facebook / Instagram (Threads and YouTube joined them in #11943).

### Social accounts — shipped, from configuration

They live in the **Контакти** cluster, because that cluster is what a visitor scans when they want a
human and these are another way to reach one. Each is rendered from `Public:Social`
(`PublicSocialLinksOptions`), never from literal markup — **#5194's rule**, which removed the literal
string "LiqPay" from this same footer because a hardcoded provider name becomes a false claim the
moment the provider changes. It changed within the month. An account can be renamed, moved or closed,
and a dead link in a footer is exactly the kind of thing nobody notices, because nobody clicks their
own footer.

**The three accounts, confirmed 2026-09-15 and shipped as defaults in `appsettings.json`** rather than
as per-stand env, because they are product facts identical on every stand and none of them is a secret —
they are public profiles:

| network | address | how it was established |
|---|---|---|
| LinkedIn | `linkedin.com/company/flowos-in-ua/` | supplied by the owner |
| Facebook | `facebook.com/flowos.in.ua` | opened the Page by its id (1337544506105100) in Meta Business Suite and followed the redirect to its vanity URL |
| Instagram | `instagram.com/flowos.in.ua` | **identified by content, not by a matching name**: the bio carries FlowOS's own copy verbatim — «Для тих, хто шукає знання, хто їх передає, і хто створює для цього простір» plus «Записи, розклад, оплати. 0% з твого доходу». A same-named account proves nothing; the copy does |

**Operational finding while looking them up, unrelated to the footer:** the Instagram account is **not
attached to the Meta business portfolio** — its Instagram-accounts list reads "No Instagram accounts
added". That matters beyond tidiness, because FlowOS ships Instagram DM support through the Meta
Messenger integration (`MessengerSurface.Instagram`), and that transport needs the account connected on
the Meta side. Raised rather than fixed: connecting it is an account action in Meta, not code.

**Threads and YouTube, added 2026-12-02 (#11943), switched on 2027-01-02 (#14106).** They shipped as empty
strings until the two accounts had posts; both have them now, and the owner approved the links. The addresses
are in `appsettings.json` beside the other three. The order on the boards (`LandingPhoneFooterContacts`,
`DeskLandingFooter`) is LinkedIn · Facebook · Instagram · Threads · YouTube, and
`PublicSocialLinksOptions.Configured` returns that order.

| network | address | how it was established |
|---|---|---|
| Threads | `threads.com/@flowos.in.ua` | supplied by the owner in #11943 as `threads.net`, which now redirects to `threads.com`; opens (200, 2027-01-02) |
| YouTube | `youtube.com/@FlowOS-Tube` | supplied by the owner in #11943; opens (200, 2027-01-02) |

**An unconfigured account renders nothing** — not a placeholder, not a "soon" tag. #4911 demoted this
footer's two dead links from `<a>` to non-interactive `<span>`, and #5096 deleted them outright, on the
reasoning that inside a **labelled cluster of destinations** a non-destination is worse than a 404: the
label promises its members are places you can go. A value that is not an absolute http(s) URL is
dropped for a sharper reason — a relative `href` resolves against our own host, producing a footer link
to a FlowOS page that does not exist.

### Infrastructure marks — deliberately not added, and this is the record so it is not re-asked

**Owner ruling, 2026-09-15: not important enough to pursue.** Asked whether rights were needed, he
answered that if so it is «не принципіально». So the Hetzner and Cloudflare marks are not added. This
ruling covers the plain-text «інфраструктура: Hetzner, Cloudflare» line from the earlier 2026-09-14
ruling too, not only the logos — **confirmed 2026-09-16 (#5726), because #5693 dropped the logos but
never settled the text line, and #5726 asked rather than guessed.** No infrastructure line, in any
form, renders in the footer. What was measured before the 09-15 ruling, kept here because the question
recurs:

- **Cloudflare's trademark policy requires written permission for its logo**, with one narrow exception
  — its own *web badges* ("protected and accelerated by Cloudflare"), used unaltered, from its press
  kit. That exception is exactly the footer case, so this one WAS available without asking. It is still
  not added, per the ruling.
- **Hetzner publishes no permissive policy**, so the default applies: permission needed.
- **A brand's NAME in word form is ordinary nominative use** and needs nobody's approval. That is why
  the social links above are text (`LinkedIn`, `Facebook`, `Instagram`) rather than icons — the same
  legal line, applied consistently, not a visual preference.

### The acquirer mark is a different case, and it is currently rendering nothing

`lp-footer-marks` is **not** decoration: #5021 added it because the acquirer *requires* its mark on any
site processing payments through it. #5194 then made the row read the CONFIGURED acquirer
(`PlatformBilling:Provider`) rather than always showing LiqPay.

**Measured 2026-09-15: production's acquirer is Monobank, no Monobank mark asset exists, and the row
therefore renders empty.** That is #5194 working as designed — better an absent mark than a false claim
that we process through LiqPay — but it means the obligation #5021 exists to satisfy is currently
unmet for the acquirer actually in use. Whether Monobank imposes the same requirement is a question for
the owner and the merchant agreement, not a code decision, so it is raised rather than guessed.

**Owner ruling, 2026-09-16 (#5726): no placeholder mark before an official asset exists.** The row
stays empty for Monobank until a real brand asset and its usage terms are obtained — this is the
status quo, now confirmed rather than open.

---

## Current implementation (#3976) — supersedes §3.2–§3.10 below for shipped sections; copy superseded by #4002 above

The blueprint under *FlowOS Landing Page & Public Website Blueprint* below is a **pre-launch,
pre-pivot** artifact (#328, predates the practitioner-first pivot #1410 the note at the bottom of
§3 already flags). It describes aspirational sections (tiered pricing table, analytics
instrumentation, SEO structured data, a "Request access" funnel) that were never built and are not
the current design intent. Kept for historical reference to feature/pricing/SEO ambitions, not as
a spec for the shipped page. The section list below IS what `Home.razor` renders, top to bottom,
current as of #3976.

**Framing conflict, resolved (#3976):** `docs/product/vision.md`'s one-line positioning ("the
professional platform for people who teach movement") predates
`docs/product/target-audience.md`, which explicitly rejects a profession-based audience in favour
of one defined by a *stance toward knowledge* — because that stance survives war and the
AI-driven devaluation of professions, while a profession does not. Per target-audience.md's own
stated precedence, that document governs; vision.md now carries a note pointing here.

1. **Hero** (`lp-hero`, unchanged by #3976) — eyebrow, three-line H1, lede, primary CTA
   (`.lp-btn-primary`, "Create your practice") + ghost CTA ("Sign in"), a quiet text link for a
   visitor looking for a teacher rather than hosting one (`/practitioners`, #3599). *Superseded by
   #6672:* one filled teacher key, a note, and two role entries (learn, host); see *Hero as an
   intent router (#6672)* above.
2. **Barrier / manifesto** (`lp-barrier`, **new #3976**) — distills
   `narrative-foundation-the-why.md`'s actual mechanism instead of leaving it implicit: prose on
   the left naming the barrier of distrust and the recurring "who is this for?" question; a
   vertical three-step "threshold" track on the right (reaches for knowledge → crosses the barrier
   of distrust → becomes someone's Teacher); a three-item instrument row naming visibility /
   feedback / circulation as what Довіра implements. Two columns ≥768px, stacked on mobile — the
   same responsive rule `lp-b3`/`lp-roles` already uses.
3. **Scope field** (`lp-scope`, **replaces** the `lp-feed` imitation feed panel, #5096; which had
   itself replaced the yoga-only 3D wheel in #3976) — the section's claim is *breadth*: "FlowOS
   doesn't ask what you teach." It is carried by an eyebrow, the heading's rhetorical five, the
   lede, and then a quiet full-measure **list of practices in running text** — no panel, no rows,
   no tabs, no avatars, nothing that looks interactive. See *Scope field (#5096)* below for the
   rule that governs what may illustrate this section.

   **Why the feed panel was deleted rather than repaired (#5096, owner-directed).** It was
   specified here as "a lightweight abstraction of the real `/me/feed` shape … so this section does
   not go stale when the real feed's UI changes." Both halves failed. It named a vocabulary the
   product does not have — `Home.FeedTabDiscover` rendered «Огляд» where the real Discover cell is
   «Досліджуй», `Home.FeedTabLatest` rendered «Останні» where `docs/ui/pages/me/feed/spec.md` states
   the scroll-back *is* «Історія» and "not a separate tab" — so a visitor met one vocabulary on the
   landing and a different one on their first authenticated screen. And it went stale exactly as
   predicted for a screenshot, because *abstracting* a UI is still imitating it: the real feed is a
   ring of cells above a vertical drum, not a tab bar over a table. It was also the only element on
   the page promising interactivity while giving none (three 11px words, no hover, the whole panel
   `aria-hidden="true"`), a 44%-of-container island (`max-width: 30rem` against a 1080px container)
   under a 40rem head, at `#f3ecdd` on `--paper` with a 0.67px border and no shadow.

### Scope field (#5096)

**The rule, and it is the point of this section: illustrate the section's claim with content the
product treats as OPEN, never with structure the product defines.** Structure — tabs, cells, row
anatomy, navigation — is the product's own vocabulary; a landing copy of it is wrong the day the
product moves, and wrong silently, because nothing builds the landing from the product's source.
An open field cannot go stale in that way, because the product never claimed the list was complete.

A discipline list satisfies the rule where the tab labels did not, and the difference is
structural, not stylistic: `DisciplineMastery` (`src/Modules/Practitioner/…/Mastery/DisciplineMastery.cs`)
keys mastery by a **free-text `string disciplineName`** the practitioner declares. There is no
discipline enum, no fixed vocabulary, and therefore nothing on the landing that can contradict the
product. Naming practices is naming user content; naming tabs was naming product structure.

- **Content.** ~23 practices spanning music, movement, martial arts, craft, intellectual and
  somatic disciplines, per target-audience.md's generalised "live transfer of practical knowledge
  requiring presence" — deliberately not yoga-only, and deliberately **not repeating the five the
  heading already names** (йога / скрипка / мова / гончарство / крав-мага). The field reads as the
  heading's sentence continuing past where the headline stopped, in a quieter register, and closes
  on an explicit open end («…і те, чого ми ще не бачили») so the list reads as an invitation rather
  than a menu. Two resx keys only — `Home.ScopeDisciplines` (a `|`-separated list, split at render)
  and `Home.ScopeOpenEnd` — not one key per item: #5096 deleted 36 `Home.Feed*` keys that existed
  because the previous block gave every fake row its own five, and per-item keys are how that
  happens again.
- **Structure.** A real `<ul>` — it *is* a list, so it announces as one — set inline
  (`li { display: inline }`) so it wraps like text. Separators are decorative `::after` middots,
  not content. No borders, no chips, no pills, no background: a bordered item reads as a tag
  someone can filter by, which would re-introduce the false affordance this change removes.
- **Measure.** The section now has **ONE** measure: `.lp-scope-head` and `.lp-scope-field` are both
  `max-width: 40rem`, replacing the 40rem-head / 30rem-panel split. *Correction to the originating
  review's finding 3, which reported "h2 full-width → lede 40rem → panel 30rem": the `h2` was never
  full-width — it sits inside `.lp-feed-head`, which was already capped at 40rem. There were two
  measures in that section, not three. The remedy is the same; the count was wrong.*
- **No `aria-hidden`.** The old panel hid itself from assistive tech because it was decorative
  fiction. The field is real, readable, indexable prose and is exposed normally.
4. **Roles** (`lp-b3`) — Host / Practitioner / Student value columns. (This is the
   "value per role" block §3's old wheel-era mockup already drew.) **Host and Teacher gained a 4th
   bullet each (#4400, owner-approved)** — Host: "Клієнтська база"; Teacher: "Розклад по всіх
   студіях, де ти співпрацюєш" — surfacing shipped-but-undocumented capabilities (CRM/client list,
   cross-studio schedule) verified live during the 24-25.08 QA session. Student column unchanged (3
   bullets). No layout law changed: `.lp-rl` is an unbounded flex column (`Home.razor.css`), so a
   4th row grows the column's height rather than breaking a fixed rhythm.
5. **Steps** (`lp-steps`, unchanged) — three-step setup flow ("Start in an afternoon").
6. **FAQ** (`lp-faq`, **new #3976**) — seven `<details>` accordion items: certification,
   discipline breadth, portability on leaving a studio, zero revenue cut, pricing/free tier, what
   Довіра is, data export/self-hosting licence. Native `<details>`/`<summary>` — no JS accordion
   component exists for public pages and one is not warranted for seven static items. First item
   open by default. **Self-hosting FAQ answer (#4534, correcting a wrong MIT claim):** the code
   will be Apache-2.0 licensed (the root LICENSE, per DEC-083) once the open-core release (#1080)
   ships — the repo is private today, so the answer states the licence in future tense rather than
   claiming self-hosting is available now.
7. ~~**Final CTA** (`lp-final`)~~ — **removed (owner 2026-10-26, #8569)**; the trust block's closing card ends the page (see *LandingTrust*).
8. **Footer** (`lp-footer`, links extended #3976) — existing links (Create your practice, Sign in,
   Practitioners, Bring to city, Privacy, Terms, cookie manager) plus four added #3976: Pricing, FAQ
   (`#faq` in-page anchor — real, not a placeholder), "Our thesis" and Open source. **Pricing is a
   real link as of #4151** — it points at `/pricing` ([spec](../pricing/spec.md)) and carries no
   `data-coming-soon`. "Our thesis" and Open source still have no page behind them. **#4911
   (corrects #3976):** a fragment `href` never 404s, but it still rendered as a real `<a class="lp-link">`
   — same typography, same hover affordance — so it read as a link that goes nowhere, which is worse
   than a 404 for a visitor checking whether the product is real. Both now render as a non-interactive
   `<span class="lp-link" data-coming-soon>` (no `href`, not focusable/clickable) carrying the same
   "soon" tag — the promise stays visible without pretending to be a destination. **Contacts added
   #4161** — it points at `/contacts` ([spec](../contacts/spec.md)), placed next to Privacy/Terms in
   the legal-link cluster since it carries the same seller-requisites content as `/pricing`'s
   disclosure block, on its own address. **Feedback added #4153** — it points at `/feedback`
   ([spec](../feedback/spec.md)), placed directly after Contacts: both are "how to reach us" links,
   Contacts being the legal/requisites address and Feedback the message-box for a bug report or
   suggestion. **Payment-provider trust marks added #5021** — a new row, above the copyright line,
   carrying the acquirer's own brand mark for whichever online payment rail(s) `IBillingProvider`
   actually integrates (today: LiqPay only); see §3.10 below.

   **Grouped and ordered (#5096, owner-directed).** The row had grown to 15 links in one flat
   `display: flex` nav measuring 1040×135px over two wrapped lines, with no grouping and no order —
   account actions, marketing pages, legal documents and a cookie button interleaved by the
   accident of which issue added them. It read unfinished. It is now **four labelled clusters** in a
   grid, in this order:

   | Cluster | Links, in order |
   |---|---|
   | **Продукт** | Створити свою практику · Увійти · Тарифи · Питання (`#lp-faq-title`) |
   | **Спільнота** | Практики · Привести FlowOS у своє місто |
   | **Правове** | Приватність · Умови · Оферта · Повернення коштів · Файли cookie |
   | **Контакти** | Контакти · Зворотний зв'язок |

   **EN labels of the footer (owner 2026-11-05, #7688):** the offer link reads «Public offer» and the refund link «Refunds» (the keys `Home.FooterOffer`, `Home.FooterRefunds`). The label names the document behind the link, so it is not «Terms»; the titles of the documents themselves (`Legal.Offer.Title`, `Legal.RefundPolicy.Title`) stay as they are. The Ukrainian footer keeps the document titles.

   The cookie manager sits in **Правове** rather than with the contact links: it is a consent
   control, and consent is the reason it exists (component-canon §12). *Контакти* is a two-item
   cluster on purpose — it is what a visitor scans for when they want a human, and burying it as
   items 6–7 of a seven-item legal list is the finding, not the fix.

   **The two `data-coming-soon` placeholders are REMOVED, not regrouped (#5096).** "Наша теза" and
   "Відкритий код" have had no destination since #3976. #4911 had already demoted them from `<a>` to
   non-interactive `<span>` because a link that goes nowhere reads worse than a 404 to a visitor
   checking whether the product is real — but that fix is not available twice. Inside a **labelled
   cluster of destinations**, a non-destination is worse than it was in an undifferentiated row: the
   label promises the cluster's members are places you can go. The footer now carries 13 links, all
   live. The promises they made are not lost — the open-source licence is already answered in the
   FAQ (item 7, Apache-2.0 per DEC-083), and both return as real links when their pages exist.

   **Brand area (#5096, superseded by #5194 below).** The wordmark keeps its place as the footer's
   first block and gains no tagline — the page above it has just made the argument, and a footer
   restating it is noise. The payment/acquirer marks row is described in full in "Payment-provider
   trust marks" below — as of #5194 it is gated on the CONFIGURED acquirer (`PlatformBilling:Provider`),
   not on which acquirers `IBillingProvider` merely integrates, and it can render empty when the
   configured acquirer has no brand asset wired.

**CTA treatment** — already the canon-compliant take-ink text key (component-canon §3), not a
filled button; this predates #3976 (#3513 fixed it) and #3976 makes no change here. *Superseded
2026-09-30:* the primary is now §3a's filled key (#6671 canon + mockup, #6672 code); the ghost key
is unchanged.

**Hierarchy legibility fix (#4738).** A community report on the shipped hero read the primary/ghost
pair as two unexplained, equal-weight options ("не зрозуміла різниця"). Two causes, both real:
1. **Copy** — nothing near the CTA pair said what "Створити свою практику" gives you (a personal,
   free practice — no studio required) or why a second button exists (you may already have an
   account). `Home.HeroNote`, which sits directly under the CTA pair, previously carried the
   data-export promise instead; that promise is unaffected — it already lives in the FAQ's export
   answer (`Home.FaqQ7`/`Home.FaqA7`, #3976 item 6) — so `Home.HeroNote` was
   repurposed to the CTA-pair explanation without dropping the claim from the page.
2. **Hierarchy** — component-canon §3 fixes primary/ghost distinction at **colour only** (normal
   weight, no bold/glow/fill/underline), which the mockup already drew this way (`.pk`/`.gk` both
   `font-weight:400`). Colour-only measured as too weak on a real device. §3 leaves one lever
   untouched: shape/size via an icon. The mockup already draws a leading icon on the primary key
   (`.cta .pk`); the shipped `Home.razor` never implemented one. Fixed by adding a **trailing**
   `chevron-right` `FlowIcon` (16px, decorative) to `.lp-btn-primary` only, in the hero (and, until
   #8569, the `lp-final` repeat) — the ghost key stays icon-less. `chevron-right` is chosen over the mockup's
   decorative play-triangle because it is already in the shared `FlowIcon` vocabulary (the same
   "leads somewhere" glyph `AssistRow`'s trailing chevron uses) and the play glyph has no
   equivalent there. This does not reopen §3 — no weight, fill, glow or colour change — it adds a
   visual element §3 never forbade.

**Localization** — all new copy goes through `PublicResource.resx` / `PublicResource.uk.resx`
under new `Home.Barrier*` / `Home.Scope*` (`Home.Feed*` until #5096) / `Home.Faq*` / footer-link
keys. The removed wheel section's keys (`Home.B2Eyebrow`/`Home.B2Title`/`Home.B2Body`/
`Home.B2Far1Ctx` … `Home.B2Far2Ess`, 14 keys total) are deleted from both files, not left orphaned
— and #5096 did the same for the 36 `Home.Feed*` keys plus `Home.OurThesis` / `Home.OpenSource` /
`Home.ComingSoon` / `Home.FooterNavLabel`, which its own footer change stranded.

---

# FlowOS Landing Page & Public Website Blueprint

**Trace IDs:** TRC-LANDING-001  
**Issue:** #328  
**Status:** Blueprint — implementation tasks to be derived from this document

> **Route behaviour (`/`):** The public landing page is served at `/` to anonymous
> visitors only. Authenticated users hitting `/` are redirected to the
> «Актуальне» (`/me/feed`, #6368; the workspace under #6318).
> See TRC-LANDING-UI-001 (#599).

> **Button convention alignment (#3513)** — `.lp-btn-primary`/`.lp-btn-ghost` (`Home.razor.css`) and the
> mockup's `.cta .pk`/`.cta .gk` used a filled bamboo-green pill for the primary CTA (`background:
> var(--take-dark)`, hover `box-shadow` glow) — a marketing-site convention that predates
> `component-canon.md §3 Buttons (NO fill)`: primary is take-coloured **text** at normal weight,
> distinguished from secondary purely by colour, no fill/glow/bold/underline, press = sunken tonal
> shift (§1). The rest of the product had already moved to text-only keys; the landing page's filled
> CTA was the one pattern that read as an older, different product. Both files now use `--take-ink`
> (primary) / `--sumi-2` (ghost) text with a shared `--key-press` tonal hover/press, no background fill.
> *Superseded for the primary 2026-09-30 (#6670/#6671):* `component-canon.md` §3a restores a fill on
> the landing's one primary, on `--take-glass` (= `--take-hi`, which holds AA for its label where
> `--take` does not), with a lightening hover and no glow. The ghost key keeps this note's treatment.
>
> **WCAG AA contrast fix (#3393)** — `.lp-eyebrow`, `.lp-btn-ghost`'s label, and `.lp-hero-note` used
> plain `--take`/`--sumi-3` at 3.6:1/2.96:1 on `--paper`, below the 4.5:1 floor this spec's own
> §Colour contrast row requires; `.lp-btn-primary`'s `--ink-on-take` on plain `--take` was 3.7:1.
> Re-pointed to `--take-ink`/`--sumi-2`/`--take-dark` (see `docs/ui/design-tokens.md`) — same washi
> palette, darker tier. The decorative `.lp-b2-wheel` (`aria-hidden="true"`, blurred/faded near/far
> event cards) stays as-is: its blur/opacity make the near/far text illegible by design, and the
> section's real content is the adjacent, non-hidden heading — `AccessibilityTests.cs` excludes it
> from the automated scan rather than force a contrast value that would defeat the depth effect.

---

## 1. Product Positioning and Value Proposition

**One-liner:** FlowOS is the studio management platform for yoga and wellness professionals who want less admin and more impact.

**Value proposition (long form):**  
FlowOS replaces the patchwork of tools that studio owners use today — booking systems, payment processors, spreadsheets, and chat threads — with a single coherent platform. It is multi-tenant, privacy-respecting, and built for studios that range from solo practitioners to multi-location operations.

**Differentiators to surface on the landing page:**
- Purpose-built for wellness studios (yoga, pilates, massage, fitness) — not a generic SaaS template
- Studio-owned data with no lock-in
- Integrated booking, payments, membership, and communication in one platform
- Gamification layer that drives student retention and community

---

## 2. Target Audience

| Segment | Description | Primary pain |
|---------|-------------|-------------|
| Studio owner / operator | Runs 1–5 locations, 50–500 students | Admin overload, scattered tools |
| Solo practitioner | Independent teacher, own scheduling | Cost and complexity of enterprise tools |
| Multi-location group | Growing brand, 5+ locations | Consistency and reporting across sites |

Primary persona on the landing page: **Studio owner / operator**.

---

## 3. Page Structure

### 3.1 Navigation (sticky) — **not this page's, and not in this page's markup**

`LandingLayout` renders the sticky banner for every public page, `/` included: wordmark → `/`,
**Викладачі** directly after the wordmark (#6836 — supersedes #6730, which had moved it to the right edge), and on the right the language switcher, the theme toggle and ONE icon key — a take-coloured **log-in** icon for anonymous visitors, a take-coloured **home** icon for signed-in ones — always the rightmost thing in the bar (#6836; «Почати» is gone, #6704)
(#3612, owner ruling 2026-08-05; page-canon.md → *Layout-selection matrix*).

**Header controls (#6693, owner review 2026-09-30).** The end of the bar carries the language switcher
in its `Separated` form (`EN | UA`, both languages visible, the active one emphasised) and, beside it,
the theme toggle (`data-theme-toggle`, moon in light / sun in dark). Both are the auth funnel's static-SSR
controls (`AuthLangTheme`, no circuit), so they work signed out and persist (cookie + localStorage). The
one-badge cycle «UA» read as a label, not a control, which is why the public bar does not use it. At 390px
the row keeps every item and shrinks gaps first; nothing wraps or scrolls sideways.

**Dark glass (#6693).** `--key-glass` in dark is `rgba(238,229,211,.16)`, hover `.24` (was .065 / .10,
which is invisible over `--paper` #181712, so the role entries read as text links). `Home.razor` renders no
header of its own; it starts at the hero. Change the bar in the layout, never here.

The row this section used to specify (Features · Pricing · For Studios · Login + a "Request access"
CTA) never matched the shipped page and is retired with it.

### 3.2 Hero Section

| Element | Content guidance |
|---------|-----------------|
| Headline | Lead with student outcome, not feature list. Example: "Your studio. Fully managed." |
| Sub-headline | 1–2 sentences on what FlowOS does and for whom |
| Primary CTA | "Request early access" → email capture or sign-up form |
| Secondary CTA | "See how it works" → scroll to Features or short demo video |
| Hero visual | Product screenshot or illustration — booking calendar or dashboard |

### 3.3 Social Proof Bar

A narrow strip below the hero containing:
- Studio count or waitlist count (or placeholder if pre-launch)
- 2–3 short testimonial pull-quotes
- Trust logos if applicable (certifications, press)

### 3.4 Problem Statement Section

Short narrative section (~3 sentences) that names the pain: studios are managing too many disconnected tools. This anchors the value proposition before listing features.

### 3.5 Feature Sections

Each feature section has: headline · 2–3 sentence description · supporting visual (screenshot or icon).

| Feature | Headline guidance |
|---------|------------------|
| Booking & scheduling | "Classes fill themselves" |
| Memberships & payments | "Recurring revenue on autopilot" |
| Student communication | "Meet students where they are — app, web, or Telegram" |
| Gamification & retention | "Turn casual visitors into loyal regulars" |
| Analytics & reporting | "Know your studio at a glance" |
| Multi-location | "One platform, every location" |

### 3.6 Use-Case Sections

Three scenario-based sections targeting specific personas or workflows:

1. **For the solo teacher** — scheduling and payments without enterprise complexity
2. **For the growing studio** — multi-location consistency and reporting
3. **For student retention** — gamification, challenges, and community features

Each section: short headline + 2–3 sentences + inline CTA.

### 3.7 Pricing / Access Section

Pre-launch posture: no public pricing. Show a "Request access" form with email capture.

Post-launch: tiered pricing table.

| Tier | Target | Indicative scope |
|------|--------|-----------------|
| Starter | Solo practitioner | 1 location, up to 200 students |
| Studio | Growing studio | Up to 5 locations, unlimited students |
| Enterprise | Multi-location group | Custom SLA, dedicated support |

**Note:** Exact pricing is out of scope for this blueprint. Pricing section structure must accommodate both pre-launch (request form) and post-launch (pricing table) states.

### 3.8 FAQ Section

Minimum FAQ entries:

| Question | Answer guidance |
|----------|----------------|
| Is FlowOS only for yoga studios? | No — any wellness studio type |
| What happens to my existing data? | Migration support available |
| Is there a free trial? | Describe early-access or trial offering |
| How is my student data protected? | Privacy-first, no third-party data sales |
| Does it work on mobile? | Responsive web + progressive web app |

### 3.9 Trust, Security, and Privacy Section

Required messaging:
- Data is tenant-owned; FlowOS does not sell or share student data
- Hosting region (e.g., EU-hosted option for GDPR)
- SOC 2 / ISO 27001 (if/when applicable — placeholder acceptable pre-certification)
- GDPR and data subject rights
- Link to Privacy Policy and Terms of Service

### 3.10 Footer

| Column | Contents |
|--------|----------|
| Product | Features · Pricing · Changelog · Status |
| Company | About · Blog · Careers · Contact |
| Legal | Privacy Policy · Terms of Service · Cookie Policy |
| Social | Twitter/X · LinkedIn · Instagram |
| Newsletter | Email capture for product updates |

Footer must include copyright notice and current year (auto-updated).

**Cookie-settings re-entry (#3340).** The footer carries a quiet «Налаштування cookie» / "Cookie
settings" link that re-opens the consent manager (`component-canon.md` §12, `components/CookieConsent/`).
It is a `<button data-cc-open>` styled as a footer link, not a nav href — `consent.js` binds it via a
delegated listener (CSP-safe). Distinct from the "Cookie Policy" legal-doc link above: this changes
the choice, that explains it. It is the public counterpart of the authenticated Приватність settings
row; both call `window.flowosConsent.open()`.

**Legal access points (#3540, extended #4160).** The footer carries «Політика приватності» and «Умови
користування» links to `/privacy` and `/terms`, plus «Публічна оферта» / «Політика повернення
коштів» links to `/offer` / `/refund-policy` — `blueprints/privacy-consent-legal-ux.md` →
*Legal Access Points*:
"Public footer and the account area link to the current Terms and Privacy Policy." Until a universal
public footer exists (it does not — the app shell is footer-less, `components/CookieConsent/spec.md`
records the same gap for its own re-entry point), this footer and the auth screen's consent line are
the only two entry points. Note the distinction the cookie note below already draws: these two links
**explain** the policy; the cookie-settings button **changes** a choice.

**Locale-density entry point (#2635).** The footer also carries a single, deliberately *secondary* link — «Нас немає у вашому місті?» / "Not in your city yet?" → `/bring-flowos` — to the public locale-density conversion form (`docs/ui/components/ConversionForm/`). It must stay quiet and never compete with the practitioner-first primary CTA: a person whose city already has density *uses* FlowOS (that is the real conversion, #1410); this link is only for the person whose locale has none yet. It is NOT the retired «request access» motion.

**Payment-provider trust marks (#5021, config-gated since #5194).** A fourth footer region
(`lp-footer-marks`), between the link list and the copyright line: the acquirer's own brand mark(s)
for whichever online payment rail(s) the platform actually has wired in `IBillingProvider`. Not
decorative — LiqPay's own merchant requirements (`liqpay.ua/information/requirements`, req #9) and
Article 7 of the Ukrainian e-commerce law require this, the same class of obligation as the
seller-requisites and legal-document links already in this footer (#4160/#4161).

- **Placement**: its own row directly above `lp-copy` — proximity to the legal/seller-info links
  above it (same "things an acquirer's review checks" cluster), not mixed into the product-link list
  (a payment mark is not a navigation destination).
- **Content**: the provider's own logo asset (SVG, from the provider's brand book), wrapped in a
  link to the provider's own site per their brand-book usage terms, `alt` text naming the provider —
  never a bare decorative image.
- **Scope is the CONFIGURED acquirer, not every integrated one.** Since #5031 the acquirer platform
  billing actually runs through is chosen by `PlatformBilling:Provider` (ADR-0020), and since the
  owner's 2026-09-05 ruling (#5162) that is Monobank on stands so configured — LiqPay's merchant was
  refused activation. `Home.razor` reads `IOptions<PlatformBillingOptions>.Value.Provider` and renders
  the LiqPay mark **only** when it case-insensitively matches `liqpay` — case-insensitively because the
  page trusts only the ADR-0020 selection's documented contract (any registered name, compared
  case-insensitively), not the incidental fact that `PlatformBillingProviderServiceCollectionExtensions`
  currently writes the canonically-cased name back into the bound options; a page that assumed the
  latter would silently start failing this comparison if that internal detail ever changed. **No
  Monobank brand asset exists in this repo yet** — obtaining one and its brand-book usage terms is the
  owner's/legal's call (ADR-0020, "removing it and replacing it carry different obligations"), not a
  code decision — so a stand configured for Monobank renders **no mark** rather than a false LiqPay
  claim, per this bug's own expected behavior. **This leaves a stand actually billing through Monobank
  showing no acquirer trust mark at all, even though the same merchant-requirement/Article-7 obligation
  cited above still applies to whichever acquirer is live — an open compliance gap, tracked as a
  follow-up once a Monobank brand asset and usage terms are obtained, not resolved by this fix.** Adding
  a Monobank (or future acquirer) mark is that follow-up; the row is written to hold more than one mark
  in integration order, it is simply empty until then.
- **Visual weight**: quiet — same size class as the wordmark in this footer, not a marketing badge.
  The shipped LiqPay asset's fixed mid-gray fill (`#4B4C4B`) is not theme-swapped; verified legible in
  both light and dark theme by screenshot rather than assumed, since LiqPay's brand book only
  recommends (does not require) a separate monochrome variant for dark backgrounds.

> **Note — this page spec predates the practitioner-first pivot (#1410).** §4 below still describes «Request access» CTAs pointing to a single lead form; the shipped landing (`Home.razor`) leads with "Create your practice" (the free practitioner kernel) instead. Treat §4 as historical until this spec is reconciled; the footer entry point above is the current, correct placement for the conversion form.

---

## 4. Calls to Action

| Location | Primary CTA | Secondary CTA |
|----------|-------------|---------------|
| Navigation | Request access | Login |
| Hero | Request early access | See how it works |
| Feature sections | — | Start free trial (post-launch) |
| Use-case sections | Request access | — |
| Pricing / access section | Request access / Get started | Contact sales |
| Footer | Sign up for updates | — |

All CTAs point to a single conversion form (email capture pre-launch, sign-up flow post-launch). No CTA should dead-end.

---

## 5. SEO Baseline Requirements

| Requirement | Detail |
|-------------|--------|
| Title tag | `FlowOS — Studio Management for Yoga & Wellness` (≤60 chars) |
| Meta description | 140–160 character summary of value proposition |
| H1 | One per page, matches hero headline |
| H2/H3 hierarchy | Section headings must follow logical nesting |
| Canonical URL | `https://flowos.io/` |
| Open Graph tags | `og:title`, `og:description`, `og:image` — the default platform share card, `/brand/og-default.png` (1200×630). **Not a product screenshot** (#4858): the landing sells a relationship, not a UI, and a screenshot of a feed dates the moment the feed is restyled. The card is washi `--paper` with the real `FlowWordmark` mono mark, the landing's own `twitter:description` slogan set in Zen Old Mincho, and the domain. Its HTML source and render command live in the marketing repo (`04-assets/produced/og-default.source.html`), so copy and role variants are re-rendered there rather than edited as code. |
| Twitter Card | `summary_large_image` |
| Structured data | `Organization` schema at minimum; `SoftwareApplication` if appropriate |
| Sitemap | `/sitemap.xml` — landing page + blog + docs |
| robots.txt | Allow all; block `/api/` and `/internal/` paths |
| Page speed | Core Web Vitals: LCP < 2.5 s, CLS < 0.1, INP < 200 ms |
| Lang attribute | `<html lang="en">` |

---

## 6. Analytics and Conversion Tracking

### Events to track

| Event | Trigger | Properties |
|-------|---------|-----------|
| `page_viewed` | Landing page load | `source`, `medium`, `campaign` |
| `cta_clicked` | Any CTA button click | `cta_label`, `section`, `position` |
| `form_started` | First field focus in sign-up/access form | `form_id` |
| `form_submitted` | Successful form submission | `form_id`, `email_domain` |
| `section_viewed` | 50% of a page section enters viewport | `section_name` |
| `pricing_viewed` | Pricing section enters viewport | — |
| `faq_expanded` | FAQ item opened | `question_id` |
| `video_played` | Demo video play button clicked | `video_id` |

### Analytics stack requirements

- Event-based analytics (e.g., PostHog, Plausible, or equivalent privacy-respecting tool — avoid GA4 as primary)
- Cookieless tracking mode available for GDPR regions
- Conversion goal: form submission → `form_submitted` event
- UTM parameter passthrough to sign-up flow

---

## 7. Responsive and Accessibility Requirements

### Responsive

| Breakpoint | Behavior |
|-----------|---------|
| Mobile (< 640 px) | Single-column layout; nav collapses to hamburger menu; hero CTA full-width |
| Tablet (640–1024 px) | Two-column feature cards; nav may remain full |
| Desktop (> 1024 px) | Full layout as designed |

Images must use `srcset` with WebP format and appropriate sizes.

### Accessibility

| Requirement | Standard |
|-------------|---------|
| WCAG compliance | WCAG 2.1 AA minimum |
| Colour contrast | 4.5:1 for normal text; 3:1 for large text |
| Keyboard navigation | All interactive elements reachable and operable via keyboard |
| Focus indicators | Visible focus ring on all interactive elements |
| Screen reader | All images have meaningful `alt` text; decorative images use `alt=""` |
| Motion | Respect `prefers-reduced-motion` for animations |
| Form labels | All form inputs have associated `<label>` elements |
| Heading hierarchy | No skipped heading levels |
| Link text | Descriptive link text — no "click here" |

---

## 8. Derived Implementation Tasks

The following tasks can be opened once this blueprint is approved:

| # | Title | Scope |
|---|-------|-------|
| T-1 | Implement landing page shell and navigation | HTML/CSS/framework skeleton, nav component, sticky behaviour |
| T-2 | Implement hero section with CTA form | Hero layout, email capture form, form validation |
| T-3 | Implement feature and use-case sections | Content sections, visuals, responsive grid |
| T-4 | Implement pricing / access section | Pre-launch form state; post-launch pricing table structure |
| T-5 | Implement FAQ section | Accordion component, content |
| T-6 | Implement trust / privacy section | Copy, links to policy pages |
| T-7 | Implement footer | Link columns, newsletter capture, copyright |
| T-8 | SEO metadata and structured data | Meta tags, OG tags, schema.org, sitemap, robots.txt |
| T-9 | Analytics instrumentation | Event tracking integration, UTM passthrough |
| T-10 | Responsive QA and accessibility audit | Cross-breakpoint testing, WCAG 2.1 AA audit |

## Landing and header pass after owner review (#6704)

Owner review of the landing on staging, 2026-09-30. Nine changes, mockup first; the header is
`LandingLayout`'s, not this page's.

**Header** — SUPERSEDED by *Header: icon keys (#6836)* below: the order, the «Увійти» / «У застосунок» text keys and the
compact rules that used to stand here are replaced there. What survives from this pass is «Почати» being removed (the
hero's «Почати викладати» is the one sign-up door) and the «Викладачі» key's look:
- **Викладачі is the highlighted key**: take-ink text on a `--take-lo` wash, 8px radius, **an even 8px of
  inner padding on all four sides** (#6730), and a 44px hit area carried by an invisible `::after`, not by the wash.
  It is a navigation key, not a §3a fill: the landing's one filled primary stays the hero's.
- **Language divider**: `.flow-lang-sep` was `--sumi-4` at `opacity: .55`. `--sumi-4` is documented as
  not a text colour at any size and in dark it is #504a3e on a near-black paper, so the `|` vanished in
  both themes. It is now `--sumi-3` with no opacity (the AA ink of the secondary scale).

**Hero** — the note «Без студії й без комісії платформи. Для входу досить номера телефону.»
(`Home.HeroNote`) is removed. The free / no-commission claim stays in the FAQ (`Home.FaqA4`/`FaqA5`)
and in «Почати безкоштовно» in the final block. The space freed under the CTA pair also brings
«FlowOS пропонує» closer: the hero's bottom padding and the `lp-b3` top padding are reduced (measured
values in the PR).

**Scope** — the owner rewrote the section (see *Owner copy rewrite* below): «Крав-мага» and the earlier «Карате» are both out of `Home.ScopeTitle`, which is now «Йога. Скрипка. Мови. Гончарство. Усе, що передається особисто.». No discipline is added to the taxonomy.

**Steps** — the body text sits to the RIGHT of the number, on the number's level, not under it: a
two-column grid (`auto 1fr`) with the number spanning the title and the body. Same at 390px and 1440px;
at desktop the three steps stay three columns.

**Instruments** — the three titles («Вас видно за справами», «Чесно, бо не напоказ», «Довіра йде за
вами») are removed; label and body stay. `Home.BarrierInstrument{1,2,3}Title` are deleted with their
`<h3>`.

### Owner copy rewrite (#6704, 2026-09-30)

The owner edited the landing's copy in the markdown export of `PublicResource.uk.resx` and asked for it to be applied. Applied to **uk only**; `PublicResource.resx` (en) keeps its previous wording and is now out of step with uk until it is translated (open item).

**Removed from the page** (key, markup and dead CSS go together): `Home.HeroLede` (the paragraph under the H1; `.lp-lede`), `Home.HeroPromise` (`.lp-hero-promise`), `Home.BarrierEyebrow`, and two FAQ items: «Що станеться з моїми учнями, якщо я піду зі студії?» (`Home.FaqQ3/A3`) and «Чи можу я забрати свої дані?» (`Home.FaqQ7/A7`). The FAQ is five items; the data-export promise no longer appears on the landing (it lives in Settings → Приватність).

**FAQ keys keep their meaning:** percent = `FaqQ4`, free = `FaqQ5` (the licence test reads `FaqA5`), «Яка роль Довіри в інструменті?» = `FaqQ6`.

**Reworded:** page title and meta descriptions, copyright, the host entry («Маю простір для навчання»), steps 1–3, final sub-line, the barrier title, three paragraphs, six step labels/subs, three instrument bodies, FAQ 1/2/percent/trust, the B3 role lines (student points 2–4, teacher points 1–3, two leads), the scope eyebrow, title and body.

**Instrument titles** — the owner's file carries reworded titles for the three instrument cards that #6704 had removed. Until the owner says otherwise they stay removed.

**Claim to verify before production:** FAQ «Яка роль Довіри» says a trust record «неможливо видалити чи змінити». `docs/product/trust-mechanism-spec.md` describes the ledger as append-only, but the blueprint marks its go-live as gated. The owner kept the sentence as written.

**Spelling/punctuation fixed on the way in** (15 edits: бачиті, начання, соціальніми, double spaces, «де би» → «де б», the commas around «та», «Чи потрібен свідоцтво/диплом/сертифікат?» → «Чи потрібні свідоцтво, диплом чи сертифікат?», the missing «?» and final full stops, and the sentence in `BarrierBody3` whose cases did not agree). Listed in the PR.

## Landing mobile fixes (#6718) — the header fits at 360px, the two role entries share one row

Owner review on a phone, 2026-09-30. Two defects, both measured at 390/375/360/340/320px before a line was written.

**Header overflow.** At 360px (the commonest Android width) the bar's content ended at 368px — 8px outside the
viewport. The document's own `scrollWidth` read 360 because the excess is clipped, not scrolled (#3589's lesson),
which is why no overflow check on the page caught it; the measurement that does is the last child's `right` edge
against `innerWidth`. The compact row (8px padding, 4–6px gaps, a slimmer «Викладачі» key) started at 359px and
therefore skipped 360–374px. It now starts at **374px**: at 375px and wider the normal row already fits (368 ≤ 375).
Nothing is hidden at any width — «Увійти» stays (#6704). 320px is the supported floor; below it the row is not
guaranteed.

**Role entries in one row.** The two glass keys («Шукаю, у кого вчитися» / «Маю простір для навчання») are
230px + 261px wide on one line, so at phone width they stacked. Below **600px** they are one row:
`flex: 1 1 0` each, `min-width: 0`, centred text that may wrap to two lines, `--text-md`, 10px × 12px padding,
8px between them. The 48px key height (§3a) and therefore the 44px hit area are kept; a two-line label makes the key
taller, never shorter. From 600px up they keep their natural width side by side as before. The same class is used in
the final block, so both rows change together.

## Header: icon keys (#6836) — «Викладачі» after the wordmark, sign-in and home as icons

> **Superseded by *The public bar by the boards (#7688)* (owner 2026-10-26):** «Викладачі» and the theme switch left the bar; «Увійти» is the boards' outlined text pill. The signed-in key stays the home icon.

Owner request and rulings, 2026-10-02. **This supersedes #6730's placement** (the two navigation keys together at the
right edge) and the header order and text keys of #6704; the header is `LandingLayout`'s, one layout for `/`, `/p/*`,
`/practitioners`, `/pricing` and the booking pages.

**Order, left to right:** wordmark · **Викладачі** · *(space)* · language switcher · theme toggle · **icon key**.
- **«Викладачі»** sits directly after the wordmark, same look as before (take-ink on a `--take-lo` wash, 8px radius,
  44px hit area on an invisible `::after`). Signed in or not, it is always shown: the old rule *«below 360px Викладачі
  yields when signed in»* is retired, because it existed only to make room for the long text key «У застосунок».
- **The icon key is ALWAYS the rightmost thing in the bar** (owner ruling (b)). Anonymous: a **log-in** glyph →
  `/account/sign-in`. Signed in: a **home** glyph → `/me/feed`, always (owner ruling (c); #6696). Same slot, same
  size, so the right group is the same width in both states.
- **Icon only, no visible label** (owner ruling (a)). The accessible name stays: `aria-label` = the existing
  `PublicHeader.SignIn` / `PublicHeader.OpenApp` string (also as `title` for pointer hover); the glyph itself is
  `Decorative`, so the name is announced once.
- **Colour and size:** the glyph is `--take-ink` (the take colour at AA on paper), 22px, inside a **44×44px** key — the
  square is the hit area (§1). Hover / press washes it with `--take-lo`; `:focus-visible` is a 2px `--take` outline at
  2px offset. It is a navigation key, not a §3a fill.
- **Glyphs:** `home` and `log-in` are added to `FlowIcon` (see its spec → Discrepancies/backlog). `exit_to_app` was not
  borrowed: it is an open bracket and reads as leaving.

**Fit, re-measured.** The text keys were the whole reason the bar needed compact modes (#6704/#6718/#6730). The right
group is now language · theme · a 44px square in every state, so one compact row replaces the two: from 480px down the
row sheds padding to 8px (**→ 12px since #6961**, *Header: right-edge breathing room* below) and gaps to 4–6px and «Викладачі» drops to `--text-sm`; below 340px padding is 6px and the
gaps 2–4px. Nothing is hidden at any width. Verified by the last child's right edge against `innerWidth` (the #6718
lesson: `scrollWidth` reads the viewport width when the excess is clipped), at 390/375/360/340/320px, both themes, uk and
en, signed in and signed out.

Measured 2026-10-02 (dev server, headless Chrome; the key is 44×44 at every width, glyph `--take-ink`, rgb(73,94,48) light /
rgb(149,175,113) dark): the last child's right edge is **382 / 367 / 352 / 332 / 314px** at 390 / 375 / 360 / 340 / 320px — always
`innerWidth` minus the row's padding, i.e. inside the viewport with 8px (6px below 340) to spare, and the same signed in and out.
At 320px «Викладачі» ends at 164px and the key starts at 270px, so 100px+ of slack remains; the old signed-in row overflowed by
8–28px below 360px. Order verified by `getBoundingClientRect` (wordmark < Викладачі < key) on `/` and `/practitioners`,
anonymous (uk and en, both themes, all five widths + 1440) and signed in (`/practitioners`, uk both themes all widths; en at
390/375). Signed in, `/` redirects to `/me/feed`, so the landing header is seen signed in only on the other public pages. Real
taps: the log-in key reached `/account/sign-in`, the home key reached `/me/feed`.

### Header: one grid for the right group (#6883)

> **Superseded by *The public bar by the boards (#7688)*** for the bar's content; the 44px hit-area rule still holds for the icon key and the ☰ button.

Owner request, 2026-10-02: the controls on the right of the bar looked unequal in size, height and spacing. Measured before (dev server, `getBoundingClientRect`, 390px and 1440px, both themes): language pair 19px tall, 13px text; theme toggle a 32×32 round button, 20px glyph, `--sumi`; entry key 44×44, 8px radius, 22px glyph, `--take-ink`; the gap between the theme toggle and the key was 14px at 1440px against 10px between language and theme.

The three now share one grid — **44px-tall boxes, 22px glyphs, 8px radius, `--take-ink` glyphs, a uniform 4px gap** (2px below 340px). The theme toggle takes the key's look (hover/press `--take-lo`); the language pair stays text (active `--sumi`, other `--sumi-2`) with each option stretched to 44px tall and 6px of side padding (4px below 340px). The `::after` overlay that carried the toggle's hit area is dropped in this variant — the box is the hit area. `.lp-nav-key` no longer shrinks (`flex-shrink: 0`): at 320px it was squeezed to 40.8px. Component detail: `components/AuthLangTheme/spec.md`.

Measured after: last child's right edge 382 / 352 / 332 / 314 / 1235px at 390 / 360 / 340 / 320 / 1440px; every box 44px tall.

### Header: right-edge breathing room (#6961)

Owner report, 2026-10-04: on a phone the rightmost icon key «almost bumps into the right edge and looks
raised relative to the language and theme controls». Re-measured first (dev server, headless Chrome,
anonymous `/`, 390px, both themes, `getBoundingClientRect`): the three right-group controls are already
vertically centred on one line — EN/UA, the theme toggle and the key all report `cy = 32` in the 64px bar,
and the `log-in` / `moon` glyphs are each centred at y12 in their 24 viewBox — so **«raised» is not a layout
or artwork offset and nothing moves vertically for it.** The edge, though, was real: under #6836/#6883 the
bar's padding shed to **8px** at ≤480px, so the key's 44px box sat only 8px from the screen edge — tight for
a tap target at the very edge of a phone.

The bar padding therefore goes **8px → 12px from 360px up** (supersedes the `0 8px` figure in #6836's
*Fit, re-measured* and #6883 above for 360–480px). Symmetric, so the wordmark gains the same 12px on the
left and the bar stays balanced. **Below 360px it stays 8px** (a new `@media (max-width: 359px)` rule): at
340px the 12px padding squeezed «Викладачі» to ~3px from the language switcher, so fit wins over the extra
breathing room on the narrowest phones; the ≤339px `6px` compact rule is unchanged.

Measured after (headless Chrome, both themes, anonymous, `getBoundingClientRect`): last child's right edge
**378 / 363 / 348 / 332px** at 390 / 375 / 360 / 340px — a **12px** edge gap at 390/375/360 (glyph ~23px),
and #6836's **8px** retained at 340px (where the two groups now clear each other by 7.5px, up from 2.7px at
12px). Every box is still 44px tall and every right-group control reports `cy = 32` (EN/UA, theme, key on one
line) — so «raised» was already false and nothing moved vertically.

## Copy v4 (D35, DEC-307…DEC-309) — the landing by the pain of each role

> **Owner 2026-10-13, spec-first (D35-C9).** This section is written **before** the markup changes and supersedes the hero of «Copy v3 (#5616)» and the role columns of #6704; the rest of the page contract stands.

| Screen | Content |
|---|---|
| W20-01 First screen | A large `FlowWordmark` in the centre, the slogan «Твої знання. Твої люди. Твоя Довіра.» as the heading, a line, the subtitle with «FlowOS не бере відсотка з вашого доходу», two actions «Почати безкоштовно» / «Знайти заняття», three role cards (знання · гостинність · допитливість). No wordmark in the first screen's menu; no triskelion. |
| W20-02…04 Roles | A promise heading, a paragraph, «Що відкривається» (six blocks with an icon), one action, a product screen in a phone — the «Як зараз → Як з FlowOS» comparison is off the boards (owner 2026-10-24). |
| W20-05 Можливості | 18 tools from **one source with a readiness mark**; unshipped ones dashed with «незабаром» (owner 2026-11-08: «Магазин», «Розмови», «Огляд і попит» shipped — four stay dashed: 9, 14, 17, 18). Built by #7688 layer 1/4: `LandingTools` over `LandingToolCatalogue` (one list: number, glyph, `Soon`); texts `Home.Tool{N}Name/Text` (uk, en). Desktop (≥900px): six columns of plates, the unbuilt ones dashed with the mark beside the glyph; phone: a list of 44px rows with the name only, the first 14 (board LandingPhoneFeatures) — its «Усі 18 →» is a state the board does not draw (no destination, no opened list), so it is not built. The seven marks (Тривога й умови, Магазин, Заміна ведучого, Розмови, Огляд і попит, Доступи, Імпорт учнів) are bound by DOM on both boards, which agree. |
| W20-06 / W20-08 Напрями | Nine directions of D49 from **one list** (`LandingDirectionCatalogue`: number, catalogue key, glyph, the «веде фахівець…» note), each a link to `/practitioners?dir=<key>` (#7687) — no counters on a tile (D51-L4). Built by #7688 layer 4/4: `LandingDirections`, `#lp-directions`, **behind the default-off `Release.Landing.Directions`**, which also adds «Напрями» to the public bar between «Учням» and «Можливості» (the bar never lists an anchor that is not on the page). Texts `Home.Dir*` (uk, en). Desktop (≥1024px): three columns of cards, «Знайти →», «Для кого» as wrapping 38px chips, the closing card with «Почати як викладач»; phone: nine 52px rows with «›», «Для кого» as one non-wrapping row of 32px chips (six visible), the closing as one line. The four audiences Ветерани, Родини військових, ВПО, Після поранень are dashed «незабаром» (DEC-354); Психологічна підтримка carries the note «веде фахівець; учасників бачить лише ведучий · незабаром». |
| W20-06 Україна і Довіра | «Заняття відбуваються — навіть коли все навколо ні»; «Інструмент із совістю»; the footer with the wordmark, the slogan and the documents. |
| W20-07…09 | The phone: first screen, «Викладачам», «Можливості» as one column. |
| W20-10 | `/pricing` — see DEC-309 and the pricing spec. |

**Hazard list additions (DEC-308) — re-derived against `main` @ 72073ea63 (2026-12-06, #7566); superseded by *Hazard list — #11809*, which is the list to read.** Clause by clause: the alarm rule, a shelter, a generator, Starlink and a shower before a booking are **shipped** (the class sheet's conditions strip, #7776; tool 9 lifts «незабаром» with `Release.Integrations.AirAlarmSource`) and are no longer forbidden — only a claim that every space has them is; the shop selling stays held (tool 13 is `Soon`); «з Pro» and a weekly limit are carried into #11809 with the flag condition below; «дані не продаємо» is **allowed** (the privacy policy has said it since #3540, owner ruling D52-X60); an open code or a public repository stays held (#11809); a replacement of a leader, conversations, an overview with demand, access roles and an import of students are **shipped** (tools 14, 17, 18 are not dashed; `ReplaceLeaderCommand`).

## «Зроблено для України» + «Довіра» (LandingTrust, #7688 layer 2/4)

Board `LandingTrust` (1440): eyebrow + title, four plates (Під час тривоги · Без світла — both «Незабаром.» —
Українські оплати · Українською), the second eyebrow «Довіра» + «Інструмент із совістю», three plates (Підписка,
не відсоток · Повага до приватного життя (#13754; was «Люди — не товар») · Дані можна забрати), and the closing pair — the free line, «Ціни» (`/pricing`),
«Почати безкоштовно». `Components/Shared/LandingTrust.razor`, sitting after «Можливості» (`LandingTools`) and before
the final block. The readiness marks are the board's and live in the component's data, so a plate that ships changes
one flag. **Phone: board `LandingPhoneTrust`** (390, ratified via #8566, based on `LandingTrust`, `LandingPhoneFeatures`, `LandingPhoneHero`): the same seven plates in one column (plate names 24px, glyphs 28px, title 32px), and the closing card with its two keys stacked, «Почати безкоштовно» first, then «Ціни». The component is phone-first CSS with a `min-width: 1024px` block for the desktop board; the two boards draw the keys in opposite orders, so there are **two sets of keys**, each in its own board's order — `.ltr-keys--phone` (main key, «Ціни») and `.ltr-keys--desktop` («Ціни», main key) — and the CSS draws one per width and `display: none`s the other, which keeps it out of the tab order and the accessibility tree: Tab follows what is drawn, with no `column-reverse` (owner 2026-10-26, #8569). The card's fill and line are the boards' own values, the tokens `--lp-close-card` (`#f4eee4`) and `--lp-close-line` (`rgba(42,38,32,.12)`); the dark theme has no value of its own on any board and derives them from `--sheet-top` and `--line-1` (D52). The glyphs are the registry's nearest names to the board's drawn ones. The «30 днів» of «Дані можна забрати» is D35's wording of the erasure/export
window the privacy-request queue works to.

## The public bar by the boards (#7688 layer 3/4, owner answers 2026-10-26)

Boards: `LandingHero` (1440), `LandingPhoneHero` (390), `LandingPhoneMenu` (390, ratified 26.10). `LandingLayout` renders the sticky bar on every public page; what the owner decided:

- **Six section links, shown only when the section exists.** Викладачам · Просторам · Учням · Напрями · Можливості · Ціни. Each is an absolute `/#…` (a bare `#…` resolves against `<base href="/">` and leaves the page, #5468), so it works from `/pricing`, `/p`, `/practitioners` alike; «Ціни» is `/pricing`. «Напрями» is not listed until its section is built (#7687), and no item points at an id that is not on the landing (`LandingLayoutTests.EveryLandingAnchorInTheNav_IsAnIdOnTheLanding` reads the rendered landing). «Можливості» → `/#lp-tools`.
- **Desktop (≥900px):** [wordmark] · six links (15/500, 30px apart) · language · «Увійти» (outlined pill, 42px, 14/700); the bar is 76px with 56px side padding. **Phone:** [wordmark] · «Увійти» (36px, 13/700) · ☰, the bar 58px.
- **The wordmark is absent only on `/`** (its hero carries the logo); on every other public page it stays on the left as the name and the way home.
- **«Викладачі» is gone from the bar** (the catalogue is reached by «Знайти заняття» and the footer) **and so is the theme switch** — the theme follows the system, as on the sign-in pages.
- **The language switch stays (#4151):** on a phone inside the menu sheet (D52-N4); on a desktop it keeps its place before «Увійти» until the board draws it (docs PR #8572), after which the code follows the board.
- **The phone menu** (`#lp-menu`): a sheet from below — the shared sheet gradient, a 28px top radius, a handle, the shared scrim (~50 %, 2px blur) — with the six items in the serif (24/600, 56px rows, «›»), «Увійти» as an outlined 48px pill (a signed-in visitor gets «У застосунок» there) and the language switch. It is always in the page, closed `inert`; `js/landing-menu.js` opens and closes it in place, so it works before any circuit (the same shape as the `/s` sheets). ☰ becomes ✕ while it is open. It closes by ✕, the scrim, Escape, a swipe down (≥60px from the sheet's top) or a tap on an item; Tab cycles through ☰/✕ and the sheet; the page behind does not scroll (`html.lp-menu-open`). It exists below 900px only.
- **Signed in:** the key is the home icon (`/me/feed`), as before (#6696).
- **Known gaps:** the language switcher keeps its component's «EN | UA» order where the boards write «UA · EN»; the sheet has five items until «Напрями» exists.


## Footer — the phone's link groups are an accordion (#9105)

Boards: `LandingPhoneFooter` (all four groups collapsed) and `LandingPhoneFooterOpen` (one group open), ratified in PR #9125. The footer is layout chrome (`LandingLayout`), so this holds on every public page.

- **Below 768px** the four groups (Продукт · Спільнота · Правова інформація · Контакти) are an accordion, **collapsed by default**. Each heading is a real `<button>` (`aria-expanded`, `aria-controls` the group's panel), a 52px row with a chevron; the groups open and close independently, several may be open. The slogan «Твої знання. Твої люди. Твоя Довіра.» (`Home.FooterSlogan`) sits under the wordmark.
- **From 768px** the footer is the row it was: every panel is shown, the headings are plain labels, the toggles are `aria-expanded="true"` and out of the tab order, and a click does nothing. The slogan is not drawn there.
- **State** lives in `aria-expanded`, flipped by `wwwroot/js/landing-footer.js` (delegated, plain script like `landing-menu.js`: the public pages are static SSR); the CSS reads the same attribute. The script re-applies the wide state after the circuit's first render replaces the elements.
- Not drawn, because they follow config or sign-in rather than the board: the signed-in «Продукт» (no sign-in/register links), the configured social links in «Контакти», the LiqPay mark.

## Copy v5 (#11809) — the landing agrees with the tariffs and the product (audit 30.11)

> **Spec first.** Source: the owner's audit of 2026-11-30 (items L1–L18b and its section 3) with the owner's rulings of the same day.
> Shipped in #11813: the words below are in the markup (order followed: section, boards of `/`, then `PublicResource`, `Home.razor`, `LandingToolCatalogue`, tests).
> This section supersedes, where they disagree: D51-L1 (two hero ledes), the `lp-barrier` copy of #3976/#6704, the FAQ answers of
> #5709/#6704 and the hazard lists of #6674 and DEC-308 below it.

### New words (uk; en is a faithful rendering written with the markup)

| # | Key / block | New text |
|---|---|---|
| L1, L3 | `Home.FaqA5` («Це безкоштовно?») | Учням — завжди безкоштовно. Викладачам і просторам — безкоштовно з лімітами; Pro знімає ліміти й відкриває онлайн-оплату. |
| L2 | `Home.FaqA4` («Чи бере FlowOS відсоток?») | Ні. FlowOS не бере відсотка з вашого доходу. За онлайн-оплату провайдер бере свою комісію. |
| L4 | `Home.StudentTitle` | Знайдіть своє заняття й своїх людей |
| L5 | `Home.StudentBlock1Text` | Запишіться за посиланням викладача або знайдіть заняття в пошуку. Якщо місць немає, станьте в чергу: коли місце звільниться, вам запропонують його взяти. |
| L6, L14 | `Home.TeacherBlock5Text` | Учні записуються самі, а оплачують на місці або онлайн (з Pro). Коли місць немає, вони стають у чергу, і наступний у черзі отримує пропозицію взяти звільнене місце. На місці оплату можна прийняти через QR monobank чи готівкою. |
| L7 | `Home.SpaceBlock2Text` | Вкажіть години для оренди й ціну за годину, зокрема вечірню. Запити викладачів підтверджуйте вручну або автоматично. |
| L8 | `Home.TeacherBlock3Text` | Знаходьте зал за датою, часом і районом та надсилайте запит власнику. |
| L9 | `Home.StepsTitle` | Як почати |
| L9a | `Home.HeroLede` + `Home.HeroLedeStrong`, one lede at every width; `Home.HeroLedePhone(+Strong)` and `.lp-hero-lede-phone` go | Розклад, запис, оплата, оренда залів і звʼязок з учнями в одному місці. Йога чи скрипка, мови чи домедична допомога — для викладачів, просторів і тих, хто шукає своє заняття. **FlowOS не бере відсотка з вашого доходу.** |
| L9b | `Home.Tool4Text` | зали в оренду, години й ціна, запит і підтвердження |
| L9c | `Home.Tool8Text` | перед заняттям; тихі години — ви вирішуєте |
| L9d | `Home.Tool11Text` | кроки плану; учень бачить свій поступ |
| L9e | `Home.BarrierTitle`, `Home.BarrierBody1…3` | removed |
| L9f | `Home.FaqA2` | Ні. Рух, музика, мови, ремесла, домедична допомога, психологічна підтримка, репетиторство — будь-яке знання, що передається особисто. |
| L9f | `Home.Dir4Name` | Відновлення після травм |
| L9f | `Home.DirLede` | Йога й танець, домедична допомога, групи підтримки, відновлення після травм, мови, музика — у тих самих просторах, онлайн чи на вулиці. Напрям — це фільтр пошуку; що саме веде викладач, видно в його занятті. |
| L9f, DoD | `Home.Dir2Lines` | групи підтримки · арт-практики · робота зі стресом |
| L9f, DoD | `Home.Dir4Lines` | після поранень · адаптивний спорт |
| L9f, DoD | `Home.ScopeDisciplines` | «Звукова терапія» → «Звукові практики», «Арт-терапія» → «Арт-практики» |
| L9g | `Home.BarrierStep*`, `Home.BarrierInstrument*` | removed; the section is three facts: «Ваша сторінка є в каталозі міста» · «Після заняття учень може відповісти на «Як пройшло?»» · «Змінюєте зал, а посилання на ваш розклад те саме» |
| L11 | `Home.StudentBlock3Text` | Ви завжди знаєте, скільки занять лишилось і до якого дня діє абонемент. Перед заняттям приходить нагадування, а скасоване заняття з абонемента не списується. |
| L10 | `Home.Trust2Text` | Генератор, Starlink, укриття — серед умов простору; учень бачить їх на сторінці простору й заняття |
| L16 | `Home.SpaceBlock6Text`, `…TextBefore` | …а запис можна вбудувати у ваш сайт (з Pro). |
| L16 | `Home.Tool10Text`, `…TextBefore` | …запис на вашому сайті (з Pro) |
| L18b | `Home.SpaceBlock5Text` | У розкладі можуть бути викладачі з акаунтом та інструктори без нього. Ведучого можна замінити, і записані учні отримають сповіщення. |
| L18b | `Home.Tool14Text` | запит колезі; записані учні отримують сповіщення |
| L18b | `Home.Tool19Text` | мало записів — заняття скасується в обраний час, оплата карткою повертається |
| L18b | `Home.Tool20Text` | Google Календар і Telegram; Instagram, Facebook і Бізнес-профіль Google — незабаром |
| §3 | new first block of «Викладачам» (`Home.TeacherBlock…`) | **Своя сторінка.** Одне посилання на ваш розклад і запис, хоч би в якому залі ви викладали. |

FAQ «Яка роль Довіри в інструменті?» (`Home.FaqQ6/A6`) is not touched (owner, 30.11). Superseded on 29.12: *Words of 29.12 (#13754)* below.

### Readiness marks

- An unshipped feature says «незабаром» **in text**, not only by a dashed border (D35-C1).
- `Home.Tool13Name` «Магазин» becomes `Soon` in `LandingToolCatalogue`: the public `/s/{slug}/shop` lists products and has no order action.
- The legend `Home.ToolsLegend` «пунктир — у розробці» is drawn only when at least one plate is dashed.
- Flag-driven marks (hall, alarm, power) stay as they are.

### Layout that changes (needs boards before code)

| What | Boards |
|---|---|
| words above | `LandingHero`, `LandingTeacher`, `LandingSpace`, `LandingStudent`, `LandingDirections`, `LandingFeatures`, `LandingTrust` and their `LandingPhone*` twins |
| one hero lede on the phone | `LandingPhoneHero` |
| seven teacher blocks instead of six | `LandingTeacher`, `LandingPhoneTeacher` |
| «Магазин» dashed, legend | `LandingFeatures`, `LandingPhoneFeatures`, `LandingPhoneFeaturesOpen` |
| the three facts | no board exists for the section — draw one (390, 1440) |

The steps and FAQ sections have no board; their change is words only.

### Test that changes with the markup

`LandingFaqLicenceCopyTests` requires `Home.FaqA5` to start with «Так.» (#5709) and to name Apache-2.0 (#4534). L1 and L3 remove both
(D35-Q4: nothing about open source). The test is rewritten to the new rule: the answer names the free tier and Pro, and names no licence.

### Measured against production (2026-11-30)

Production runs build `ec58d543938c`; the landing's files are the same on `main` at `57ec1fea5`. Read: the live page, `/pricing`, `/privacy`
(v5), `/s/syntez/shop`, `/embed/s/syntez`, the code, and the repository's integration notes. Not read: production logs and database;
no signed-in flow was run on production, so «shipped» means built and, where a release flag decides it, on.

| # | Claim | Verdict | Where |
|---|---|---|---|
| L10 | conditions before booking | shipped | `StudioConditionsSheet.razor` (`/s`), condition badges in `EventDetail.razor`; `PlaceAmenity` keys `power.generator`, `power.internet_offline`, `comfort.shower`, `safety.shelter` |
| L10 | class state, shelter and route during an alarm | flag on; live signal not observed | `SpaceAlarmBanner`, `AirAlarmPoller`, `Release.Integrations.AirAlarmSource` |
| L10 | power outage | flag on; live data not observed | `PowerSchedulePoller`, the line in `EventDetail.razor` |
| L11 | membership or money returns by itself | partly | a cancelled class is never sealed, so no visit is used; a card payment is refunded through the provider (`PaymentRefundOwedOnBookingCancellationHandler`), cash and a refused refund stay for the host, and the host may give a one-class membership or a move instead (DEC-405) |
| L12 | learning plan, follow, «Як пройшло?», classes held | shipped | `/practitioner/learning-paths`, `/me/plans`, `TrustReflectionPage`, `PractitionerPublicProfilePage` (hidden at zero) |
| L13 | Meet link created automatically | flag on; who may join the room not recorded | `GoogleMeetClient`, `Release.Integrations.GoogleMeetLink` |
| L14 | students pay by themselves | online needs Pro | `GenerateLiqPayCheckoutCommand`, `CreateMonobankInvoiceCommand` (`platform.pro_required`) |
| L15 | schedule import | shipped | `/admin/schedule/import` (paste, CSV, calendar file), policy `PractitionerOrHost`; the flow of a teacher with no space not run |
| L16 | widget on your own site | shipped, Pro | `/embed/s/{slug}` answers 200; `UpdateBookingWidgetSettingsCommands` requires Pro |
| L17 | «дані не продаємо» | may be published | privacy policy v5 says the platform does not sell personal data (uk read) |
| L18 | shop | not shipped for a student | `StudioShopPage.razor` has no order action; orders are studio-staff and Pro (`ShopEndpoints`) |
| L18a | text mark | present in markup | `LandingTools.razor` writes «незабаром» for every dashed plate. On production **no plate is dashed**: 20 of 20 solid, and the legend is still drawn |
| L18b | Instagram and Facebook | not usable by an ordinary space | `docs/operations/meta-app-review-pack.md`: app unpublished (13.11); App Review open, #5374 |
| L18b | Google Business Profile | not recorded as usable | flag on; `docs/operations/google-integrations-setup.md`: access request «not filed», zero quota until approval |
| L18b | auto-cancel and refund | shipped, card only | `ApplyMinBookingsRuleCommand`, then the refund handler above |
| L18b | leader replacement | shipped | `ReplaceLeaderCommand`, `SubstitutionRequest`, `SlotLeaderReplacedNotificationHandler` (booked people, email and Telegram) |
| L9c | reminder channels | no SMS | participant reminders: email, Telegram; web push is a channel (D22-P1); delivery by the production Telegram bot not verified |
| — | waiting list | an offer, not a booking | `PromoteFromWaitlistCommand`: the seat is not held |

### Checked against the live page (2026-12-14)

Read without sign-in: `/` and `/privacy` on production (build `7c33ac7b98a9`). A sentence being on the page is not a new proof that the feature works; the verdicts of the 30.11 table stand.

| # | On the live page |
|---|---|
| L12 | follow, «Як пройшло?», learning plans and the count of classes held are all said; nothing marked «незабаром» was read next to them |
| L13 | «автоматичне створення посилань … як-от Google Meet» and «Посилання на Google Meet — саме або своє»; the flag and the room's access were not re-checked |
| L15 | «Створіть або імпортуйте розклад» and the plate «Імпорт розкладу»; the import page needs sign-in and was not opened |
| L17 | «дані не продаємо» is published, and `/privacy` says the same |

### Hazard list — #11809

Replaces the lists above. The copy may **not** say:

- «назавжди», «нуль відсотків», «0 %», «без комісій»: only «FlowOS не бере відсотка», and the provider's fee is named where online payment is
- a time nobody measured («за хвилину», «за один день») or a rental length («від пів години»)
- SMS as a channel, series or badges, «терапія», «реабілітація», an open code or a licence
- that a student can order in the shop
- that Instagram, Facebook or the Google Business Profile can be connected, until their approvals are recorded
- that money or a visit always returns by itself: a visit is not used, a card refund goes through the provider, cash does not return itself
- online payment or the booking widget without «з Pro» while `Release.Platform.ProLimits` is off in production; with it on the reverse holds (they are free up to a limit, D52-X66, and the lines read their `.Limits` twin, #12216)
- a limit of the free plan, or a number from `/pricing`, as a fact of the product while `Release.Platform.ProLimits` is off in production (not enforced)
- that a freed place is taken or held for the next person: it is offered
- a student-facing map, «поруч» as a search, ratings, a trust score, an «admin panel» or a «dashboard»

## Words of 29.12 (#13754) — contacts, Trust, the data copy

> **Spec first.** The words come into the code only after the owner approves the docs PR of this section and its boards. Where they disagree, this section wins over *Copy v5 (#11809)*.

| Key | Ukrainian | English | Why |
|---|---|---|---|
| `Home.StudentBlock5Text` | Інші учні не бачать ваших даних. Телефон і пошту бачать лише ваші викладачі й простори, де ви займаєтесь, і вимкнути це можна будь-коли. Розсилки приходять тільки за згодою. | Other students do not see your data. Only your teachers and the spaces where you attend see your phone and e-mail, and you can switch this off at any time. Mailings come only with consent. | A new account shows both channels by default (DEC-391 item 2; for spaces D52-V1, `StudentProfile.Provision`); the switches are in «Безпека» |
| `Home.TeacherMockNote` | Учень може приховати свій телефон будь-коли. | A student can hide their phone at any time. | the same |
| `Home.Trust6Name` | Повага до приватного життя | Respect for privacy | owner, 29.12: a calmer name than «Люди — не товар»; the text under it still says that we do not sell data |
| `Home.Trust6Text` | учні не бачать один одного; телефон і пошту бачать лише ваші викладачі й простори; дані не продаємо | students do not see each other; only your teachers and spaces see your phone and e-mail; we do not sell data | the same |
| `Home.FaqA6` | Після заняття ми іноді приватно питаємо, чи змінилася ваша довіра. Запис фіксується разом із заняттям, його неможливо видалити чи змінити. | After a class we sometimes ask you privately whether your trust has changed. The record is kept with the class and cannot be deleted or changed. | `TrustReflection.SheetHint`: «Питаємо не після кожного заняття»; one signal per person and class (`ActOccurrence.IssueTrustSignal`), an append-only ledger |
| `Home.Trust7Text` | копію даних завантажуєте самі; видалення — за запитом, до 30 днів | you download a copy of your data yourself; deletion — on request, within 30 days | the copy is made and downloaded in «Приватність» (help article `download-my-data`); 30 days is `DataDeletion.Term` |
| `Home.Trust3Text.Limits` | на місці — готівка, термінал і QR monobank; онлайн — monobank і LiqPay | on site — cash, terminal and monobank QR; online — monobank and LiqPay | «Просторам» and «Викладачам» already name the QR |
| `Home.Trust3Text` | на місці — готівка, термінал і QR monobank; онлайн — monobank і LiqPay з Pro | on site — cash, terminal and monobank QR; online — monobank and LiqPay with Pro | the twin read while `Release.Platform.ProLimits` is off |
| `Home.StudentMockNote` | Абонемент: лишилось 5 з 8 · ще 3 тижні. | Membership: 5 of 8 left · 3 more weeks. | an example with a date goes stale |
| `Home.Step1Title` | (unchanged) Створіть або імпортуйте розклад | Create or import your schedule | the English text did not name the import |
| `Home.Step1Body` | (unchanged) Опишіть свою практику та наповніть календар подіями. | Describe your practice and fill the calendar with events. | the same |
| `Home.FaqA1` | (unchanged) Ні. Будуйте репутацію, створюючи нові події для ваших учнів. | No. Build your reputation by creating new events for your students. | the English answer said something else |
| `Home.FaqQ6` | (unchanged) Яка роль Довіри в інструменті? | What role does Trust play in the tool? | the same |

**The copy may not say** (added to *Hazard list — #11809*): that a contact is hidden until the student opens it; that the trust question comes after every class; that a data copy is made by hand or takes 30 days; a calendar date in an example.

**The closing card stands clear of the footer** (owner, 29.12): from 1024 px there are 40 px between the card «Учням — безкоштовно…» and the footer, the same as above the section; until now the section ended with no space below (`.ltr` bottom padding 0). Below 1024 px the 28 px stay.

Boards: `LandingStudent`, `LandingStudentSeek`, `LandingPhoneStudent`, `LandingPhoneStudentSeek`, `LandingTeacher`, `LandingTeacherSeek`, `LandingTrust`, `LandingPhoneTrust`, `DeskLandingFooter`. The steps and the FAQ have no board; their words are only here.

## «Шукаю» on the role screens (D52-X63y (2), boards `Landing*Seek`)

Each line is drawn only with the flag of its kind. `Release.Relationships.Seek`: «Не знайшли своє?» for students (→ `/шукаю`) and «Видно, чого шукають» for teachers (→ `/попит`). `Release.Leasing.SeekHall`: a sentence in the teacher's «Зал на годину» (only together with `Release.Leasing.FindHall`, where the request is left), and «Шукають зал ›» for spaces. `Release.Relationships.SeekTeacher`: «Хто вже шукає ›» in the space's leaders block.
