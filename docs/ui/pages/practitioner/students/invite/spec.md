# Invite a student (`/practitioner/students/invite`) — page spec

> **#9445 — this page is a redirect now.** The teacher's invitation is the shared «Додати учня» sheet (`Components/Shared/AddStudentSheet.razor`, spec: `pages/admin/crm/new/spec.md`), opened over «Мої учні» at `/practitioner/students?add=true`. The text below describes the retired form and is kept for the invitation rules (link, 14 days, acceptance edge), which are unchanged.

Trace ID: N/A (#6652)

| field | value |
|---|---|
| **Route** | `/practitioner/students/invite` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Practitioner/InviteStudentPage.razor` |
| **Layout** | PractitionerGateLayout (folder default) |
| **Auth** | `AuthorizationPolicies.Practitioner` — actor-scoped, **no tenant guard** (a studio-less teacher must be able to use it) |
| **Archetype** | Form (component-canon §4a — flat line-fields + bottom action dock) |
| **Board** | `canvas/Invite.html`, `canvas/InviteOld.html`, `canvas/ShareEmbed.html`, `canvas/QrPoster.html`, `canvas/MapsButton.html` — via [`board-index.md`](../../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | component-canon §4a; the Invited state mirrors `pages/admin/crm/new/spec.md` |
| **Status** | scaffolded (#6652) |

## Purpose

The CRM «Запросити як учня» flow (`/admin/crm/new`, `InviteClientAsStudent`) is Host-only: it links a
studio's `Client` record to an account. A teacher — with or without a studio — has no way to invite one
specific person. This page is that path: the teacher enters a name and a contact, receives a one-time link
(14 days, as the CRM one), and on acceptance the teacher→student edge is recorded through the DEC-123
point 2 named exception (`AcceptTeacherStudentInvitationHandler` → `TeacherStudentEdge.Open`, one
`SaveChanges`). It creates **no CRM `Client`** (DEC-097 keeps the studio client list and the platform graph
apart).

## Behaviour

- Fields: **Ім'я** (required, ≤ 80), **Телефон або email** (required; either, validated by the BuildingBlocks
  `PhoneNumber`/`Email`). The contact is only the teacher's recognition label and dedupe key — it is never a
  credential and is not used for delivery. Name and contact are scrubbed from the row once the invitation is
  accepted or revoked, and never appear on an event.
- Primary action: the dock's confirm key «Створити запрошення» (validates, then issues).
  Re-inviting the same contact returns the **same** live link.
- **Nothing is sent.** No email/SMS sender exists (#1967, DEC-123 point 5); the teacher copies the shown link
  and passes it on. A sender, when built, carries the same token.
- **Invited state:** the form is replaced by a selectable link + the 14-day hint (no copy button) + the same link as a **QR code** (`FlowQrCode`, server-rendered — for the person sitting next to the teacher); the dock
  relabels to «Готово» and returns to `/me/feed`.
- **Pending list** («Очікують відповіді») under the form: each open invitation with name, contact, days left,
  and a «Відкликати» text key (`RevokeTeacherStudentInvitation`). A revoked link then reads «Викладач
  відкликав це запрошення» to whoever opens it.
- Opening the link: `/invite/{token}` resolves the token in Relationships first, then CRM. Anonymous →
  register carrying the token (banner «{викладач} запрошує вас приєднатися як {ім'я}»); signed in → accepted
  immediately, landing on `/me/feed`. Unknown / expired / revoked / used / own-link each show their own message.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| unauthorized | Practitioner policy → standard auth redirect. |
| validation failure | Inline per-field messages. |
| mutation pending | Confirm key disabled with «Створюю…». |
| mutation failure | Inline error above the form (domain error localized, generic fallback). |
| success | Invited state (above). |
| loading pending list | The list appears after load; no layout reserved (empty = section absent). |
| empty pending list | Section absent. |

## Discrepancies / backlog

- The empty «Учні» assist row that links here lands after #6645 (PR #6653) merges — that PR owns the same
  empty state; this page ships first and is reachable by URL until then.
- Rate limiting for issuing / the anonymous token endpoint: no existing pattern to mirror.
