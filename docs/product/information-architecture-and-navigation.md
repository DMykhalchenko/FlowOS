# Information architecture & navigation — decisions

Trace ID: TRC-IA-NAV-001
Status: CONFIRMED (owner 2026-06-19). Twelve IA/navigation decisions. Refined by TRC-SHELL-001 (the
three-layer shell: top-bar + content + bottom nav-dock) — where they differ, TRC-SHELL-001 wins on the
shell mechanics. Related: TRC-FEED-VOCAB-001, TRC-FEED-PROJECTION-001, role-spaces-ux.md,
role-as-activated-facet-ux-entry.md.

---

## Decisions

1. **One role-filtered navigation.** `RoleNavigationShell.NavItems(ActiveFacet)`; remove the duplicate
   `.flow-nav-island`. Per facet: Учень = Події(home) · Профіль · Сповіщення; Учитель = + Розклад;
   Хост = + Студія. Shared frame: Події · [role] · Профіль · Сповіщення.
   SUPERSEDED: `page-canon.md` §6a (guarded by `NavDockThreeKeysGuardTests`) ratifies the dock to
   **exactly THREE** keys — Стрічка · Календар · Профіль, identical for all facets — with Пошук
   per-surface (never a dock key) and system items (Сповіщення, settings, facet) in the TOP BAR.
   `page-canon.md` is authoritative on the dock; this decision's original FOUR-key note is historical.
2. **Settings out of the nav bar → GEAR top-right** in the header; facet-switcher also in the header.
   Settings: Профіль · Практики/дисципліни · Ролі · Сповіщення · Тиша · Приватність · Акаунт ·
   Студія(host).
3. **Події = home of every role** (feed-first; week/month; future/past light).
4. **CRM dissolved into event detail**, not a separate page. The feed = flow-assistant. Manage people
   via event → participants → actions.
5. **Payment taken INSIDE**; a checkout screen exists (provider/terminal). Card sprite grey→green =
   status. Not against Art. II.3 (0% from practitioners; rails = amplification).
6. **Responsive master-detail, ONE content tree:** web = feed left + detail panel right (A); mobile =
   feed full-screen + tap → layer (B). Same detail component, CSS breakpoint NOT a C# if(IsMobile).
   "One PWA, not three apps." (Generalized in TRC-SHELL-001 as the layout law.)
7. **Gamification = SYSTEM LAYER**, not a facet → system notifications + profile badges. No nav item.
8. **Teacher CAN add to an event** (CommitKind WalkIn). In the event detail.
9. **Address book** ("записна книжка"): registered students AND guests. Registration ALWAYS
   first-person (the system never proxies). A guest = a contact present at an event without being a
   direct participant, NOT an actor → no light/trust until they self-register.
10. **Profiles:** student → teacher/host = PublicPractitionerProfileDto (no Status); teacher/host →
    student = StudentProfileDto reduced (name · disciplines · YOUR shared-event history only; a teacher
    must NOT see a student's trust to others, DEC-037).
11. **Un-registered instructor on a slot:** ScheduleSlot.InstructorId? is already nullable → a slot
    with a name-string instructor; no light/trust until they self-register (mirror of the guest).
12. **Trust mutability** — superseded by TRC-TRUST-3CONTRIB-001 v3 (Умови · Знання · Допитливість).

## Status
Confirmed. Shell mechanics finalized in TRC-SHELL-001.
