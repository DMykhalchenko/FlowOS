# Data deletion (`/data-deletion`) — page spec

> **D38 (DEC-325, owner 2026-10-13):** the page stays anonymous for the Meta status; «Надіслати запит» and «Забрати копію» are for a signed-in person, confirmed the way they signed in; notes of a space stay without the name; the status and the cancellation of a request are DEC-326.

| field | value |
|---|---|
| **Route** | `/data-deletion` (optional `?code=<confirmation code>`) |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Public/DataDeletionPage.razor` |
| **Layout** | `DocumentLayout` (#8389) — «‹ Назад» + wordmark, no site strip (board `DataDeletion`) |
| **Auth** | anon (`[AllowAnonymous]`) — **structurally required, not a convenience** |
| **Archetype** | Public-Marketing (document render + one status lookup) |
| **Board** | `canvas/DataDeletion.html`, `canvas/DataDeletionStatus.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-SEC-SOCIAL-AUTH-001 |
| **Status** | new (#3855); action page by the board (#9309) |

## Purpose

The public end of Meta's data-deletion callback, and the answer to *"how do I get my data deleted?"*
for someone who cannot sign in to ask.

**Why it cannot be behind auth.** `/privacy` already describes the deletion procedure — *«попросити
копію своїх даних або видалення облікового запису на вкладці Приватність»* — and that instruction is
useless to the person who needs it most: someone who only ever signed in through Facebook holds no
FlowOS password, so "open your account settings" is a door they cannot reach. Meta's own requirement
is shaped around exactly this case. So the route is anonymous by design; putting it behind a login
would restore the defect it exists to fix.

**Why it is not a ContentHub legal document** (unlike `/privacy` and `/terms`, which are): those
render text someone authored in the CMS, and an unauthored document renders an error state. This
surface must exist unconditionally — Meta validates the URL, and a page whose presence depends on
whether an editor wrote a document is a page that can silently stop existing. It also renders a
per-request **status**, which is data, not copy.

## The action page (board `DataDeletion`, #9309)

Above the instructions the page is the board's screen: eyebrow «Ваші дані», title «Видалити обліковий запис», the lead, the list **«Що видалимо»** (name, phone, e-mail, photo · links with teachers, subscriptions, consents · messages «коли зʼявляться розмови»), the list **«Що лишиться — без вашого імені»** (bookings and payments as «Видалений обліковий запис» · a space's notes about the person), the offer «Спершу можна забрати копію даних», the term and the keys. The board's «(D24)» after the messages line is a decision reference, not copy, and is not rendered.

- **Keys.** A signed-in person (a `platform_actor_id` claim) gets «Надіслати запит на видалення» (fire outline) and «Забрати копію даних»; each opens an inline confirm and only the confirmation calls `RequestAccountDeletionAsync` / `RequestDataExportAsync` — the same two calls and the same confirm texts as the settings tab «Приватність». A visitor gets one key, «Увійти, щоб надіслати запит» → `/account/sign-in?ReturnUrl=/data-deletion` (DEC-325 K-D1: the door). An already-open request answers `privacy.request_already_pending` inline.
- **Not here yet: the confirmation by the way of sign-in** (SMS / Telegram / letter, DEC-325 K-D1a) — #7593. The board's sentence about it is therefore not rendered, because it would promise a step that does not exist; the term line is the first sentence only.
- The Facebook-only route stays below the keys, so the person who cannot sign in still has the way (this page is anonymous for that reason).

## Two states, decided by the query string

| state | condition | content |
|---|---|---|
| **instructions** | no `?code` | how to request deletion, by both routes — in-app for someone who can sign in, and via Facebook's app settings for someone who cannot |
| **status** | `?code=<code>` | the outcome of that specific request |

The status state resolves the code against `PrivacyRequest.Id` (hex, no dashes). Three outcomes, and
the third is the one worth writing down:

| outcome | shown as |
|---|---|
| an open request exists | requested, with the date it was recorded |
| the request completed | completed |
| the request was refused | refused, and that the grounds were sent to them |
| **the code resolves to nothing** | **an honest "no request under this code"** — never a fabricated "in progress" |

**Two of those rows described a state the product could not reach until #3860.** `PrivacyRequestStatus`
had exactly one value, `Requested`, and nothing transitioned it — so "completed" was a line in this spec
that no code path could produce, and every caller got "recorded" forever however long ago they asked.
The operator surface at [`../platform/privacy-requests/spec.md`](../platform/privacy-requests/spec.md)
is what makes the terminal rows reachable; a spec that is ahead of its implementation reads exactly like
one that is describing it.

**This page still names nobody, and that is unchanged by #3860.** The resolution now carries an operator
and usually a note, and neither appears here: the caller holds only a confirmation code, so anything
returned is readable by whoever has that code. `PrivacyRequestStatusDto` therefore stays
(type, status, requested-at) — the same disclosure boundary that has always kept the actor id out of it.
The grounds for a refusal reach the person out of band, which is what the copy promises.

**The unknown-code case is normal, not an error.** `MetaDataDeletionEndpoints` answers a signed
request that names no local account with a valid confirmation code that intentionally resolves to
nothing (the person may have never linked Facebook here, or may already be deleted). Two reasons it
must not read as a failure: it is the expected outcome for a large share of real callbacks, and a
response that differed by whether the account existed would make the callback an **account-existence
oracle** keyed by Facebook user id. The page therefore says the same thing for "never existed" and
"already gone", and that uniformity is the feature.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | brief — one lookup by id; skeleton consistent with the legal pages |
| empty data | the unknown-code copy above; it is a legitimate answer, not an empty state |
| error | if the lookup throws, say so plainly and keep the instructions visible — the person still needs to know how to ask |
| unauthorized (401) | N/A — anonymous by design (see Purpose) |
| forbidden / tenant missing | N/A — platform-scoped; `PrivacyRequest` is `IPlatformOwned`, not tenant-owned |
| mutation pending / failure | the keys of a signed-in person: the confirm key shows «Надсилаємо…» and is disabled while the call runs; a refusal is an inline note (already pending / generic); success is an inline «надіслано — очікує обробки». The status lookup itself performs no mutation |

## Related

- `src/Web/FlowOS.Web/Account/MetaDataDeletionEndpoints.cs` — the callback that mints these codes.
- `src/Web/FlowOS.Web/Account/MetaSignedRequest.cs` — the signature check that is the callback's only
  authentication.
- `docs/security/social-auth.md` → *Meta (Facebook)* — the standing requirement this implements.
- [`../privacy/spec.md`](../privacy/spec.md) — the in-app deletion path, for users who can sign in.

- **SEO:** `<PageTitle>` + `<PublicPageMeta>` (description, canonical without query, `og:*` and the default share card; #8554); copy from `PublicResource`.
