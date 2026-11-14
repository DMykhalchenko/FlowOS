# Google Integration v2 — import first, person-first calendar

Trace ID: TRC-GOOGLE-INTEGRATIONS-002
Status: **PROPOSED — ratified by the owner's approving review of the PR that adds this file.** Until then `google-integration-blueprint.md` and `domain/integrations/google-calendar-blueprint.md` stand; after approval this file wins where they disagree, and both carry a pointer here.
Related: TRC-GOOGLE-INTEGRATIONS-001, TRC-GOOGLE-CALENDAR-001, TRC-META-INTEGRATIONS-002, DEC-074, DEC-116, DEC-121, DEC-364, ADR-0025, #4335, #4396, #4508, #4509, #4511, #5629, #5791, #7235, #7429, #7978
Owner context (2026-11-12): Google is the main **free** tool spaces and teachers use today (Sheets, Forms, Calendar, Contacts, Maps / Business Profile), so the integration should first help a space or a teacher **bring their data in**, then keep their calendar and their Google presence in step. Google OAuth verification is still ahead; it should cover only what ships.

---

## 1. What exists (measured 2026-11-12)

| Part | State | Where |
|---|---|---|
| Sign-in / link with Google (fallback sign-in) | Works on prod after #4509, #5421, #5422, #5791 | Platform/Identity |
| Teacher's personal calendar (pattern B) | **Built**: `PractitionerIntegration` (`IPlatformOwned`), connect endpoints, `GoogleCalendarSettingsBody` in `/settings`, writes own classes and **reads busy blocks** by listing events. Scope `calendar.events` (sign-in variant asks `openid … calendar.events`). Events on the person's **primary** calendar, tagged `source=flowos` | `PractitionerGoogleCalendarConnectEndpoints`, `GoogleCalendarAdapter` |
| Space shared calendar (pattern A) | Domain + outbox handler + activate/deactivate commands built; **no switch in settings** (#7978) | #4397, #4407–#4412 |
| iCal subscription feed | **Built**: `/feeds/ical/{token}.ics` (space and teacher tokens), row «iCal-посилання · Скопіювати · Оновити посилання · Вимкнути» | `IcalFeedEndpoints`, board `Integrations` |
| One-class `.ics` | **Built**: `/s/{slug}/book/{slotId}/calendar.ics` | `IcalSlotEndpoints` |
| «Додати в календар» after booking (Google link + .ics) | Open | #7235, #7429 |
| Schedule import | **Built**: paste a table or upload CSV, review rows, create drafts (#4335) | `ParseScheduleImportCommand`, boards `ImportSched`, `ImportSchedTemplate` |
| Student import | Board only (`ImportClients`: clients.csv, merge duplicates, invite by SMS); no code found | board |
| Gmail send, Contacts, Business Profile | Not built | — |
| Maps | Geocoding on Photon (DEC-074); embedded map / directions epic #3516 | — |
| Verification | Project published (#4509). Consent showed the domain, not «FlowOS» (#4508/#4511 closed). **Sensitive-scope verification for Calendar open (#4396).** What Google actually accepted was not read from the console | issues |

Lesson carried from Meta (#5629): «built» is not «works for a real account». Nothing below is done until it has been walked end to end on prod with a non-developer account.

## 2. What Google offers now (checked 2026-11-12)

- **Drive `drive.file` is non-sensitive** and grants per-file access to files the person **picks with the Google Picker** (or the app created). Google recommends Picker + `drive.file`. A picked Google Sheet can then be read with the Sheets API. → importing a Sheet needs **no sensitive-scope verification**. https://developers.google.com/workspace/drive/api/guides/api-specific-auth
- **Narrow Calendar scopes exist**: `calendar.app.created` (create secondary calendars and manage events in them), `calendar.events.owned` (events in calendars the person owns), `calendar.freebusy` / `calendar.events.freebusy` (availability only), `calendar.events.readonly`. Sensitivity of each is shown only in the Cloud Console — **read it there before choosing**. https://developers.google.com/workspace/calendar/api/auth
- **Sensitive-scope verification** — justification, a demo video, privacy policy; restricted scopes (e.g. full `drive`, Gmail) add a paid security assessment. https://developers.google.com/identity/protocols/oauth2/production-readiness/sensitive-scope-verification
- **Business Profile APIs** — scope `business.manage`; a new project has **zero quota until Google approves an access request** (verified profile 60+ days, a clear use case). Live: Reviews, Local Posts, Business Information, Performance, Place Actions (booking links). Q&A API shut down 2025-11-03.
- **Actions Center «Reservations»** (Reserve with Google) — a booking-partner programme; merchant needs a real Maps address; memberships/subscriptions are not supported; flow limited to name, e-mail, phone. https://developers.google.com/actions-center/verticals/reservations/bl/policies/platform-policies
- **Maps Platform pricing since 2025-03-01** — the $200 credit is replaced by free monthly caps per SKU; legacy Places API vs Places API (New). https://developers.google.com/maps/billing-and-pricing/march-2025

## 3. Decisions this file proposes (ratified with the PR)

1. **Import is the first Google feature**, ahead of sync. Every import source feeds the existing review step (rows, problems, merge, «Створимо N …») — one importer, many sources.
2. **Import sources without OAuth come first:** CSV, pasted table, **Google Contacts CSV export** (recognised columns), **Google Calendar `.ics` export** (recurring classes → drafts). Then **Google Sheets via Picker + `drive.file`** (non-sensitive). No `contacts.readonly`, no full Drive.
3. **The personal calendar belongs to the person and lives in a FlowOS calendar.** Pattern B moves from `calendar.events` on the primary calendar to a **secondary calendar «FlowOS»** (`calendar.app.created`) plus **availability only** (`calendar.freebusy`) — if the console confirms they are narrower in sensitivity than `calendar.events`. One connection per person serves every space and the teacher with no studio (DEC-364).
4. **The space's shared calendar is publishing, not OAuth.** The iCal feed (built) covers «show our schedule in any calendar». Pattern A's OAuth push stays unbuilt in UI (#7978 closed as superseded) unless a space asks for it.
5. **Business Profile is the space's** (`ITenantOwned`): import the profile into the space page, set the booking link to `/s/{slug}`, later reviews into «Відгуки». Requires the access request — filed early, because approval takes weeks.
6. **Dropped:** Gmail send (restricted scope + paid assessment; e-mail stays the platform's), Contacts API (CSV export covers it). Analytics / GTM / Search Console stay with marketing (`seo-analytics-attribution.md`).
7. **Later, each its own decision (made 2026-11-14, #10259):** Meet links for online classes created in the person's FlowOS calendar — **taken**, DEC-406 (the scope is checked first); Google Wallet passes — **declined for now**, DEC-407; Reserve with Google — **declined**, DEC-408.

## 4. Pages (each needs an approved board before code)

| Who | Where | What the person sees | Board |
|---|---|---|---|
| Space / teacher | `/admin/crm` «Імпорт учнів», `/admin/schedule/import` | Source row: **Вставити · Файл CSV · Таблиця Google · Календар (.ics)**; Google Contacts CSV recognised automatically; the same review | edit `ImportClients`, `ImportSched` |
| New space | onboarding | «Перенести дані з Google» step: students, schedule, profile | to draw |
| Person | `/settings` → «Календар» | «Google Календар»: connect → calendar «FlowOS» with my classes and bookings, «враховувати зайнятість» switch; iCal link for any other calendar | edit existing settings board |
| Student | booking done / booked sheet | «Додати в календар» (Google link + .ics), #7235/#7429 | edit `BookedSheet*` |
| Space | `/settings?active=integrations` | Group «Google»: «Бізнес-профіль» (import profile, booking link, later reviews); «Календар» stays iCal; rows «Аналітика · Google · недоступно», «Події вебхуків · Google · недоступно» removed | edit `Integrations` |
| Space | `/settings` «Профіль і сторінка» | «Взяти з Google»: fill name, address, hours, phone, site from the Business Profile | edit `SpaceEditSocial` |
| Operator | `/platform/integrations` → Google | OAuth client, verification state per scope, Picker key, Business Profile API quota | edit `PlatformIntegrations` |

## 5. Delivery — one epic, one issue per layer group, stacked PRs

| Layer | Content | Google scopes | Verification | Board |
|---|---|---|---|---|
| **G0 Audit** (no code) | Read the Cloud Console: brand state, scopes registered, their sensitivity labels (§2), callbacks per stage; walk the personal-calendar connect on prod with a non-developer account; record in `docs/operations/google-integrations-setup.md` | — | — | no |
| **G1 Import without OAuth** | Student import (the `ImportClients` board) on the #4335 pattern; Google Contacts CSV columns; `.ics` → schedule drafts | — | no | edit |
| **G2 Import from Google Sheets** | Picker + `drive.file`, read the sheet, the same review | `drive.file` (non-sensitive) | brand only | edit |
| **G3 Personal calendar v2** | Secondary calendar «FlowOS», availability check, migration of existing connections (move or leave events), «Додати в календар» | `calendar.app.created`, `calendar.freebusy` (confirm in console) | sensitive | yes |
| **G4 Business Profile** | Access request; connect; import profile; booking link via Place Actions; later reviews | `business.manage` | API access approval | yes |
| **G5 Later** | Wallet passes; Meet links; Reserve with Google | per item | per item | per item |

One verification submission for G3 (+ G2 brand if not yet accepted). G4 runs on its own track.

## 6. Open (measure before relying on it)

- Sensitivity of `calendar.app.created` and `calendar.freebusy` in our console.
- What Google accepted under #4511 (brand) — consent screen today on prod.
- Whether Pattern B was ever connected by a real teacher, and how many connections exist.
- Business Profile API approval for a platform serving many profiles; whether Place Actions accepts a FlowOS link.
- Google Maps Platform terms on storing Business Profile / Places data copied into the space page (only after the person confirms).
- What spaces actually keep in Google today (Sheets vs Forms vs Contacts) — ask the first spaces during onboarding.
