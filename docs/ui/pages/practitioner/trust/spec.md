# Practitioner trust ledger (`/practitioner/trust`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/trust` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/TrustLedgerPage.razor` |
| **Layout** | PractitionerGateLayout |
| **Auth** | auth (gate) + `AuthorizationPolicies.Practitioner` (RequireRole Teacher, per #1847) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop |
| **Mockup** | `./mockup.html` |
| **Эталон** | `brand-assets/pages/trust-reflection.html`, TRC-TRUST-LEDGER-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The practitioner's own view of their **Довіра (trust)** standing: an opt-in "open ledger" onboarding step, then a running numeric balance, a per-role/edge-kind breakdown, and a chronological history of the acts that moved it.

## Component inventory

`FlowIcon` (onboard icon). Everything else is hand-rolled — a summary-card (`.tl-summary-card`), a breakdown list, and an entry-history list — none of it composed from canon components.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Plain text `@Localizer["TrustLedger.Loading"]`, `aria-busy="true"` — no skeleton. |
| no ledger yet (onboard) | Icon + title + body + a real `<button>` "Open ledger" CTA; an inline error message renders above the button if opening fails. |
| mutation pending (opening) | Button label swaps to "Opening…" and disables itself while `_saving`. |
| mutation failure (opening) | `InvalidOperationException.Message` shown verbatim as an inline error above the CTA — same raw-exception-to-user pattern as `/practitioner/find-space`. |
| active, with history | Summary card (balance + act count) + per-role breakdown + chronological entry list. |
| active, no entries yet | A muted "earned hint" message replaces the entry list. |
| forbidden (403) | Not handled here — relies on `PractitionerGateLayout` + the `Practitioner` policy. |
| unauthenticated actor | Silent `NavigationManager.NavigateTo("/")` if the actor id can't be resolved. |

## Behaviour

- On param-set, fetches the actor's own ledger; `null` means the actor hasn't opened one yet (`NoLedger` state, blocking onboard card). A non-null ledger triggers two further fetches (entry history, per-role breakdown) in sequence.
- "Open ledger" calls `OpenLedgerAsync`, which — on success — flips the page straight into the `Active` view with the freshly-opened (zero-balance) ledger.
- The breakdown groups trust by counterpart role (and, where present, `EdgeKind` — e.g. student→teacher vs student→space) with a per-row numeric trust value and act count.
- History entries show act type (regex-humanised from the PascalCase enum name), date, and a **numeric signed delta** (always rendered with a `+` prefix regardless of sign — `EffectiveDelta > 0 ? "pos" : "zero"` only distinguishes CSS class, the `+` glyph is unconditional).

## Discrepancies / backlog

- **This page shows Довіра as a raw number** — a running `Balance`, per-role numeric `Trust` values, and per-entry numeric deltas. Page-canon §5a is explicit: *"Довіра (trust) is never shown publicly or numerically; there are no reviews."* §8a's trust-reflection model is direction-only (**Зміцнила / Послабила**, weight is system config, never a score). This page is the sharpest canon violation found across the Practitioner facet — it surfaces the exact numeric model the эталон forbids. This tracks with the known TrustLedger domain drift already flagged for hardening (M6, TRC-TRUST-LEDGER-001) — the UI is faithfully rendering an already-drifted domain shape, not inventing a new violation. **This page cannot be washi-finished by a UI pass alone; it needs the M6 TrustLedger hardening to land first**, then a redesign toward the direction-only/never-numeric model.
- **`+` delta prefix is unconditional** even for zero/negative-equivalent entries — a minor copy bug riding on top of the larger numeric-display problem.
- **Raw exception message shown to the user** on a failed ledger-open, same pattern as `/practitioner/find-space`.
- **No page-level failure state** — an unhandled exception from any of the three sequential fetches (`GetOwnLedgerAsync`/`GetOwnEntriesAsync`/`GetTrustByRoleAsync`) bubbles to the shell `ErrorBoundary`.
