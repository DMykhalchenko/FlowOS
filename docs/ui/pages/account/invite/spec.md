# Invitation (`/invite/{token}`) — page spec

Trace ID: N/A (#7528, #2168, #6652, #7437)

| field | value |
|---|---|
| **Route** | `/invite/{token}` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Account/InvitePage.razor` (#7528); what it draws is `InviteView` of `FlowOS.Web.UI`, shared with the app (#14077) |
| **Layout** | AccountLayout |
| **Auth** | anon (a signed-in visitor is served by the same page) |
| **Archetype** | Public-Marketing (auth surface) — see [`../sign-in/spec.md`](../sign-in/spec.md) |
| **Board** | `canvas/Invite.html` (a teacher's or studio's invitation, phone) · `canvas/InstructorInvite.html` / `canvas/DeskInstructorInvite.html` and `…Done` (an instructor's invitation) · `canvas/LinkExpired.html` (a link that no longer works) — via [`board-index.md`](../../../redesign/board-index.md) |
| **Status** | spec (layer 1 of #7528) |

## Purpose

The one door a person walks through from an invitation link. The link arrives through a channel nobody
controls and is opened by someone who may be signed in, signed in as someone else, or nobody. The page says
**who invites, to what, and until when**, offers one action, and — when the link no longer works — says
**which** of four reasons applies and offers one way on.

## Three token spaces, one page

The spaces are disjoint; the page asks them in this order and the first that knows the token wins.

| Kind | Asked through | Names on the page | Accepts through |
|---|---|---|---|
| Teacher's personal invitation (`TeacherStudentInvitation`, #6652) | `ITeacherStudentInvitationClient.PreviewAsync` | the teacher, the invitee | `AcceptAsync` |
| Instructor's invitation by phone (#7437) | `IInstructorInvitationClient.PreviewAsync` | the studio, the invitee | `AcceptAsync` |
| Studio's client invitation (`ClientInvitation`, #2168) | `GetInvitationByTokenQuery` | the studio, the invitee | `AcceptClientInvitationHandler` |

## The validity date

The board `Invite` says «Запрошення діє до 20 жовтня.». The date is the invitation's own `ExpiresAt`, shown in the
visitor's locale as day and month, for all three kinds: `InstructorInvitationPreview` (layer 1), `TeacherInvitationPreview`
and the CRM `InvitationPreview` carry it. A preview without one says only «Запрошення можна прийняти один раз.», as the
board `InstructorInvite` does.

## The four reasons

A link that does not open gets one line, one reason, one action (board `LinkExpired`):

| Reason | Key | Line |
|---|---|---|
| validity passed | `…_expired` | строк дії минув |
| withdrawn by the inviter | `…_revoked` | запрошення відкликано |
| already accepted | `…_already_accepted` | запрошення вже прийнято |
| unknown token | `invite_unknown` | посилання не розпізнано |

Revoked, expired and accepted are named only when the token space knows the token; an unknown token never
reveals whether one ever existed. The lookup stays behind the per-source rate limiter (#6663) and a refused
source gets `relationships.invitation_rate_limited`. That source is not told the link is out of date — it was never looked up: it gets its own state, a heading «Забагато запрошень» and one line, «З цього підключення відкрито забагато запрошень. Саме посилання ми не перевіряли: спробуйте ще раз за кілька хвилин.» (board `InviteTooMany`, #11668), with no reason row. The page is initialised twice and only the first pass has
the request: the verdict is kept across the circuit start, and a navigation inside an open circuit is counted
against the address the circuit was opened from (#11604).

## Behaviour

- **Anonymous** — the primary key «Прийняти · увійти телефоном» (issue #7528: «Прийняти» when signed in) carries the token into registration
  (`/account/sign-in?invite=…`); the invitation is spent the moment the account exists.
- **Signed in** — the same key accepts now; no second account is made. A teacher's invitation first
  activates the Student facet (#6666).
- «Не зараз» leaves the page and spends nothing.
- **The inviter's identity row** (boards `Invite`, `InstructorInvite`, `…Done`): a 64px round key with the inviter's
  initial and the name beside it, above the title. An inviter with no name draws no row.

## In the app

The same view at the same address, a step with no head and no dock (#14077). Only for a person who is signed in; for one who is not, the link opens the page of the site, which carries the invitation
through its sign-in. The language and the theme are not drawn: the app keeps both in its settings. A link that does not open leads to «На головну», since the person is signed in already. A refused press
says why above the key, and the invitation stays.

## The instructor's done state

After a signed-in visitor accepts an instructor's invitation the endpoint redirects to `/invite/{token}?accepted=true`
(boards `InstructorInviteDone` / `DeskInstructorInviteDone`): the identity row, «Ви в просторі «{space}»», the line
«Заняття, які вам призначили, — у вашому Календарі.» and one key «Відкрити Календар» to `/calendar`. It is shown only
to a signed-in visitor on an Accepted instructor invitation; the same link opened cold, or signed out, is the
«запрошення вже прийнято» reason. The teacher and studio kinds still go to `/me/feed`.

## Layers of #7528

1. This spec and `ExpiresAt` on the preview.
2. `InvitePage.razor` for the client and teacher invitations and the four reasons.
3. The identity row and the instructor's done state (boards `…Done`, desktop).
