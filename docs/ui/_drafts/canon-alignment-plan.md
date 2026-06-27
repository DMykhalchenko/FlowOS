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
- ☐ Remaining sitemap doc fixes (profile mapping `/practitioner/profile`→`ProfileSocialPage`; drop
  gamification "deprecated" flag — it's to-finish) — fold into B.

### B. Profile keystone
- ✅ **B1 gallery (#1749):** shared `<Gallery>` (Components/Shared) — scrollable horizontal photo
  drum (CSS scroll-driven perspective). Replaced the crooked `psp-gallery`. Seed gives s6.teacher a
  live gallery.
- ☐ **B1b — unified Profile.** Build ONE `Profile` component (role-variant + own/public mode) reusing
  `<Gallery>`; enable the FlowPlate actions (currently DISABLED placeholders in ProfileSocialPage);
  **add the student variant** (none today). Replace `ProfileSocialPage` (/practitioner/profile, own
  view) + `ProfilePage` (/practitioner/profile/edit) → delete both (removes `pp-btn--full` from the
  FullWidthButton baseline). Route the dock **Профіль** per role.
  - Current files: `Components/Pages/Practitioner/ProfileSocialPage.razor` (hero psp-hero--{element} +
    nebula aura + avatar + name + role + disciplines + FlowPlate psp-ak **disabled** + `<Gallery>`);
    `ProfilePage.razor` (edit form). `/p/{slug}` `PractitionerPublicProfilePage` = Content-Hub page,
    **separate** (§6) — leave out of this.
  - Gate/routing: `StudentMeLayout` redirects incomplete students → /me/settings/disciplines;
    `PractitionerGateLayout` SetHardGate + → /practitioner/settings/disciplines. Dock Профіль key
    (FlowDock) → /practitioner/profile today; a student has no profile page → "set up profile".

### C. Route / layout — ☐
- Public funnel (`PublicContentPage`/`StudioClassesPage`/`BookingPage`) → `LandingLayout`; reconcile
  `/s/{slug}/book/{slot}` auth (page-canon §137).

### D. Remaining button debt — ☐
- Auth cluster: extract shared `AuthDock` (`.adk`/`.adk-confirm`, currently locked in
  `SignInPage.razor.css`) → register/reset/forgot/signout. · booking `bk-confirm-btn` · host-onboarding
  `ob-btn` (with studio-settings fold). Each shrinks the `FullWidthButtonGuard` baseline.

### Parallel / later
- ☐ Token full-migration (`--color-*` → washi). ☐ Calendar mobile behavior. ☐ Gamification finish (feature).

---

## Shipped

#1730 docs/ui restructure + 3 guards · #1732 token-bridge migration · #1733 scheduling migration fix ·
#1735 nav-dock=3 guard · #1737 shadows→washi + verify tooling · #1739 + #1741 DisciplineGate
consolidation · #1743 full-width-button guard + §4 · #1745 canon re-confirm + this tracker ·
#1747 onboarding = gate · #1749 `<Gallery>` drum + demo gallery seed.

Canon edits: component-canon §4 (buttons), §5 (calendar mobile); page-canon §5a (profile modes +
student), §24 (search), §25 (breadcrumb removed). ops `flowos-ops#83` (CI workspace) open.
