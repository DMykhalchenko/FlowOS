# CrmClientDetail — spec (folded)

| field | value |
|---|---|
| **Type** | `CrmClientDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/CrmClientDetail.razor` |
| **Status** | **folded** → see [`FlowFeedItem`](../FlowFeedItem/spec.md) |

CRM projection expanded (detail = same item expanded, §6).

This component is **not a separate blueprint** — its behaviour is documented under **[FlowFeedItem](../FlowFeedItem/spec.md)**. Retire/migrate per the consolidation (component-canon; #1881 summary).

## Content rule — no-membership stated once, not by both the chip and the section (#5733)

#5608 turned the third stats-strip chip into a visits-left count so it would stop restating the
Абонемент section's "does this client hold one" fact — but only for a client that HAS a usable
membership. For a client with none, the chip still fell through to `ClientCard.NoMembership`
("Без членства"), and the Абонемент section's own empty state renders the identical string right
below it — the same restatement #5608 set out to remove, just moved to the other branch of the
same `switch`. The chip's null case now renders `—`: it is a "visits left" stat with nothing to
report, not a second assertion of the membership fact the section below already states once.

## Content rule — visits-left stat, not a restated membership status (#5608)

The third stats-strip chip used to restate the Абонемент section's own "does this client hold one"
fact a second time — a status label ("Активний"/"Немає абонемента") under an "Абонемент" heading,
directly above the Членство section saying the same thing again in different words. It now shows
**visits remaining on the same membership** the section marks as next (`Card.ActiveMembership`,
already the head of `UsableMemberships` in consumption order — see the memberships rule below), under
the `ClientCard.StatMembershipVisits` label. That label existed, unwired, since #1716 replaced the
original visits-remaining chip with the status restatement; this restores its original purpose instead
of adding a new one. `ClientCard.MembershipActive` is now unused. An unlimited membership shows
`ClientCard.MembershipUnlimited` ("Безліміт") here instead of `RemainingVisits`, which the Memberships
domain holds at 0 by construction for such a plan (`Membership.cs`) — never a real count.

**Label text — "Залишок візитів", not bare "Візити" (#5824).** #5608 fixed what the chip *shows*
(visits remaining on the active membership) but left the `ClientCard.StatMembershipVisits` label
text itself — bare "Візити" ("Visits") — reading as a second, duplicate visit count next to the
"Сесії" chip immediately to its left. For a client with confirmed session history but no usable
membership, that ambiguity turned the chip's `—` into "the app lost this client's visit history"
instead of its intended "no membership to draw remaining visits from." The uk label is now "Залишок
візитів" ("Visits remaining"), matching the en resx's existing "Visits left" — the en string was
already unambiguous and is unchanged.

## Content rule — phone backfill on read, not only on link (#5608, extending #5503)

#5503 made `Client.Link` copy the actor's confirmed phone onto a blank `Client.Phone`, but only at the
moment `Link` runs — a client linked before that fix shipped, or whose account phone was confirmed only
afterwards, never receives it, since nothing re-invokes `Link` on an existing link. `CrmAdminClient.
GetClientCardAsync` now re-runs that same backfill (`BackfillClientPhoneCommand` → `Client.Link` again,
idempotent) lazily when it finds a linked client with a blank CRM `Phone` and a confirmed account
number, and reflects the backfilled number in that same card response. This is still copy-on-link, not
the read-through #5503 weighed and the owner declined (no live cross-module display, no ongoing
disclosure beyond what a fresh link would already persist) — only *when* the one-time copy happens
changes, from "at link time only" to "at link time, or lazily the next time the card is opened."

**Backfilled through `AccountPhoneKey`, not the raw Identity column (#5733).** A backfill copied
`user.PhoneNumber` verbatim, and that column is not guaranteed to already be E.164 — a write path
can land a value there without a leading `+`, and CRM's own `PhoneNumber.NormalizePhone` only
*preserves* a leading `+` that is already present, it does not add one. `CrmAdminClient` now runs
the account phone through `AccountPhoneKey.TryCreate` before handing it to
`BackfillClientPhoneCommand` (and before showing it on this same card read), so the CRM copy lands
in the same canonical form the account key defines rather than whatever spelling Identity happened
to be holding.

## Content rule — memberships (#3802)

The *frame* stays FlowFeedItem's (§6, Контекст/Суть/Подробиці). This section records only what the frame cannot: **how many** membership rows the detail shows, and **which** one it marks. Written spec-first here because `flowos canon CrmClientDetail` resolves to this file, so it is where the next reader looks.

A client may legitimately hold **several** memberships at one studio at the same time — the `(TenantId, ClientId)` index is deliberately not unique (owner ruling on #3642). Therefore:

- **Every currently-valid membership is its own row**, with its own remaining-visit count and expiry. Never collapsed to one, never summed into a combined total — the same rule `/me/profile` follows for the client's own view (#3744).
- **The row a booking would actually draw from is marked**, and "actually" is not a guess: it is whichever `GetUsableMembershipQuery` selects — earliest `ValidUntil` first (owner ruling 2026-07-20), tie-broken by earliest `PurchasedAt` (#3744). The card orders rows the same way, so the marked row is first.
- **Validity is asked of the domain, not inferred from the status string.** A membership can read `Active` and still be unusable today (outside its window, or exhausted); `Membership.IsValidOn` is the only authority. A card that filters on `Status == "Active"` shows an operator an entitlement the booking path will refuse.
- When the client holds none that are valid, the region says so rather than disappearing — "no membership" is an answer the operator needs (the client pays per class), not an absence.

**What this replaced, and why it mattered:** the card sorted `OrderByDescending(m => m.ValidUntil)` and rendered a single row — so it showed the **latest**-expiring membership while consumption draws the **soonest**-expiring. The operator and the booking path disagreed about which membership was in play, and any second membership was invisible entirely (#3802).

## Content rule — FlowPlate quick actions (#4805, extended #5245)

The FlowPlate's «Записати» action (`OnBookClick`) is now wired: `ClientDetail` forwards it to a
navigation into `/admin/bookings/new?clientId={ClientId}`, which renders the client locked rather than
through `FlowClientPicker` — same shape as «Оплата»'s existing `RecordPaymentSheet` hand-off (#4797).

A fifth action, «На навчання» (`OnEnrolClick`, #5245), joins the plate: `ClientDetail` forwards it
to `EnrolSheet`, the client locked the same way. Full reasoning for why these five body actions are not
dock keys lives in [`DetailSheet/spec.md`](../DetailSheet/spec.md) → *Body handoffs are not dock keys*,
since the family's dock-vs-body law is documented there, not per member.

Its label is held to the same one-line weight as its four siblings (1–2 short words): the earlier
«Записати на план навчання» wrapped across three lines in the plate's fixed-width key (#6338).

## Content rule — verified contact channels (#4789)

The Контакт section shows email and phone as plain text today. This turns the value itself into a
**contact action** (`mailto:`/`tel:` link, or a Telegram message button), but only when the platform
holds affirmative proof of that channel — an unverified channel stays exactly the plain text it is today:

- **Email** — the email text becomes a `mailto:` link when `ClientCardModel.IsEmailConfirmed` is true
  (the client's `FlowOSUser.EmailConfirmed`, ASP.NET Identity's own field); otherwise plain text, unchanged.
  **No email, no row (DEC-133, #5894)** — a client who booked with a phone-keyed account has no email at
  all; the row is omitted, exactly as the phone row already is when there is no phone.
- **Phone — `tel:` renders whenever a phone number exists, verified or not (owner ruling, 2026-09-06,
  #5232).** This **narrows** the 2026-08-30 ruling below; it does not overturn it — see the dated note
  right after this list for what changed and why. `ClientCardModel.IsPhoneVerified` is no longer read by
  this row's rendering; the field is kept (still resolved, still correct) because deleting it moves the
  UserManager composition in `CrmAdminClient.GetClientCardAsync`, which is out of this additive change's
  scope, not because it drives anything today. The row itself still only renders when
  `!string.IsNullOrWhiteSpace(Card.Phone)`.
- **Telegram — unchanged, deliberately out of #5232's scope.** A row renders, with a message action,
  only when `ClientCardModel.IsTelegramConnected` is true (an Active `TelegramIdentityBinding` for the
  client's linked actor) **and** `OnMessageClick.HasDelegate`. **The second half of that gate is never
  satisfied today** — `OnMessageClick` is declared on this component but no caller in the codebase wires
  it (`FeedPage.razor`'s `<ClientDetail>` passes `OnBookClick`/`OnPaymentClick` only), so the Telegram row
  — and the FlowPlate's «Написати» button, which shares the same callback — render nothing for *any*
  client, connected or not. That is a real, separate defect (a "message this client" feature that does
  not exist yet, not a verification-gate question), tracked as #5239 rather than folded into #5232's
  additive, phone-only scope.
- **Email is unchanged.** `IsEmailConfirmed` still gates the `mailto:` link exactly as the 2026-08-30
  ruling describes — #5232's owner request named phone and Telegram only.
- **The 2026-08-30 ruling still stands for Telegram and email: an unverified/unconnected channel there
  renders NO action, never a disabled button, never an "invite to connect" affordance.** #5232 changed
  only the *predicate* phone's `tel:` link is gated on (existence, not verification) — the ruling's own
  reasoning (no dead button, no new "connect" product surface invented here) is untouched, and still
  governs Telegram and email exactly as written.
- **`Client.LinkedActorId` no longer gates the phone action.** It still gates `IsEmailConfirmed` and
  `IsTelegramConnected` — an unlinked (walk-in/staff-entered) client has no `FlowOSUser`/`PlatformActorId`
  to check either against, so those two stay `false`. Phone is different: the number itself is captured
  directly on `Client` regardless of any linked account, which is exactly why gating its *display* on an
  unrelated account-linking fact was the reported defect — most of a studio's clients are exactly this
  case (walk-in, no platform account, a phone number on file).
- The Telegram action reuses the existing `OnMessageClick` callback (declared on this component since
  #1631, previously unwired) rather than a new parameter — both are "message this client"; the row itself
  still only renders when `OnMessageClick.HasDelegate` (never a dead button, #2067).
- **Composition happens in the Web layer, not the CRM module** — `CrmAdminClient.GetClientCardAsync`
  resolves `EmailConfirmed`/`PhoneNumberConfirmed` via `UserManager<FlowOSUser>` and Telegram connection
  via `ITelegramIdentityBindingRepository.FindActiveByActorIdAsync` (a **read-only** query — deliberately
  not `ITelegramConnectClient.GetAsync`, which mints a fresh one-time invite code as a side effect on every
  call when not connected; a card view must never issue Telegram invite codes as a side effect of being
  opened). CRM's own domain/commands are untouched.
