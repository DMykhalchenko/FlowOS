# FlowOS UI — Canon-Alignment Plan & Progress

Living tracker for bringing the **implementation** into line with the locked canon
(`page-canon.md` / `component-canon.md`). Started 2026-06-27.

**The recurring problem:** canon and code keep diverging because the artifacts (docs, mockups) had
no teeth — only tests enforce. Mockups are *reference*; on conflict **canon wins**. Each surface is
consolidated to one canon component, and a guard test makes the rule fail CI.

**Rule of order (owner):** *settle deletions first, then fix only survivors* — never polish a page
that's about to be deleted.

---

## ▶ Resume — what a fresh session needs (read this first)

1. **Read, in order:** CLAUDE.md bootstrap (`.tmp/flowos/context-index/flowos-context-guide.md`) →
   this file → `page-canon.md` §5a (profile), §24/§25 (search/breadcrumb) → `component-canon.md`
   §4 (buttons), §5 (calendar mobile), §6a (feed-drum). Those hold the locked decisions below.
2. **Merge state:** confirm the latest PRs are merged before continuing — #1747 (onboarding),
   #1749 (Gallery + seed). If #1749 isn't merged, merge it first (B1b builds on `<Gallery>`).
3. **Verify setup (live, screenshot-driven):**
   - Server: `ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS="http://0.0.0.0:5000" [FLOWOS_SEED_PROFILE=demo] ~/.dotnet/dotnet run --project src/Web/FlowOS.Web/FlowOS.Web.csproj` (background). LAN IP **192.168.50.121:5000** (not localhost). Podman DB: `podman start flowos_db_1`.
   - Logins: **s6.teacher@demo.flowos.ua / Demo!S6#2026** = seeded teacher WITH profile + Vinyasa + a 4-item gallery (the `demo` seed). **dev-owner@flowos.local / DevOwner!2026** = Host, NO practitioner profile (shows "set up profile"). Seed is idempotent — skips if `demo-s6` tenant exists.
   - Screenshot: Playwright via `/usr/bin/chromium`, sign-in form submit = `button.adk-confirm`. Node teardown prints a harmless `rimraf` assertion — ignore; the PNG is written.
   - **flowos/ci** red "at step setup" = ops #83 (build-agent workspace unprovisioned, NOT code). Per-commit green: run **`flowos ci`** from the branch (~200s, reports success to the daemon).
   - `pkill -f FlowOS.Web` exits 144 but still kills — keep it as its own command so it doesn't abort a chain.

---

## Decisions locked (2026-06-27 review)

- **Profile = ONE in-system page**, role-variant (Учень · Практик · Хост): own = **editable**,
  another in-system user's = **read-only**. The **anonymous public web page is the Content-Hub hosted
  page** (page-canon §6) a teacher/host authors — a *separate* surface, NOT a profile mode. Gallery =
  horizontal **feed-drum** (practitioner/host only; student none). Actions = **FlowPlate → menu** (no
  full-width buttons). Hero: avatar + nebula aura + name + role + disciplines + location + practice
  time + classes (student = **attended**). Trust never public/numeric; no reviews. Mockup:
  `brand-assets/pages/profile.png`.
- **Onboarding = settings.** Student/Teacher onboarding deleted; registration repoints to the gate.
  Host onboarding (studio name) stays for now.
