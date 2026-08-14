# Practitioner settings (`/practitioner/settings`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/settings` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/SettingsPage.razor` |
| **Layout** | `MainLayout` (explicit override) |
| **Auth** | auth (base `[Authorize]`, no policy) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop — the canon **editing surface**: full-width ring (component-canon §6a) over the active category's inline body; no Save/Guide/Close dock — each row saves itself. |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-IA-NAV-001, page-canon §5a |
| **Status** | live — matches the #2132 ratified design (corrected #2315; a prior pass of this spec described the pre-migration flat-drum/dock state as still current) |

## Purpose

The practitioner's Account/settings surface reached via the top-bar gear. Per the same ratified IA note as `/me/settings` (2026-07-02, #1890 tracked): `/practitioner/settings/*` is its own independent standalone page, not a shared cross-facet shell — though it renders the same shared `SettingsShell` component as `/me/settings` and `/admin/settings`.

It also implements the **hard onboarding gate** (page-canon §5): a fresh Practitioner lands here with only «Дисципліни» unlocked until disciplines + activation are saved.

**Ratified design (smith, 2026-07-07, #2132; +trust category #2323; +Вигляд #2609) — this is the live behaviour, not a target.** The group selector is `SettingsShell`'s **ring** (component-canon §6a's law), not a flat tab strip. The active group's content is **line-rows**, no full-width buttons, **no Save/Guide/Close dock** — each row saves itself inline. Live tab set: **Безпека · Дисципліни · Практика · Довіра** *(the **«Роль і студії» category was removed #2890** — activation → header account menu, «Колаборації» → teacher-feed assist row; see page-canon §1)* · **Платіжна система/Підписка** *(both only when `ICollaborationClient.IsIndependentAsync` resolves `true` — #2184)* **· Сповіщення · Вигляд · Приватність**. **Вигляд (#2609)** — theme + language line-rows (`AppearanceSettingsBody`), restored here after reversing #2132's original move of the category out of settings into the header; the header itself is now bell + one account-menu trigger (page-canon §1). Wide (≥880px): master-detail (`FlowMasterDetail`, component-canon §6b). «Сповіщення» renders live as `NotificationsSettingsBody` (#2143 — opt-out toggle per notification type, Email channel only; today that's a single row, "Запрошення до співпраці"/`collaboration.invited` #2325, shown only when the actor holds the Teacher facet, empty state otherwise). «Підписка» renders `SubscriptionSettingsBody` (#3221 / 3184a) — the read-only platform-subscription surface (plan/status/renewal-or-trial dates + card safe-refs brand+last-two, honest invoices-deferred-to-#334), now that the billing engine (#3180) shipped; supersedes the #2142 honest-stub. «Приватність» renders live as `PrivacySettingsBody` (#2144 — minimal GDPR self-service MVP: request-a-copy-of-my-data / request-account-deletion; shared verbatim with `/me/settings` and `/admin/settings`).

**«Платіжна система» (#2141/#2347) shipped live — `PaymentsSettingsBody`.** Per-tenant "bring your own payment provider credential", shared verbatim with `/admin/settings` — one tonal-hairline group per provider (Monobank, LiqPay), the twin of `TelegramSettingsBody`'s connect/disconnect shape. **Not connected:** a credential `FlowLineField` (masked input) + Під'єднати. **Connected:** status line-rows — Стан (Під'єднано), Виплати (`PayoutDestination.MaskedAccountDisplay` only, INV-PAY-015) with a Змінити/Додати action — plus Оновити токен (rotate) and Від'єднати (destructive). Disconnect/rotate reject with `payment.provider_disconnect_blocked_pending_payments` while a Pending payment exists (INV-PAY-012), surfaced inline. Credential plaintext/ciphertext is never rendered (INV-PAY-010).

## Component inventory

`SettingsShell` (`FlowRing Variant="Settings"` + `FlowMasterDetail`, the shared ring shell also used by `/me/settings` and `/admin/settings`) · `SecuritySettingsBody` (`security`) · `RolesSettingsBody` (`role` — **live-wired**, contrary to a prior pass of this spec) · `DisciplineMultiSelect (Inline mode, FlowOS#4104)` + an inline hard-gate guide banner + a `FlowButton` save row (`disciplines`) · `PracticeSettingsBody` (`practice`) · `TrustLedgerSettingsBody` (`trust` — **new, #2323**, folded in from the retired `/practitioner/trust` route; private read-only Довіра depth view, mirrors `PracticeSettingsBody`'s precedent) · `NotificationsSettingsBody` (`notifications` — **new, #2143**, reuses the `NotificationPreference` domain/application layer built for `/admin/notifications/preferences`, recipient scoped as `actor:<guid>` per #2325's scheme) · `PaymentsSettingsBody` (`payments` — **new, #2347**, shared with `/admin/settings`, reuses the Payments-module domain/application layer built for #2344/#2345/#2346) · `PrivacySettingsBody` (`privacy` — **new, #2144**, shared with `/me/settings` and `/admin/settings`) · `SubscriptionSettingsBody` (`subscription` — **new, #3221/3184a**, read-only platform-subscription surface, reads through the ADR-0014 scope-isolated `ISubscriptionBillingClient`; independent-practitioner-gated). There is no dock and no flat `SettingsDrum` — both retired.

## Behaviour

- `RefreshCategories()` builds the ring dynamically: **Security · Disciplines · Practice · Trust** always (~~Role & studios~~ **removed #2890**); **Payments · Subscription** only when `_isIndependent` (`ICollaborationClient.IsIndependentAsync` — no `Active` `StudioCollaboration` for the actor) resolves `true`, defaulting to hidden while the read is in flight so a studio-employed practitioner never sees them flash (#2184); **Notifications · Privacy** always.
- **Hard gate**: if `ShellGate.HardGateActive` (no disciplines saved / profile not activated), `OnInitialized` forces the active category to `disciplines`, and every other category is marked `Locked: true` (inert in the ring, disabled in the master list). There is no dock, so there is no Close key to disable.
- Selecting a category is blocked while the hard gate is active, except for `disciplines`.
- The `disciplines` category shows an inline guide banner only while the hard gate is active, then `DisciplineMultiSelect (Inline mode, FlowOS#4104)` and a save row (`FlowButton`, labelled "Save"/"Save and activate" depending on hard-gate state). `SubmitDisciplinesAsync` calls `SetDisciplinesAsync` + `ActivateProfileAsync`, clears the gate (`Gate.MarkCleared()`, `ShellGate.SetHardGate(false)`), and navigates to `/practitioner/profile`.
- No dock lifecycle to dispose — the page has no `IDisposable`/dock-unsubscribe code; the dock-based surface this spec previously described is gone, not re-armed differently.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| hard gate (first-run, no disciplines/activation) | Every category but Disciplines locked (inert in the ring, disabled in the master list). No dock exists, so there is no Close key to disable. |
| initial loading (profile fetch) | `Onboarding.Loading` text while `_loading` (during `OnInitializedAsync`'s profile fetch), only inside the `disciplines` category body. |
| no profile found | Redirects to `/activate` — no in-page empty state. |
| validation failure (disciplines save) | `InvalidOperationException.Message` surfaced via `DisciplineMultiSelect (Inline mode, FlowOS#4104)`'s `Error` parameter. |
| mutation pending | `_saving` flag guards double-submit on the disciplines save path only. |
| other categories (security/role/practice/trust/payments/subscription/notifications/privacy) | No page-level loading/error/success state — delegated to their own body components. |

## Discrepancies / backlog

- **Corrected (#2315) — «Роль і студії» IS wired live.** A prior pass of this spec claimed `RolesSettingsBody` had no live wiring and only `security`/`disciplines`/`practice` existed in `_categories`; re-verified directly against the live code, `("role", ...)` is unconditionally in `RefreshCategories()`'s id list and the switch has a live `case "role": <RolesSettingsBody />` — this category has been reachable all along. This correction matters beyond this file: **#2325** (linking `/practitioner/collaborations` from this category) depends on it being wired, and it is.
- **«Сповіщення» shipped (#2143)** — real body, not a stub; reuses existing Notifications-module domain/application code (no new commands/queries needed, contrary to this task's original description — see PR notes). Only one notification type is wired end to end today (`collaboration.invited`, #2325); more types arrive with #1964/#1965/#1967 without needing a body-shape change.
- **«Платіжна система» shipped (#2141/#2347)** — real body (`PaymentsSettingsBody`), not a stub; backed by the Payments-module domain/application layer built for #2344/#2345/#2346. Still gated live per #2184's independence check.
- **«Підписка» shipped read-only (#3221 / 3184a) — supersedes the #2142 honest-stub.** The stub was correct *while there was no billing engine*; the platform-billing lifecycle (#3180 — Subscription aggregate, LiqPay adapter, webhook reconcile, renewal/dunning) has since shipped, so this tab now renders the real `SubscriptionSettingsBody`: the subject's own subscription state (free/trialing/active/past-due/suspended/cancelled), renewal/trial/active-until dates, and card safe-refs (brand + masked last-**two**, **no expiry** — the LiqPay callback discloses no more, premise-checked #3221). Invoice history is honestly deferred (no backing data until #334). It is **read-only** in this slice — convert/fix/restore/reactivate/cancel CTAs are slice b (#3184). Gated live per #2184's independence check. Concrete plan/price catalogue remains owner-config (the comparison page #3183), not hardcoded here.
- **«Приватність» shipped (#2144)** — real body (`PrivacySettingsBody`), not a stub; minimal GDPR MVP (export/deletion request tracking only, no automated fulfillment pipeline — deferred).
