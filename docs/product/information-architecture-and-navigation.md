# Information architecture & navigation — decisions

Trace ID: TRC-IA-NAV-001
Status: CONFIRMED (owner 2026-06-19). Twelve IA/navigation decisions. Refined by TRC-SHELL-001 (the
three-layer shell) — where they differ, TRC-SHELL-001 wins on shell mechanics. Related:
TRC-FEED-VOCAB-001, TRC-FEED-PROJECTION-001, role-spaces-ux.md, role-as-activated-facet-ux-entry.md.

---

## Decisions

1. **One role-filtered navigation.** `RoleNavigationShell.NavItems(ActiveFacet)`; remove the duplicate
   `.flow-nav-island`. TRC-SHELL-001 finalizes the dock to THREE (Стрічка · Календар · Профіль) with
   system items (Сповіщення, settings, facet) in the TOP BAR.
2. **Settings out of the nav bar → GEAR top-right**; facet-switcher also in the header.
3. **Події = home of every role** (feed-first; week/month; future/past light).
4. **CRM dissolved into event detail**, not a separate page. Manage people via event → participants.
5. **Payment taken INSIDE**; a checkout screen exists. Card sprite grey→green = status. Not against
   Art. II.3 (0% from practitioners; rails = amplification).
6. **Responsive master-detail, ONE content tree:** web = feed + detail panel; mobile = feed + layer.
   Same detail component, CSS breakpoint NOT a C# if(IsMobile). Generalized in TRC-SHELL-001.
7. **Gamification = SYSTEM LAYER**, not a facet → system notifications + profile badges. No nav item.
8. **Teacher CAN add to an event** (CommitKind WalkIn). In the event detail.
9. **Address book**: registered students AND guests. Registration ALWAYS first-person. A guest = a
   contact, NOT an actor → no light/trust until they self-register.
10. **Profiles:** student → teacher/host = PublicPractitionerProfileDto (no Status); teacher/host →
    student = StudentProfileDto reduced (your shared-event history only; not a student's trust to
    others, DEC-037).
11. **Un-registered instructor on a slot:** ScheduleSlot.InstructorId? nullable; no light/trust until
    they self-register (mirror of the guest).
12. **Trust mutability** — superseded by TRC-TRUST-3CONTRIB-001 v3 (Умови · Знання · Допитливість).

## Status
Confirmed. Shell mechanics finalized in TRC-SHELL-001.
