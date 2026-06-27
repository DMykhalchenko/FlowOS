# Industry Templates, Presets, and Starter Profiles

Trace IDs: TRC-TEMPLATES-001
Related: #345

## Purpose

Define industry templates and presets that accelerate a new studio's setup by pre-configuring services, schedules, gamification, and branding for its vertical. Templates are applied during onboarding (`docs/ui/onboarding-first-run-blueprint.md`) and remain fully editable afterwards through settings. This document specifies the template model and application UX; it does not replace the configuration surfaces it seeds.

## Model

- An **industry template** is a platform-curated starter profile for a vertical (e.g. yoga studio, gym, martial-arts dojo, salon) that bundles sensible defaults across several configuration areas.
- A template is a **starting point, not a lock-in**: applying it writes editable tenant configuration the studio can change anytime; nothing about the template constrains later edits.
- Templates are platform-curated (not user-authored marketplace content — scope guard); they evolve as versioned presets.

## What a Template Sets

| Area | Preset | Owned/edited later in |
|---|---|---|
| Services | Typical services/classes for the vertical | scheduling/booking specs, settings |
| Schedules | A starter weekly schedule shape | `scheduling-wizard-and-event-calendar-blueprint.md` |
| Gamification | A starter points/rewards config | gamification capability (#439) |
| Branding pack | A coherent theme/preset within design tokens | `docs/ui/design-system.md` |
| Capabilities | Which capabilities are enabled by default for the vertical (within plan) | `capability-catalog-and-extensions.md`, `settings-ux.md` |

- Presets only ever set values the studio is **entitled** to (plan-gated, `packaging-pricing-entitlement-ux.md`); a template never silently unlocks paid capabilities.

## Application UX (Onboarding Accelerator)

- During first-run setup the studio picks an industry template (or "start blank"); a preview shows what it will set before applying.
- Applying seeds the configuration and drops the studio into a ready-to-edit workspace; the setup wizard (`onboarding-first-run-blueprint.md`) walks remaining required steps.
- Re-applying or switching templates is possible but warns about overwriting existing configuration (confirmation per `component-catalog.md`); it never deletes tenant business data (clients/bookings), only configuration defaults.

## Tenant Starter Profiles

- A starter profile = template + the studio's own basics (name, branding, locale) captured at onboarding; it is the studio's initial editable state, not a fixed identity.

## States & Accessibility

- Template selection/preview/apply states follow `frontend-architecture-and-client-experience.md`; selection is keyboard-operable and previews are screen-reader described.

## Follow-Up Implementation Tasks

- Define the curated industry template set and a versioned preset format (services/schedules/gamification/branding/capabilities).
- Build template selection + preview + apply in the onboarding flow, entitlement-aware.
- Make applying idempotent/editable with overwrite confirmation; never touch business data.

## References

- `docs/ui/onboarding-first-run-blueprint.md`
- `docs/ui/settings-ux.md`
- `docs/architecture/capability-catalog-and-extensions.md`
- `docs/ui/packaging-pricing-entitlement-ux.md`
- `docs/ui/design-system.md`
- `docs/ui/scheduling-wizard-and-event-calendar-blueprint.md`
- `docs/ui/contracts/frontend-architecture-and-client-experience.md`
