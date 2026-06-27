# FlowOS UI — Canon-Alignment Plan & Progress

Living tracker for bringing the **implementation** into line with the locked canon
(`page-canon.md` / `component-canon.md`). Started 2026-06-27.

**The recurring problem:** canon and code keep diverging because the artifacts (docs, mockups)
had no teeth — only tests enforce. Mockups are *reference*; on conflict **canon wins**. Each
surface is consolidated to one canon component, and a guard test makes the rule fail CI.

**Rule of order (owner):** *settle deletions first, then fix only survivors* — don't polish a
page that's about to be deleted.

---

## Decisions locked (2026-06-27 review)

- **Profile = ONE in-system page**, role-variant (Учень · Практик · Хост): own = **editable**,
  another in-system user's = **read-only**. The **anonymous public web page is the Content-Hub
  hosted page** (page-canon §6) a teacher/host authors — a *separate* surface, NOT a profile mode.
  Gallery = horizontal **feed-drum** (practitioner/host only; student has none). Actions =
  **FlowPlate → menu** (no full-width buttons).
- **Onboarding = settings.** Student/Teacher onboarding pages are DisciplineGate duplicates →
  delete + repoint registration to the settings gate. Host onboarding (studio name) stays for now
  (distinct; fold into studio settings later).
- **Breadcrumb / header path: removed** — superseded by the feed-drum label.
- **Top-bar centre: empty** (no context label).
- **Search = per-surface**, dock stays **exactly 3 keys**. A universal 4th search key (search any
  active page) needs every surface to expose a search contract — costly, **deferred**.
- **Tokens: fully migrate** the `--color-*` semantic aliases onto washi primitives (finish #1732).
- **Avatar: keep** circle + initial (frosted); ouroboros ring stays future.
- **Calendar (mobile):** full-screen to the dock; on date-select a bottom-sheet slides up and
  pushes the calendar to the top half (never an overlay).
- **Buttons:** no full-width single-action (guard live); resolve as FlowPlate-menu or
  primary + «Деталі» bottom-sheet.

---

## Work sequence (status)

### A. Deletions / repoints (don't fix the doomed) — ☐ next
- ☐ Delete `docs/ui/pages/landing/` stubs (zero refs).
- ☐ Delete `StudentOnboardingPage` + `TeacherOnboardingPage` (+ css); repoint
  `AccountEndpoints.cs` redirects (`:180,673` → `/me/settings/disciplines`; `:703` →
  `/practitioner/settings/disciplines`). Verify a fresh user lands in the gate. (Removes `ob-btn`×2.)
- ☐ Sitemap doc fixes: `/practitioner/profile` → `ProfileSocialPage`; drop gamification "deprecated"
  flag (it's **to-finish**); refresh missing routes.

### B. Profile keystone — ☐
- ☐ One `Profile` component (role-variant + own/public mode), gallery = feed-drum, FlowPlate
  actions. Replaces `ProfilePage` (/practitioner/profile/edit) + `ProfileSocialPage`
  (/practitioner/profile). Absorbs the gallery 3-impl drift (`psp`/`ven`/`pub` → one) and
  `pp-btn--full`. Seed practitioner media (Bogus) for live verify.
- Note: `/p/{slug}` `PractitionerPublicProfilePage` = the **Content-Hub page** (separate, §6) — not part of this.

### C. Route / layout — ☐
- ☐ Public funnel (`PublicContentPage`/`StudioClassesPage`/`BookingPage`) → `LandingLayout`;
  reconcile `/s/{slug}/book/{slot}` auth (page-canon §137).

### D. Remaining button debt — ☐
- ☐ Auth cluster: extract shared `AuthDock` (`.adk`/`.adk-confirm` from SignInPage) → register/
  reset/forgot/signout. ☐ booking `bk-confirm-btn`. ☐ host-onboarding `ob-btn` (with studio-settings fold).
- Each migration shrinks the `FullWidthButtonGuard` baseline.

### Parallel / later
- ☐ Token full-migration (`--color-*` → washi). ☐ Calendar mobile behavior. ☐ Gamification finish (feature).

---

## Shipped

- #1730 docs/ui restructure + 3 guards · #1732 token-bridge migration · #1733 scheduling migration fix ·
  #1735 nav-dock=3 guard · #1737 shadows→washi + verify tooling · #1739 + #1741 DisciplineGate
  consolidation (3 discipline pages → 1) · #1743 full-width-button guard + §4 clarification.
- Canon updates (this review): §4 buttons (two forms + mockup-override), §5 calendar mobile,
  §5a profile (modes + student variant), §24 search, §25 breadcrumb removed.
- ops `flowos-ops#83` — CI build-agent workspace not provisioned (`flowos/ci` setup fails; per-commit
  workaround = `flowos ci`).
