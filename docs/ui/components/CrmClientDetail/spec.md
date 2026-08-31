# CrmClientDetail — spec (folded)

| field | value |
|---|---|
| **Type** | `CrmClientDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/CrmClientDetail.razor` |
| **Status** | **folded** → see [`FlowFeedItem`](../FlowFeedItem/spec.md) |

CRM projection expanded (detail = same item expanded, §6).

This component is **not a separate blueprint** — its behaviour is documented under **[FlowFeedItem](../FlowFeedItem/spec.md)**. Retire/migrate per the consolidation (component-canon; #1881 summary).

## Content rule — memberships (#3802)

The *frame* stays FlowFeedItem's (§6, Контекст/Суть/Подробиці). This section records only what the frame cannot: **how many** membership rows the detail shows, and **which** one it marks. Written spec-first here because `flowos canon CrmClientDetail` resolves to this file, so it is where the next reader looks.

A client may legitimately hold **several** memberships at one studio at the same time — the `(TenantId, ClientId)` index is deliberately not unique (owner ruling on #3642). Therefore:

- **Every currently-valid membership is its own row**, with its own remaining-visit count and expiry. Never collapsed to one, never summed into a combined total — the same rule `/me/profile` follows for the client's own view (#3744).
- **The row a booking would actually draw from is marked**, and "actually" is not a guess: it is whichever `GetUsableMembershipQuery` selects — earliest `ValidUntil` first (owner ruling 2026-07-20), tie-broken by earliest `PurchasedAt` (#3744). The card orders rows the same way, so the marked row is first.
- **Validity is asked of the domain, not inferred from the status string.** A membership can read `Active` and still be unusable today (outside its window, or exhausted); `Membership.IsValidOn` is the only authority. A card that filters on `Status == "Active"` shows an operator an entitlement the booking path will refuse.
- When the client holds none that are valid, the region says so rather than disappearing — "no membership" is an answer the operator needs (the client pays per class), not an absence.

**What this replaced, and why it mattered:** the card sorted `OrderByDescending(m => m.ValidUntil)` and rendered a single row — so it showed the **latest**-expiring membership while consumption draws the **soonest**-expiring. The operator and the booking path disagreed about which membership was in play, and any second membership was invisible entirely (#3802).

## Content rule — FlowPlate quick actions (#4805)

The FlowPlate's «Записати» action (`OnBookClick`) is now wired: `ClientDetail` forwards it to a
navigation into `/admin/bookings/new?clientId={ClientId}`, which renders the client locked rather than
through `FlowClientPicker` — same shape as «Оплата»'s existing `RecordPaymentSheet` hand-off (#4797).
Full reasoning for why these four body actions are not dock keys lives in
[`DetailSheet/spec.md`](../DetailSheet/spec.md) → *Body handoffs are not dock keys*, since the family's
dock-vs-body law is documented there, not per member.

## Content rule — verified contact channels (#4789)

The Контакт section shows email and phone as plain text today. This turns the value itself into a
**contact action** (`mailto:`/`tel:` link, or a Telegram message button), but only when the platform
holds affirmative proof of that channel — an unverified channel stays exactly the plain text it is today:

- **Email** — the email text becomes a `mailto:` link when `ClientCardModel.IsEmailConfirmed` is true
  (the client's `FlowOSUser.EmailConfirmed`, ASP.NET Identity's own field); otherwise plain text, unchanged.
- **Phone** — the phone text becomes a `tel:` link when `ClientCardModel.IsPhoneVerified` is true;
  otherwise plain text, unchanged. `IsPhoneVerified` is `null` when the client has no phone at all
  (nothing to verify), distinct from `false` (has a phone, not yet confirmed) — the row itself already
  only renders when `!string.IsNullOrWhiteSpace(Card.Phone)`.
- **Telegram** — a new row renders, with a message action, only when `ClientCardModel.IsTelegramConnected`
  is true (an Active `TelegramIdentityBinding` for the client's linked actor). No row at all otherwise.
- **A channel that is not yet verified/connected renders NO action and (Telegram) no row at all —
  owner ruling, 2026-08-30.** Explicitly rejected: a disabled/greyed button (conflicts with this
  component's own "never a dead button" convention, #2067) and an "invite to connect" affordance (new
  product behavior beyond this task's additive-only framing). Connecting Telegram happens elsewhere
  (the client's own `/me/settings` → Сповіщення, already shipped, #2570) — this card only ever *reads*
  connection state, never mints an invite from here.
- **All three flags require `Client.LinkedActorId`** — an unlinked (walk-in/staff-entered) client has no
  `FlowOSUser` and no `PlatformActorId` to check, so all three flags are `false`/`null` and the card shows
  exactly what it shows today (plain text, no actions).
- The Telegram action reuses the existing `OnMessageClick` callback (declared on this component since
  #1631, previously unwired) rather than a new parameter — both are "message this client"; the row itself
  still only renders when `OnMessageClick.HasDelegate` (never a dead button, #2067).
- **Composition happens in the Web layer, not the CRM module** — `CrmAdminClient.GetClientCardAsync`
  resolves `EmailConfirmed`/`PhoneNumberConfirmed` via `UserManager<FlowOSUser>` and Telegram connection
  via `ITelegramIdentityBindingRepository.FindActiveByActorIdAsync` (a **read-only** query — deliberately
  not `ITelegramConnectClient.GetAsync`, which mints a fresh one-time invite code as a side effect on every
  call when not connected; a card view must never issue Telegram invite codes as a side effect of being
  opened). CRM's own domain/commands are untouched.