- **Breadcrumb removed** (feed-drum label supersedes). **Top-bar centre empty.**
- **Search = per-surface**, dock stays **exactly 3 keys**; a universal 4th search key is deferred (costly).
- **Tokens: fully migrate** `--color-*` aliases → washi (finish #1732). **Avatar: keep** circle+initial.
- **Calendar (mobile):** full-screen to the dock; date-select slides a bottom-sheet that pushes the
  calendar to the top half (never overlay).
- **Buttons:** no full-width single-action — FlowPlate-menu or primary + «Деталі» sheet (guard live).

---

## Work sequence (status)

### A. Deletions / repoints — ✅ done (#1747)
- ✅ `StudentOnboardingPage` + `TeacherOnboardingPage` deleted; registration repointed
  (`/me/settings/disciplines`, `/practitioner/settings/disciplines`); tests/guards/sitemap updated.
- ✅ `docs/ui/pages/landing/` stubs removed (untracked cruft).
- ✅ Profile sitemap mapping fixed in B1b (`/practitioner/profile`→`PractitionerProfilePage`, `/me/profile`,
  `/practitioner/settings/practice`; `/practitioner/profile/edit` row removed).
- ☐ Drop gamification "deprecated" flag — it's to-finish.

### B. Profile keystone
- ✅ **B1 gallery (#1749):** shared `<Gallery>` (Components/Shared) — scrollable horizontal photo
  drum (CSS scroll-driven perspective). Replaced the crooked `psp-gallery`. Seed gives s6.teacher a
  live gallery.
- ✅ **B1b — unified Profile** (Feature **#1752** → T-a **#1753** · T-b **#1754** · T-c **#1755**).
  Built ONE shared `Components/Shared/Profile.razor` (role-variant + own/peer mode) reusing `<Gallery>`;
  hero = aura + frosted avatar + name + role + disciplines + meta (location · practice-time · classes),
  Довіра never shown. Hero backend gap-fills (the epic's "targeted read-models"):
  **Location** value object per module (settings/inline-editable, `IPlatformOwned`), persisted
  **`CreatedAtUtc`** on both profiles (practice-time derived from it), and **classes-conducted /
  -attended** read-models in **Attendance** (sealed `ActOccurrence` parts, role-filtered, cross-tenant
  by `TrustSubjectRef`); counts composed at the Web layer via `Profile/ProfileHeroClient` (ADR-0004 —
  never a sibling-aggregate ref). FlowPlate actions **enabled** with real targets. **Student variant**
  added (`/me/profile`, attended count, no gallery). Dock **Профіль** routes per role (FlowDock reads
  the auth role: practitioner/host → `/practitioner/profile`, student → `/me/profile`; nav-dock guard
  updated). **T-c:** own-mode avatar + location now edit **inline on the profile** (canon "own =
  editable"); practice-qualities rehomed to `/practitioner/settings/practice`; settings rows repointed
  (Roles → `/activate`, Disciplines role-aware); **deleted `ProfileSocialPage` + `ProfilePage`** →
  `pp-btn--full` dropped from the FullWidthButton baseline; dead `/practitioner/activate` redirect
  fixed. `/p/{slug}` `PractitionerPublicProfilePage` = Content-Hub page, **separate** (§6) — untouched.
  - **Open follow-ups:** peer/read-only profile route (component supports it; no in-system peer-view
    read path wired yet — own-mode only today). Student «Поділитись» target (no public student page —
    points to landing, flagged). Role label canon-vs-app: hero uses `Facet.Teacher` («Викладач»); canon
    §5a says «Практик» — divergence flagged, not unilaterally renamed. Demo seed not yet enriched with
    location/backdated-CreatedAt/sealed-occurrences, so the live hero meta reads sparse («0 classes»)
    until seeded. Orphaned legacy `Profile.*` resx keys (create/activate copy) left for a cleanup pass.

### C. Route / layout — ✅ (#1757)
- ✅ Public funnel (`PublicContentPage`/`StudioClassesPage`/`BookingPage`) → `LandingLayout` (`@layout`
  added; pages already self-contained). Booking auth stance kept: anonymous browse, `[Authorize]` at
  the booking conversion point, sign-in `ReturnUrl` returns to the booking. New guard
  `PublicFunnelLandingLayoutGuardTests` keeps `/p`·`/s`·`/pages` off `MainLayout`. sitemap §137 +
  page-canon §137 ⚠️ cleared.

### D. Remaining button debt
- ✅ `pp-btn--full` removed (B1b T-c retired ProfilePage).
- ✅ **D1 AuthDock (#1759):** extracted shared `<AuthDock>` (`.adk` styling → global `app.css`) from
  `SignInPage`; SignIn adopts it; forgot/reset/signout repointed to 2-key docks (secondary + primary
  submit, no `width:100%`); dead `.register-btn` CSS deleted. Dropped `.forgot-btn`/`.reset-btn`/
  `.signout-btn`/`.register-btn` (4) from the guard baseline; touch-target guard updated for the
  shared `.auth-dock .adk`.
- ✅ **D2 booking (#1761):** `bk-confirm-btn` → content-sized, centered, **lined** inline primary key
  (canon §4(b): one primary inline; no `width:100%`, no solid fill). Dropped from the guard baseline.
- ✅ **D3 host-onboarding (#1764):** the 3-step wizard's `ob-btn` pairs → `<AuthDock>` (2-key dock per
  step: secondary + primary; step-3 submit stays inside the POST form). `.ob-btn` CSS removed; dropped
  from the guard baseline; HostOnboarding component tests updated to the `.adk` selectors.
- **Section D done** — the `FullWidthButtonGuard` baseline is now only the two canon-OK grandfathered
  buttons (`ev-cancel-btn` inside the cancel sheet, `ml-remove-btn` inside the thumb hover-overlay).

### Parallel / later
- ✅ **Token full-migration (#1766):** the legacy `--color-*` alias bridge is gone — the 3 remaining
  consumers + `--rz-danger` migrated to washi (`--sumi`/`--sumi-2`/`--rose`); bridge blocks deleted from
  `radzen-theme.css`. `TokenAllowlistGuard` confirms no orphan tokens remain.
- ✅ **Calendar mobile (#1768):** date-select now PUSHES the calendar to the top half (in-flow 50/50
  split, dock-clearing) instead of a fixed bottom-sheet over a scrim — `mg-backdrop` removed, `mg-panel`
  in-flow, `aria-modal` dropped; wide master-detail unchanged. Verified live at 390px (clean split, no
  overlay, close returns to full). `FlowMonthGrid` tests updated.
- ☐ Gamification finish (feature — the last open item; a backend+UI feature, larger scope).

---

## Shipped

#1730 docs/ui restructure + 3 guards · #1732 token-bridge migration · #1733 scheduling migration fix ·
#1735 nav-dock=3 guard · #1737 shadows→washi + verify tooling · #1739 + #1741 DisciplineGate
consolidation · #1743 full-width-button guard + §4 · #1745 canon re-confirm + this tracker ·
#1747 onboarding = gate · #1749 `<Gallery>` drum + demo gallery seed · **B1b unified Profile**
(#1752 Feature → #1753 T-a + #1754 T-b + #1755 T-c): shared `Profile.razor` (3 role variants, own/peer),
hero meta backend (Location VO + `CreatedAtUtc` + Attendance conducted/attended read-models, Web-layer
`ProfileHeroClient`), enabled FlowPlate actions, student `/me/profile`, dock per-role routing, inline
own-mode avatar/location editing, practice-qualities → `/practitioner/settings/practice`, deleted
`ProfileSocialPage` + `ProfilePage` (dropped `pp-btn--full`).

Canon edits: component-canon §4 (buttons), §5 (calendar mobile); page-canon §5a (profile modes +
student), §24 (search), §25 (breadcrumb removed). ops `flowos-ops#83` (CI workspace) open.
