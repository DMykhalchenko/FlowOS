# Create / edit membership plan (`/admin/memberships/plans/new`, `/admin/memberships/plans/{PlanId:guid}/edit`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/memberships/plans/new` (create) and `/admin/memberships/plans/{PlanId:guid}/edit` (edit, same page) |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Memberships/CreateMembershipPlanPage.razor` |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | auth (gate) |
| **Archetype** | Admin (create-form), §4a flat line-fields + action dock |
| **Board** | `canvas/PlanNew.html`, `canvas/PlanNewUnlim.html`, `canvas/PlanNewGift.html`, `canvas/ValidationDesk.html` — via [`board-index.md`](../../../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | page-canon §8 (Admin archetype); component-canon §4a (editing surface) |
| **Status** | new (#3731) |

## Purpose

Give studio staff a surface to sell a membership: name, plan type (visit-count vs unlimited), visit count or validity span, price, and sale status — reached from «Простір → Абонементи» (`/settings?active=membership-plans`)'s «Новий вид абонемента» trigger (create) or a «Види абонементів» row (edit).

## Component inventory

`FlowCreatePanel` (title + parent back-link to `/settings?active=membership-plans`; Save on its bottom action-dock, #2065, mirroring `CreateProductPage`) · `EditForm`+`DataAnnotationsValidator` · `FlowLineField` (Назва) · `FlowSegmented` (Тип: «За кількістю» / «Безліміт») · `FlowFieldRow` with two `FlowLineField`s (Занять — hidden when Безліміт — and Строк, днів) · `FlowLineField` (Ціна, грн) · group «Початок строку» after «Діє на» (board `PlanNewTerms`, DEC-419, #10848): `FlowSegmented` «З дня купівлі» / «З першого заняття», the second opens `FlowLineField` «Не пізніше, днів після купівлі» (`plan-first-visit-within`, 1–60, refused under the field with `membership.plan_first_visit_start_invalid`; «З дня купівлі» sends no rule) · `FlowLineField` (Пауза, днів — `plan-pause-days`; 0 sells no pause, empty keeps the plan without a rule and a pause as before, more than 365 is refused under the field with `membership.plan_pause_invalid`; the hint line says a pause extends the term by the days it lasted; DEC-418, #10847; boards `PlanNew`, `PlanNewUnlim`) · «Діє на» — five `FlowSwitch` rows (Групові · Індивідуальні · Онлайн · Майстер-класи й події · Виїзні заняття, D19-M1 #10464) · `FlowSegmented` (Статус: «У продажу» / «Знято з продажу»). No inline submit button — Save lives on the dock. No danger/delete dock key — a plan is withdrawn via the Status field, never deleted (there is no `DeleteMembershipPlanCommand`; `Deactivate` doesn't revoke issued memberships either, so nothing here is destructive enough to need a two-step confirm).

## Behaviour

**No pre-filled default anywhere (Yoda's correction on #3642, 2026-08-06).** `ValidityDays` and the other numeric fields start **blank**, never seeded with a plausible-looking number: the founder's confirmed pricing today has no duration data, only visit-count and price, so a default here would be a promise the studio never made. `[Required]` on every numeric field enforces this the same way `CreateProductPage`'s does.

**Type segmented control** (`IsUnlimited`). Selecting «Кількість занять» reveals the Visits field (required, `> 0` — `membership.plan_visits_invalid`); selecting «Безліміт» hides it and the submitted `VisitCount` is `0` (the domain holds it at 0 when unlimited — `MembershipPlan.cs`). Mirrors `CreateProductPage`'s `FlowSegmented` pattern one field over.

**Price** is entered in UAH and converted to kopecks via `Money.FromUah` on submit, same as the product form; `<= 0` is rejected client-side before the domain ever sees it (`membership.plan_price_invalid`).

**«Діє на» switches** (`PlanScope`, DEC-241, D19-M1 #10464; board `PlanNew`). Five `FlowSwitch` rows between Price and Status, under a head line «Діє на · видно учням як позначки». Create defaults to Групові only; edit loads the stored set and saves the whole set. At least one of the first four must be on — a plan with only «Виїзні заняття» (stored, not applied until #7346) is refused with `membership.plan_scope_invalid`. The scope is a *plan term copied onto the membership at issue time*, so an edit affects only memberships bought afterwards. The live card lists the chosen areas.

**Group «Подарунок»** (board `PlanNewGift`, D52-X39, DEC-426, #11551; behind `Release.Memberships.Gift`). Follows «Пауза»: head «Подарунок · купують для іншої людини», the switch «Можна купити в подарунок» (off for a new plan: a plan is not put on gift sale unless the seller asks), and — only while it is on — `FlowLineField` «Подарунок дійсний, місяців» (`plan-gift-months`, 6 when switched on, 1–36, refused under the field with `membership.plan_gift_months_invalid`) with the board's note about the term and the return. An edit with the flag off sends no gift offer, so a stored one is kept.

**Group «Пауза»** (boards `PlanNewGift`, `PlanNewTerms`; #10850 carries its head): head «Пауза · продовжує строк», «Днів паузи», the note «Пауза продовжує строк на ці дні. 0 — абонемент без паузи.».

**Group «Умови користування»** (boards `PlanNewGift`, `PlanNewTerms`, #10850, owner 2026-11-18: the text is PER PLAN; behind `Release.Memberships.PlanTerms`). The last group, after «Подарунок»: head «Умови користування · бачить покупець перед оплатою», one `FlowTextarea` «Текст для покупця» (4 rows). Plain text, trimmed, at most 2000 characters (`MembershipPlan.TermsTextMaxLength`), no control characters but a line break and a tab; an over-long text is refused under the field («Умови користування — звичайний текст до 2000 символів.»), blank clears the text. The edit sends it as `PlanTermsEdit` only while the flag is on, so an edit with the flag off leaves a stored text alone. The text is copied onto the purchase at request time; the buy page shows it before payment (layer 3 of #10850).

**Status segmented control** (`IsActive`) — shown on EDIT only (owner 2026-11-18, #8312: a new plan is always on sale, board `PlanNew` draws no «Статус»); a plan is withdrawn, and put back, by an edit. A create takes the domain default «У продажу» (`MembershipPlan.Create` defaults `IsActive: true`); on edit, prefilled from the loaded plan. Unlike the product form (where availability is one field of `UpdateProductAsync`), a status *change* here calls the domain's own **`SetPlanActiveAsync`** as a second step after `UpdatePlanAsync`/`CreatePlanAsync` succeeds — `MembershipPlan` exposes activation as its own command (`SetMembershipPlanActiveCommand`), not a parameter of `UpdateDetails`, so the UI issues two calls rather than inventing a combined one the domain doesn't have. A create only issues the second call when the studio picked «Знято з продажу» explicitly (skipping it when the default holds saves a needless round-trip).

Proper client-side validation throughout: `[Required]` data annotations drive inline `ValidationMessage`s before Save is attempted, mirroring `CreateProductPage`'s reference-quality pattern rather than the checkout/place-order forms' computed-boolean gate.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| forbidden | Dedicated `flow-state-panel` (no tenant resolved) |
| edit, not found | Not-found inline message; form stays empty |
| validation failure | Per-field inline errors via `DataAnnotationsValidator`/`ValidationMessage` |
| mutation success | Navigation back to `/settings?active=membership-plans` — no toast/inline confirmation on this page itself |
| mutation failure | A domain refusal whose key belongs to a field this form draws (`DomainErrorFields`: `name`, `visits`, `validity`, `price`) is drawn **under that field** — `ServerFieldErrors` puts it on the field, `FlowLineField` draws it with its icon and `aria-describedby` (D45-V8, #7650); editing the field clears it. Any other key, and a field key whose input is not on screen (the visits field of an unlimited plan), is the inline `flow-inline-message-error` (localized via `DomainErrorLocalizer`, or generic) |

## Discrepancies / backlog

- No inline success confirmation before navigating away, same posture as `CreateProductPage` — page-canon §8 allows either an inline confirm or a toast, but this page does neither.
- Withdrawing a plan (Status → «Знято з продажу») does not warn that memberships already issued from it are unaffected — `MembershipPlan.Deactivate`'s own doc comment states this, but nothing on this form repeats it to the operator. Recorded, not silently dropped; revisit if it causes real confusion.

**The form summary (D45-V3, #7649 part 2).** The form carries [`FlowFormSummary`](../../../../../components/FlowFormSummary/spec.md): pressing the save key with errors focuses the first invalid field and, from two errors, a summary above the fields names them with a link to each. First adopter; the other forms join by one line each.

**Line «Учні побачать · групові · онлайн»** (board `PlanNew`, owner 2026-11-18, #8312): under the switches below 1024 px, the areas the switches have on in short words; from 1024 px the live card says it («Доступний для»).
