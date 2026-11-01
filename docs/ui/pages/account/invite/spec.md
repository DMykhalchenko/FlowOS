# Invitation (`/invite/{token}`) — page spec

Trace ID: N/A (#7528, #2168, #6652, #7437)

| field | value |
|---|---|
| **Route** | `/invite/{token}` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Account/InvitePage.razor` (layer 2 of #7528; today the route is a GET endpoint that redirects — `src/Web/FlowOS.Web/Account/InvitationEndpoints.cs`) |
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

The board `Invite` says «Запрошення діє до 20 жовтня.». The date is the invitation's own `ExpiresAt`, shown
in the visitor's locale as day and month. `InstructorInvitationPreview` carries `ExpiresAt` (added in this
layer, owner: «add during implementation»); an invitation whose preview has none says only «Запрошення
можна прийняти один раз.», as the board `InstructorInvite` does.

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
source gets `relationships.invitation_rate_limited`.

## Behaviour

- **Anonymous** — the primary key «Прийняти · увійти телефоном» carries the token into registration
  (`/account/sign-in?mode=register&invite=…`); the invitation is spent the moment the account exists.
- **Signed in** — the same key accepts now; no second account is made. A teacher's invitation first
  activates the Student facet (#6666).
- «Не зараз» leaves the page and spends nothing.

## Layers of #7528

1. This spec and `ExpiresAt` on the preview.
2. `InvitePage.razor` for the client and teacher invitations and the four reasons.
3. The instructor's invitation on the same page.
