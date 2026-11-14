# Zoom integration — the room, personal links, attendance, recordings

Trace ID: TRC-ZOOM-INTEGRATIONS-001
Status: **PROPOSED — ratified by the owner's approving review of the PR that adds this file and its boards.** Amended 2026-11-14 by DEC-410: Zoom first, the class after, no draft states.
Related: DEC-163 (the meeting link), DEC-232 (provider derived from the link), DEC-406 and `google-meet-links.md` (the same shape for Google Meet), DEC-364 (a teacher without a studio), `meta-integration-v2.md`, `google-integration-v2.md`
Owner decisions (2026-11-14): Zoom is built, Z1–Z3 now and Z4 as its own decision; personal links are **offered, not required**; attendance from Zoom is **confirmed by the host**; Microsoft Teams is deferred; Discord comes after Zoom.

---

## 1. Why Zoom, and why more than a link

Online classes already carry a pasted link (`ScheduleSlot.MeetingLink`, DEC-163), and the host is recognised from it (`MeetingProvider.Zoom`, DEC-232). Most online yoga and movement classes in Ukraine run in Zoom. A generated link (as Google Meet, DEC-406) removes copy-paste; the two things only an API gives are worth more:

- **a link that cannot be forwarded** — the student who paid gets their own join link (Zoom registration);
- **attendance without a roll call** — who was in the room, and for how long, from Zoom's participant data.

## 2. What Zoom offers (checked 2026-11-14)

- **Create a meeting for a user** — `POST /users/{userId}/meetings`, scope `meeting:write` (granular `meeting:write:meeting`); limit **100 creations per day per host**. https://developers.zoom.us/docs/api/meetings/
- **Registration** — «Registration cannot be enabled for a basic user»: it **requires a Licensed host**; the meeting then has a `registration_url`, and each registrant is added by the API. That a registrant's `join_url` is personal is the developer forum's account, **to be measured** on a real account before Z2 relies on it.
- **Participants** — the participant report (`GET /report/meetings/{meetingId}/participants`, scope `report:read:admin`) needs **Pro or higher**; for every plan there are the participant joined/left webhooks. Joining a participant to a FlowOS person is reliable only through the registrant (Z2); an e-mail match is not.
- **Recordings** — `GET /meetings/{meetingId}/recordings`, scope `recording:read`, and a «recording completed» webhook.
- **Distribution** — a public or unlisted Marketplace app goes through **app review** (security review against OWASP Top 10, least-privilege scopes, technical design and privacy documents). **Private and beta apps need no review** — the first teachers can use a beta app. https://developers.zoom.us/docs/distribute/app-review-process/

## 3. Decisions (ratified with the PR)

1. **The Zoom connection belongs to the person** (`IPlatformOwned`), like the personal Google calendar: the class's instructor connects their own Zoom, in every space and without a studio (DEC-364). A space does not own a Zoom account.
2. **Scheduling learns nothing about Zoom.** The room's link reaches the class through `SetSlotMeetingLinkCommand`, as for Google Meet; the coordination lives in the Web composition root, Integrations never calls Scheduling.
3. **The wizard offers «Своє посилання · Google Meet · Zoom»** under «Де» for an online or hybrid class. The default is the provider the instructor used last among the connected ones; with none connected, «Своє посилання». **No setting** is added (the owner's rule: choices at the point of use, settings in balance).
4. **Personal links are offered per class**, on by default when the instructor's Zoom is licensed, and disabled with the reason in words when it is Basic — then everyone gets one shared link (`EventWhereOnlineZoomBasic`). A booking registers the student; a cancellation removes the registrant, so the link stops working.
5. **Personal data to Zoom needs consent in words.** Registering a student sends their name and e-mail to Zoom. The booking form of a class with personal links says so before «Записатися» (board drawn with layer Z2).
6. **Attendance from Zoom is a proposal; the host confirms.** «Хто прийшов» of a Zoom class opens with the switches pre-set from Zoom and each row saying how long the person was in the room (`AttendZoom`). Nothing closes the class without the host's «Готово»; a few minutes in the room is shown, not judged.
7. **Recordings (Z4) are a separate owner decision** — who sees them, for how long, whether FlowOS stores anything.
8. **Microsoft Teams: deferred.** The linked Teams SDK builds agents and bots inside Teams; meetings are created through Microsoft Graph, and attendance reports are not available to personal Microsoft accounts — which a private teacher almost always uses. A pasted Teams link keeps working and is recognised. Revisit for corporate clients.
9. **Discord: after Zoom**, narrowly: a membership becomes a role on the space's server (Linked Roles), and classes may be published as the server's scheduled events. Its own document when taken up.

## 4. Pages

| State | Board |
|---|---|
| Wizard «Де», online, Zoom, personal links on | `EventWhereOnlineZoom` |
| The same, Basic Zoom: personal links off and disabled, the reason in words | `EventWhereOnlineZoomBasic` |
| «Хто прийшов» of a Zoom class, proposed from Zoom, the host confirms | `AttendZoom` |
| «Налаштування» of teaching, the row «Zoom» after «Instagram»: connect, connected (licensed / free account in words), disconnect, connect again | `TeachZoom`, `TeachZoomOn`, `TeachZoomOnBasic`, `TeachZoomReconnect` (+ `DeskTeachZoom*`) |
| Wizard «Де», «Zoom» locked: not connected, or Zoom stopped accepting access — the reason in words | `EventWhereOnlineZoomOff`, `EventWhereOnlineZoomRevoked` |
| Booking a class with personal links: the consent line | to draw with Z2 |
| Zoom refused while the class is being saved, or the host's 100 meetings a day are used | one line on the create page, own link still there — no draft state (DEC-410) | `EventWhereOnlineZoomRefused`, `EventWhereOnlineZoomLimit` |

## 5. Delivery — one epic, a stack per layer

| Layer | Content | Zoom scopes | Review |
|---|---|---|---|
| **Z0 Beta app** | A Zoom general app (user-managed OAuth), beta, the first teachers added; no FlowOS code | — | none (beta) |
| **Z1 The room** | Person's Zoom connection; the wizard choice; the meeting is made BEFORE the class and the class is created carrying its link (DEC-406, DEC-410) — no draft states | `meeting:write:meeting`, `meeting:delete:meeting`, `user:read:user`, `meeting:read:list_meetings` | none in beta |
| **Z2 Personal links** | Registration on licensed hosts; register on booking, remove on cancel; consent line; measure personal `join_url` first | `meeting:write` (registrants) | none in beta |
| **Z3 Attendance** | Participants by webhook (and the report where Pro); match by registrant; `AttendZoom` proposal; host confirms | `report:read` / webhooks | none in beta |
| **Z4 Recordings** | owner decision first | `recording:read` | — |
| **Publish** | Marketplace review with the scopes Z1–Z3 actually use | — | review |

All of it behind a default-off release flag `Release.Integrations.Zoom` until the beta is walked end to end with a real licensed and a real Basic account.

## 6. Open (measure before relying on it)

- Personal `join_url` per registrant, and what Zoom shows a person who opens someone else's link.
- Participant data on a Basic host: which webhook fields arrive, and whether a registrant id is carried.
- How many of the first teachers have a licensed Zoom.
- Beta app limits (number of users) — «Sharing private and beta apps».
