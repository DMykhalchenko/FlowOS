# BillingSettingsBody — spec

| field | value |
|---|---|
| **Type** | `BillingSettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/BillingSettingsBody.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §4a (editing surface — settings, no dock) · §6a (`AssistRow` for a forward-nav action) · [`../FlowAccordion/spec.md`](../FlowAccordion/spec.md) (the section primitive) |
| **Page canon** | [`../../pages/settings/spec.md`](../../pages/settings/spec.md) — the «Білінг» category (`teacher-billing` / `space-billing`); page-canon §5a (settings row-law) |
| **Hosts** | [`../SubscriptionSettingsBody/spec.md`](../SubscriptionSettingsBody/spec.md) (section «Підписка») · [`../PaymentsSettingsBody/spec.md`](../PaymentsSettingsBody/spec.md) (section «Платіжна система») |
| **Primitives** | `FlowAccordion` (§4a) · `AssistRow` (§6a) |
| **Issue** | #6953 (merge підписка + платежі into one «Білінг» category) · epic #6941 · spec task #6942 |
| **Status** | **built #6953.** Replaces the #6951 interim where `SettingsPage` stacked `SubscriptionSettingsBody` + `PaymentsSettingsBody` under both billing nodes. No mockup — like `SecuritySettingsBody` (#6952), the merge is a composition of already-ratified bodies, so this prose + the two hosted specs are the canon artifact; a parallel mockup is not invented (AGENTS.md hard gate). |

## Purpose

The single **«Білінг»** settings-category body. Before #6953 the tree stacked two separate bodies under
the one billing category (`docs/ui/pages/settings/spec.md` → «Interim categories», the row naming
#6953); this body is the merge the spec promised — one component the tree renders, structured as a
`FlowAccordion` stack.

«Білінг» = **підписка + платежі in one category** (owner design registry 2026-10-04,
`docs/ui/pages/settings/spec.md`). The plan-comparison / tariffs page stays its own route, linked from
here (see *Tariffs link*).

## Composition, not dissolution — why

This body **wraps the two existing bodies unchanged**, one per accordion section; it does not re-implement
their markup or logic. The acceptance bar for #6953 is "nothing lost" — every field and action of both
bodies must survive the move — and `SubscriptionSettingsBody` / `PaymentsSettingsBody` are both
invariant-dense (deferred-cancel inline confirm, signer-identity + КЕП signing requests capped at 5
attempts, per-provider credential shapes, the one-way-door Pro-disconnect notes, twelve `MapError`
codes…). Dissolving them into one flat body would put every one of those invariants at risk of a silent
drop. Wrapping them does not.

This is the precedent `SecuritySettingsBody` set (#6952): an accordion §5a body that delegates a whole
section to an existing `*SettingsBody` (there, `<PrivacySettingsBody/>`). «Білінг» is the second such
use. §5a's inline-save row-law is **unchanged** — each row inside each section still saves itself, no
section carries a page-level dock.

"One body" is therefore satisfied at the tree boundary: `SettingsPage` renders ONE `BillingSettingsBody`
where it stacked two bodies before. The two hosted bodies keep their own specs; this body governs the
category they now live in.

## Accordion structure

| Section | Label key | Body | Persona |
|---|---|---|---|
| Підписка | `Billing.Section.Subscription` | `<SubscriptionSettingsBody Tenant=… />` | both (null = independent teacher, set = studio) |
| Платіжна система | `Billing.Section.Payments` | `<PaymentsSettingsBody Tenant=… />` | both; the studio-only fiscal / timing / trial groups render only when `Tenant` is set |

Followed by a persistent `AssistRow` to the tariffs route (*Tariffs link*).

**Both sections default OPEN.** There are only two, and the legacy `payments` and `subscription`
deep-links BOTH now resolve to this one category (`docs/ui/pages/settings/spec.md` redirect table —
`/practitioner/settings` & `/admin/settings` `payments`/`subscription` → `teacher-billing` /
`space-billing`), with the sub-section intent collapsed away at the remap. Collapsing either section by
default would hide a surface an old link used to land on directly — a discoverability regression the
merge must not introduce. The accordion therefore gives the category labelled, collapsible structure
without hiding anything on arrival; a person may collapse what they do not need. (Contrast
`SecuritySettingsBody`, which defaults collapsed and opens the one section a redirect or held gate
concerns — it has six sections and a hard gate that targets one; «Білінг» has two and no gate.)

## Persona split

The single `TenantId? Tenant` parameter — forwarded verbatim to both child bodies, which already
discriminate on exactly it:

- **null → independent teacher** (practitioner subject). `SubscriptionSettingsBody` resolves the actor
  from auth; `PaymentsSettingsBody` renders only the provider rails (no fiscal-email / час оплати /
  пробне groups — those are `@if (Tenant is not null)`). Tariffs link → public `/pricing`.
- **set → studio** (tenant subject + fiscal group). Both bodies take the tenant subject; the studio-only
  groups render. Tariffs link → `/admin/settings/billing/plans` (Host-only `StudioStaff`).

There is no visual divergence in the subscription section; the divergence is entirely in the payments
section's studio-only groups (documented in [`../PaymentsSettingsBody/spec.md`](../PaymentsSettingsBody/spec.md)).

## Tariffs link

The plan-comparison page stays its own route (`docs/ui/pages/settings/spec.md` — O1: "Stays own route,
linked from Простір → Біллінг"; [`../../pages/admin/settings/billing/plans/spec.md`](../../pages/admin/settings/billing/plans/spec.md)).
«Білінг» carries the **persistent** link to it — an `AssistRow` (`crown`, `Billing.Tariffs.Link` /
`Billing.Tariffs.LinkDetail`), present regardless of plan state. This is distinct from the
`SubscriptionSettingsBody` «Розблокувати Pro» assist row, which is conditional on `!GrantsPro`; the DoD
asks for a link that is always present, so it lives here, not only inside the subscription section.
Href: studio → `/admin/settings/billing/plans`, independent teacher → `/pricing` (the plan page is
`StudioStaff`-gated and a practitioner cannot reach it).

## «час оплати» / «пробне» (interim) — #6953 → #6957

The ratified end-state moves **«час оплати»** (payment-timing policy) and **«пробне заняття»** (trial
policy) OUT of «Білінг» into a «Заняття» (`space-bookings`) category — `docs/ui/pages/settings/spec.md`
row H11 ("час оплати + пробне → Простір → Заняття") and the `space-billing` contents list, which omits
them. **But `space-bookings` does not exist yet — it is #6957, unbuilt.**

Per the spec's own interim discipline ("existing categories are carried… as they are — each one's
removal or move belongs to another child of the epic, and dropping them here would have made the feature
they serve unreachable in between"; the cancellation window likewise "stays inside Профіль простору
until #6957 splits it"), these two policy groups **stay in «Білінг» until #6957 splits them out**. They
render here via `PaymentsSettingsBody` (studio-only, unchanged). Removing them now would lose two live
studio controls, violating #6953's "nothing lost" bar.

**Handoff to #6957:** when «Заняття» (`space-bookings`) is built, move the `payment-timing` and
`trial-class` groups out of `PaymentsSettingsBody` into it; «Білінг» keeps providers, terminals,
payouts, fiscal-email, and the whole subscription section. Flagged for owner veto — the interim
placement is canon-grounded, not a new decision, but it is called out so a reviewer can object.

## «Нічого не загублено» — the acceptance inventory

Because this body wraps the two existing bodies unchanged, "nothing lost" reduces to "both bodies are
rendered for the right persona, and the tariffs route is linked". The exhaustive field/action lists live
in the two hosted specs; the merge adds only the two section headers, the default-open choice, and the
persistent tariffs link. The «було → стало» rows this body closes: **H11** (payments — providers,
terminals, payouts, fiscal-email; плюс час оплати/пробне interim) and **H13** (subscription — plan,
cancel, payment method, signer person + КЕП signing requests, invoice history), and their
independent-teacher twins **T10 / T11**. `O1` (the tariffs route) stays linked, not absorbed.

## Required states

Delegated to the two section bodies (each carries its own loading / empty / error / ready states). This
container adds none of its own — it is structure (two accordions + a link), not a data surface.

## Discrepancies / backlog

- **#6957 / #6978** — «Заняття» (`space-bookings`): час оплати + пробне move there; see *«час оплати» /
  «пробне» (interim)* above.
- **No mockup** — see Status. The merge composes already-ratified, already-mocked bodies; a parallel
  mockup scoped to a composition change would be exactly what the canon-check hard gate warns against.
- The accordion default-open choice and the interim placement of час оплати/пробне are flagged above for
  owner confirmation or veto.
