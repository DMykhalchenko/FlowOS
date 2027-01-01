# Activating a gift (`/gift/{Code}`) — page spec

| field | value |
|---|---|
| **Route** | `/gift/{Code}` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Public/GiftRedeemPage.razor` (#11551); what it draws is `GiftRedeemView` of `FlowOS.Web.UI`, shared with the app (#14024) |
| **Layout** | `ReadingLayout` — no site header, no footer; the page draws the board's top row with the wordmark alone, no «‹ Назад» (a link from a message has nowhere to go back to) |
| **Auth** | **anon** to read; the one converting key signs in first (`/account/sign-in?returnUrl=/gift/{Code}`) and comes back |
| **Archetype** | Tenant-Mobile (conversion surface), the frame of `../../s/[Slug]/buy/[PlanId]/spec.md`; from 768 px the same page in a 560 px column |
| **Board** | `GiftRedeem*` and `DeskGiftRedeem` — via [`board-index.md`](../../../redesign/board-index.md) |
| **Release flag** | **none** — `Release.Memberships.Gift` hides only the sale (D52-X39c): a gift already sold is activatable with the flag off |
| **Status** | built |

Trace ID: TRC-DOM-GIFT-MEMBERSHIP-001
Related: D52-X39, D52-X39c, D52-X39d, D52-X39e, D52-X39f, DEC-426

## Component inventory

`GiftRedeemView`: `GiftCard` (shared with the purchase page), its own head, two term rows and foot keys.

**In the app** (#14024): the same view at the same address, a step with no head and no dock. Only for a person who is signed in; for one who is not, the link opens the page of the site, which keeps the gift through the sign-in. «Обрати заняття» opens the sheet of classes of the space (`/s/{slug}?sheet=sched`), because the app has no `/s/{slug}/classes`.

## Required states

One frame; the state picks the head, the card and the keys.

| State | Board | When | Card | Keys |
|---|---|---|---|---|
| offer, signed in | `GiftRedeem`, `GiftRedeemNoName`, `GiftRedeemNoWish`, `GiftRedeemUnlim` | the gift can be activated | full | «Активувати», under the consent line |
| offer, not signed in | `GiftRedeemSignIn` | the same, anonymous | full | «Увійти й активувати», under the consent line |
| activated | `GiftRedeemDone`, `GiftRedeemDoneUnlim` | this press made the membership; under the term rows, who it is from and that they were told | full | «Обрати заняття» (`/s/{slug}/classes`) |
| mine | `GiftRedeemMine`, `GiftRedeemMineSuspended` | the viewer activated it earlier | faded | «Обрати заняття»; a space that is not active — «На головну», and the lead says only when it was activated |
| taken | `GiftRedeemTaken` | activated from another account; an anonymous visitor reads this too | faded | «На головну» |
| expired | `GiftRedeemExpired` | stored `Expired`, or past its date and not swept yet | faded | «На головну» |
| refunded | `GiftRedeemRefunded` | stored `Refunded` | faded | «На головну» |
| blocked | `GiftRedeemBlocked`, `GiftRedeemSuspended` | the gift is open, but the space is not active or the viewer is a blocked client of it | faded | «Сторінка простору» (`/s/{slug}`), «На головну»; a space that is not active — only «На головну», and the lead names no contacts |
| error | `GiftRedeemError` | a press failed unexpectedly; nothing changed | faded | «Спробувати ще раз» |
| unknown | `GiftRedeemUnknown` | the text is not a code, or no gift has it | none | «На головну» |
| too many | `GiftRedeemTooMany` | the address asked too often (60 lookups in 15 minutes) | none | «На головну» |

## Behaviour

- **The brake holds past the first render.** The page is initialised twice and only the first pass has the request: the verdict is kept across the circuit start, and a navigation inside an open circuit is counted against the address the circuit was opened from (#11604).
- **The code is the whole credential** (DEC-426 item 3): anyone who holds the link may activate, the buyer too; «Кому» is a label, never a check.
- **Head.** «{giver} дарує вам {what}», or «Вам подарунок — {what}» when the buyer has no name fit to show: a phone number, a masked number or an e-mail address is withheld. «{what}» is the visit count, or the
  plan's name for an unlimited plan. Under it, «У {space} · {what it covers}»; an unlimited plan that covers everything says «усі заняття».
- **Terms are the purchase's**, never the live plan's. The term runs from the activation, or from the first class when the plan sold it so.
- **Activation** (`IGiftRedemptionClient`): the state is judged first, so a gift that cannot be activated makes no client record; then the recipient's client record in the space, made as a membership purchase
  makes one (a blocked record — by account or by the account's e-mail —, an erased one and one bound to another account refuse as «Зверніться до простору» and are not linked; losing a race to create it reads the winner's); then `ActivateMembershipGiftHandler`, once per gift under
  concurrent presses. The membership's term starts on the space's calendar day.
- **The buyer is told** (D52-X39e): `MembershipGiftActivated` writes one «Інфо» notice to the buyer, in the app only — «Подарунок активовано · Кому: {name on the gift} · {plan} · {space}»
  (`MembershipGiftActivatedNotificationHandler`); no push, no e-mail, nothing to the space, the activating account is not named, and the row opens nothing (no board draws a destination). The done state
  says it: «Подарунок від: {giver}. Ми повідомили, що ви його активували.», or, with no name fit to show, «Ми повідомили того, хто подарував, що ви його активували.»
- **A new account comes back.** A first phone registration passes the name gate and returns to the gift (`RegistrationReturnCookie`).
- **The way back** (owner 27.11, #11551): expiry records the buyer's money as owed back («Подарунок не активовано»), and the space pays it with «Повернути» in «Оплати». The page reads `GiftRedeemRefunded` only once the
  money is back — also when it was returned before the gift's date (a provider reversal), so a returned gift cannot be activated.
- **The link is secret.** Not in the sitemap, disallowed in `robots.txt`, `noindex`, no analytics container, and the code is masked in logs and traces (`SecretPathRedactionEnricher`, `SecretPathActivityProcessor`).

## Discrepancies / backlog

- **D52-X39f** (owner 27.11): a student has no screen of their memberships, so activation offers no «Мої абонементи»; and there is no new writing rule, so a refusal points to the space's page. Open
  separately, by that decision: a student sees their membership and its remainder nowhere.
- `DeskGiftRedeem` has no consent line; D52-X39c requires one before «Активувати», so 1440 shows it as the phone does.
- «правилами простору» links to `/refund-policy`, as the purchase page's «правилами повернення простору» does: a space has no rules page of its own.
