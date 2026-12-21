# Practitioner trust ledger (`/practitioner/trust`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/trust` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Practitioner/TrustLedgerPage.razor` (redirect stub) → content now in `src/Web/FlowOS.Web/Components/Shared/Settings/TrustLedgerSettingsBody.razor` |
| **Layout** | PractitionerGateLayout |
| **Auth** | auth (gate) + `AuthorizationPolicies.Practitioner` (RequireRole Teacher, per #1847) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop |
| **Mockup** | *(the prior mockup described the retired standalone-page UI; not superseded with a new one — the target surface is the practitioner Settings ring, per AGENTS.md "never invent a parallel mockup/artifact")* |
| **Эталон** | page-canon §8a "Post-act trust decision", TRC-TRUST-LEDGER-001 |
| **Status** | retired (#2323), re-targeted (#6948) — this route is a permanent redirect to `/me/feed?group=trust`, the private «Довіра» cell (`../../me/feed/spec.md` → «Довіра», mockup `../../me/feed/trust-cell.mockup.html`). The settings-body sections below describe the behaviour the cell inherits; the settings category itself no longer exists |

## Purpose

The practitioner's own view of their **Довіра (trust)** standing: an opt-in "open ledger" onboarding step, then a direction-only summary (Зміцнила/Послабила/Neutral — never a number), a per-role/edge-kind breakdown, and a chronological history of the acts that moved it. This content now lives in the practitioner Settings ring's «Довіра» category, rendered by the extracted `TrustLedgerSettingsBody` component (see `../settings/practice/spec.md` for the sibling «Практика» category this mirrors); the sections below document its rendering/behaviour inline (retained here since the markup/behaviour carried over unchanged, minus the page-level chrome noted in Entry point).

## Entry point — resolved (#2323, ratified by #2315)

This route was **genuinely orphaned** (zero inbound links from any nav/shell/ring — #2311 audit). Ratified resolution shipped: folded into the practitioner **Settings ring** (`/practitioner/settings`) as a new **«Довіра»** category (`TrustLedgerSettingsBody`, `src/Web/FlowOS.Web/Components/Shared/Settings/`), mirroring the existing «Практика» precedent (`PracticeSettingsBody` — see `../settings/practice/spec.md`) — both are private, non-time-relevant depth views the hero deliberately never surfaces publicly (page-canon §5a). `TrustLedgerPage.razor` is now a 10-line deep-link fallback (`Nav.NavigateTo("/practitioner/settings?active=trust")`), the same pattern `PracticeSettingsPage.razor` established for #1890. See page-canon §6 "Practitioner orphan-route resolutions" for the full per-route table.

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
| **active, below the floor** (#4030) | Overall direction reads **Weakened**, and a muted `.tl-info` note below the summary card (the same treatment the no-entries "earned hint" already uses — no new visual pattern) says the balance rests at its floor and the next kept acts restore it before it moves again. Still no number: the state is named in words, never as the debt's size. Without this the surface was indistinguishable from a neutral ledger — direction read Neutral while five kept acts in a row moved nothing, and nothing on screen could say why. |
| forbidden (403) | Not handled by the body itself — relies on `SettingsPage`'s own auth/gate handling (`PractitionerClient.GetOwnProfileAsync` returning null redirects to `/activate`), same as every other settings category. |
| unauthenticated actor | **Changed by the #2323 extraction** — the body has no `NavigationManager` dependency of its own (unlike the retired page, which force-navigated to `/`); an unresolvable actor id degrades to the `NoLedger` state instead, matching `PracticeSettingsBody`'s no-navigation precedent. `SettingsPage` itself already handles the unauthenticated case before any category body renders. |

## Behaviour

- On init (`OnInitializedAsync`, not param-set — the body is mounted once per category activation, same as `PracticeSettingsBody`), fetches the actor's own ledger; `null` means the actor hasn't opened one yet (`NoLedger` state, blocking onboard card). A non-null ledger triggers two further fetches (entry history, per-role breakdown) in sequence.
- "Open ledger" calls `OpenLedgerAsync`, which — on success — flips the page straight into the `Active` view with the freshly-opened (zero-balance) ledger.
- The breakdown groups trust by counterpart role (and, where present, `EdgeKind` — e.g. student→teacher vs student→space) with a per-row **direction word** (`DirectionOf(row.Trust)` → Strengthened/Weakened/Neutral, never the raw `Trust` value itself) and act count.
- **Both the summary and the breakdown read a SIGNED value, not the floored Довіра balance** (#4030). The floor (`trust-economy.md` §5) is on Довіра — the one public number — and this whole surface is self-only (DEC-035/DEC-037, actorId from claims). Feeding it the floored value made Weakened structurally unreachable: `DirectionOf` cannot return it for an input that was clamped to 0 first, so a teacher with three `KnowledgeWeakened` and nothing else rendered «Neutral · 3 acts» — the act count moved and the direction could not. The summary reads `_ledger.SignedSum`; the breakdown rows read the signed per-group sum. Group sums deliberately do not reconcile to the public balance; that balance floors once, over the whole ledger, after this lens is done.
- History entries show act type, date, and a **direction word** (`DirectionOf(entry.EffectiveDelta)`) — the raw `EffectiveDelta` value is never rendered, only its direction.
- **Act type is a localized resource key per `TrustActType` member (#4498)**, not a regex-humanised enum name — the prior approach (`Regex.Replace` inserting spaces before capitals) always rendered in English regardless of the interface language, since there was no resource key per act type at all. Each `TrustLedger.ActType.<Member>` key is looked up directly; a member added to `TrustActType` without a matching resx entry falls back to the same regex-humanised rendering (English-only) rather than an empty string, so a missed translation is visible, not silent.
- **Act counts (the per-role breakdown's `N acts` and the summary's `TrustLedger.ActsRecorded` label) use the Ukrainian three-form plural rule (#4498)**, reusing `ProfileMetaFormatter.Plural` (the same One/Few/Many convention as the profile hero's class/practice-year counts) rather than a single fixed genitive-plural string — which previously read e.g. "1 актів" for every count.

## Discrepancies / backlog

- **Corrected — this page does NOT show Довіра as a raw number.** A prior pass of this spec claimed the summary/breakdown/history rendered raw `Balance`/`Trust`/`EffectiveDelta` values; re-verified directly against the live code (`DirectionOf`/`Modifier` helpers), the page renders **direction only** (`TrustDirection.Strengthened/Weakened/Neutral`, localized as words via `TrustLedger.Direction.*`) everywhere a trust value would appear — the only raw number shown is `_ledger.EntryCount` ("acts recorded"), which is a count, not a trust score. Page-canon §5a's "never numeric" rule is already satisfied live; no M6-hardening blocker exists at the UI layer for this specific claim.
- **History entries render no numeric delta at all** — each entry shows only its direction (via the same `DirectionOf`/`Modifier` helpers), so the previously-flagged "unconditional `+` prefix" bug does not exist in the current code either; that was part of the same stale claim above.
- **Raw exception message shown to the user** on a failed ledger-open, same pattern as `/practitioner/find-space`.
- **No page-level failure state** — an unhandled exception from any of the three sequential fetches (`GetOwnLedgerAsync`/`GetOwnEntriesAsync`/`GetTrustByRoleAsync`) bubbles to the shell `ErrorBoundary`.
