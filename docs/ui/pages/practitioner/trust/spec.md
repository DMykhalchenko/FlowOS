# Practitioner trust ledger (`/practitioner/trust`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/trust` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/TrustLedgerPage.razor` |
| **Layout** | PractitionerGateLayout |
| **Auth** | auth (gate) + `AuthorizationPolicies.Practitioner` (RequireRole Teacher, per #1847) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop |
| **Mockup** | `./mockup.html` |
| **Эталон** | page-canon §8a "Post-act trust decision", TRC-TRUST-LEDGER-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The practitioner's own view of their **Довіра (trust)** standing: an opt-in "open ledger" onboarding step, then a direction-only summary (Зміцнила/Послабила/Neutral — never a number), a per-role/edge-kind breakdown, and a chronological history of the acts that moved it.

## Entry point (target — #2315 canon decision, not yet built)

This route is **genuinely orphaned** (zero inbound links from any nav/shell/ring — #2311 audit). Ratified resolution: fold into the practitioner **Settings ring** (`/practitioner/settings`) as a new **«Довіра»** category, mirroring the existing «Практика» precedent (`PracticeSettingsBody` — see `../settings/practice/spec.md`) — both are private, non-time-relevant depth views the hero deliberately never surfaces publicly (page-canon §5a). Extract this page's rendering into a `TrustLedgerSettingsBody` shared component; this standalone route retires once that ships. Tracked as **#2323**. See page-canon §6 "Practitioner orphan-route resolutions" for the full per-route table.

## Component inventory

`FlowIcon` (onboard icon). Everything else is hand-rolled — a summary-card (`.tl-summary-card`), a breakdown list, and an entry-history list — none of it composed from canon components.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Plain text `@Localizer["TrustLedger.Loading"]`, `aria-busy="true"` — no skeleton. |
| no ledger yet (onboard) | Icon + title + body + a real `<button>` "Open ledger" CTA; an inline error message renders above the button if opening fails. |
| mutation pending (opening) | Button label swaps to "Opening…" and disables itself while `_saving`. |
| mutation failure (opening) | `InvalidOperationException.Message` shown verbatim as an inline error above the CTA — same raw-exception-to-user pattern as `/practitioner/find-space`. |
| active, with history | Summary card (overall direction word + act count) + per-role breakdown + chronological entry list. |
| active, no entries yet | A muted "earned hint" message replaces the entry list. |
| forbidden (403) | Not handled here — relies on `PractitionerGateLayout` + the `Practitioner` policy. |
| unauthenticated actor | Silent `NavigationManager.NavigateTo("/")` if the actor id can't be resolved. |

## Behaviour

- On param-set, fetches the actor's own ledger; `null` means the actor hasn't opened one yet (`NoLedger` state, blocking onboard card). A non-null ledger triggers two further fetches (entry history, per-role breakdown) in sequence.
- "Open ledger" calls `OpenLedgerAsync`, which — on success — flips the page straight into the `Active` view with the freshly-opened (zero-balance) ledger.
- The breakdown groups trust by counterpart role (and, where present, `EdgeKind` — e.g. student→teacher vs student→space) with a per-row **direction word** (`DirectionOf(row.Trust)` → Strengthened/Weakened/Neutral, never the raw `Trust` value itself) and act count.
- History entries show act type (regex-humanised from the PascalCase enum name), date, and a **direction word** (`DirectionOf(entry.EffectiveDelta)`) — the raw `EffectiveDelta` value is never rendered, only its direction.

## Discrepancies / backlog

- **Corrected — this page does NOT show Довіра as a raw number.** A prior pass of this spec claimed the summary/breakdown/history rendered raw `Balance`/`Trust`/`EffectiveDelta` values; re-verified directly against the live code (`DirectionOf`/`Modifier` helpers), the page renders **direction only** (`TrustDirection.Strengthened/Weakened/Neutral`, localized as words via `TrustLedger.Direction.*`) everywhere a trust value would appear — the only raw number shown is `_ledger.EntryCount` ("acts recorded"), which is a count, not a trust score. Page-canon §5a's "never numeric" rule is already satisfied live; no M6-hardening blocker exists at the UI layer for this specific claim.
- **History entries render no numeric delta at all** — each entry shows only its direction (via the same `DirectionOf`/`Modifier` helpers), so the previously-flagged "unconditional `+` prefix" bug does not exist in the current code either; that was part of the same stale claim above.
- **Raw exception message shown to the user** on a failed ledger-open, same pattern as `/practitioner/find-space`.
- **No page-level failure state** — an unhandled exception from any of the three sequential fetches (`GetOwnLedgerAsync`/`GetOwnEntriesAsync`/`GetTrustByRoleAsync`) bubbles to the shell `ErrorBoundary`.
