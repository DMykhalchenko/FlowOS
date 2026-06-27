<!-- STATUS: ARCHIVED — handoff addendum from 2026-06. References 忍 logo direction (voided). UI fix items captured in docs/ui/_drafts/ui-forms-fix-brief.md (TRC-UI-FORMS-FIX-001) and docs/ui/_drafts/ui-fitness-analysis.md. -->

# Claude Code Handoff — Addendum (logo, icons, UI fixes)

Trace ID: TRC-CC-HANDOFF-001 (addendum)
Supplements: claude-code-handoff.md
Date: 2026-06

This addendum records decisions made after the main handoff was written. Read it
alongside `claude-code-handoff.md`. Where they overlap, this is newer.

---

## New authoritative docs (add to the handoff reading list)

- `docs/ui/logo-gyosho-brief.md` — FINAL logo direction + build task.
- `docs/ui/icon-system-spec.md` — icon style, optical-size model, full glyph set,
  build task. Supersedes `ui-system-spec.md` §2 on style/density.
- `docs/ui/contracts/loading-and-progress-spec.md` — loading screen + spinners (from earlier).
- `docs/process/cd-spec.md` — continuous delivery (phased: local now, cloud later).
- Reference mockups in `docs/ui/brand-assets/`:
  `washi-logo-gyosho-directions.html`, `washi-icon-style-options.html`,
  `washi-icon-detail-density.html`, `washi-icon-registers.html` (registers idea —
  REJECTED, kept only as record).

---

## Logo — settled (supersedes the static-seal note in main handoff)

The mark is a free-standing **gyōsho (semi-cursive brush) 忍**, slightly tilted
(~4°), **no backing plate**, colour `--take` (ochre variant for tenant). Static.
"Flow" lives in the brush form, not in added text or motion.

The bamboo-green square seal currently in the build (landing header, nav) is the
OLD treatment — replace it once the gyōsho vector is produced. Build path
(extract glyph from a libre gyōsho font → decompose → tilt → render-check →
SVG + 16px variant + Blazor component on currentColor) is in `logo-gyosho-brief.md`.

---

## Icons — settled

Thin **mono-line** with **Moto/Material fine detail**, drawn as a deliberate
**three-tier optical scale** (Small 16–18 minimal · Medium 20–24 moderate ·
Large 28–48 rich) — each tier drawn for its size, NOT one drawing shrunk.
currentColor, static, no element colours. Full glyph set + build path in
`icon-system-spec.md`. **Priority: replace the `+`-in-circle placeholder icons**
on Notifications, Memberships, Payments, Content Hub (and the generic ones
elsewhere) with the real module glyphs.

---

## UI fixes from build review (screenshots 2026-06-08)

Concrete defects seen in the running build, to fix:

1. **Dark admin theme too dark / low contrast.** Body text, field labels, and
   card descriptions fail AA. Warm it to the washi sumi-dark canon (`#181712`
   surfaces, text to `--sumi`/`--sumi-2`). This is the most impactful fix.
2. **Raw GUID fields in production UI** (Bookings, New booking: "Client GUID",
   "Slot GUID", "Slot capacity" typed by hand). Replace with client search/select
   and slot pick-from-list/calendar, per `booking-flow-waitlist-availability.md`.
   Admins must not type GUIDs.
3. **Hero card (landing) is a logo-in-a-box** repeating the mark. Replace with a
   real product visual (the washi mobile practitioner page), per
   `landing-page-blueprint.md`.
4. **Kanji decoration in UI** — remove 和 from the landing eyebrow and 忍·和紙
   from the hero card. Kanji belongs ONLY in the logo (design-philosophy).
5. **Eyebrow copy** "PRACTITIONER-FIRST STUDIO PLATFORM" — "STUDIO PLATFORM" pulls
   studio-centric; prefer "PRACTITIONER-FIRST PLATFORM" or similar (teacher-first).
6. **Status chips** ("Forbidden", "Error") render as raw text — make them washi
   status badges (ui-system-spec §3.2: ochre for forbidden, destructive for error).
7. **Sidebar `+`-in-circle icons** read as "add" on nav items — replace with module
   glyphs (see icons above).
8. **Full-bleed secondary buttons** (Retry, Search stretched to card width) —
   size to content; full width is for primary actions only.
9. **Grain heavier on the top bar** than elsewhere — make texture uniform.
10. **Card description contrast** on dashboard tiles — same AA fix as #1.

Priority order: #1 and #2 (functional), then #3–4 and #7 (consistency/philosophy),
then the rest (polish).

---

## Reminder on process
Static-by-default holds (design-philosophy). The only sanctioned motion is the
transient loading screen/spinner (`loading-and-progress-spec.md`) and tasteful
landing entrance motion (`design-system.md`). No animation on logo, icons,
mastery map, or any persistent element.
