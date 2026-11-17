# Google OAuth demo video — script (G3, #10257)

Trace ID: TRC-GOOGLE-CALENDAR-001 · Status: draft for the owner to record · 2026-11-13

What Google asked for (console, «Data access», and the email thread of 28 Aug): a video that shows how each requested scope is used in the app, recorded on **staging or a test project, never on production traffic**; the unverified-app screen **must be shown**; the video must include **every OAuth client assigned to the project** (there are two: `flowos-staging` and `flowos-prod`). Upload as an unlisted YouTube video and put the link in «Data access → Demo video».

## Re-submission requirements (Google email, 2026-11-17)

Google asked for an updated video; the old one did not satisfy these. Check each before uploading:

- **The full end-to-end flow including the OAuth grant** and every point of integration with the Google API. If there is more than one consent workflow, show each: here the personal calendar (B), the studio's shared calendar (C) and, if `calendar.events` stays registered, a pre-G3 connection.
- **The complete OAuth consent screen**, not cropped, with the **language switch at the bottom-left set to English** (shown in frame), and the scopes **identical to those registered in «Data access»** — read them off the screen and compare before recording.
- **The app functions that use the scopes**: a class created → appears in «FlowOS»; cancelled → disappears; busy time checked, no titles read.
- The privacy policy now has a dedicated «Google user data» section (data accessed, use, sharing, protection, retention and deletion): scroll to it in part D.
- Reply to the Google email with the video link **and** resubmit in Cloud Console → Verification Center; the reply alone does not continue the review.

## Decide first — which scopes the video has to cover

| Scope | Sensitive? | Where it is used | In the video? |
|---|---|---|---|
| `calendar.app.created` | no | a teacher's own connection: the calendar «FlowOS» (G3) | yes, as the main flow — it is what people are asked for now |
| `calendar.freebusy` | no | the same connection: availability, no event details | yes, same flow |
| `calendar.app.created` | no | the studio's shared calendar (pattern A), since G3b (#10278): the same «FlowOS» calendar | yes, part C |
| `calendar.events` | **yes** | only connections made **before** G3/G3b, until they are reconnected; no new connection asks for it | **no, once it is removed from the console** — see below |

Owner decision 2026-11-13 («пока без сенсетив прав»): both patterns now ask only for non-sensitive scopes, so after `calendar.events` is removed from «Data access» no sensitive scope is registered and no verification video is required. This script is then only for the case the owner keeps `calendar.events` registered, or Google still asks for a video; in that case also show a pre-G3 connection (its consent screen reads «View and edit events on all your calendars»).

## Before recording

- Browser profile with nothing personal in the tabs; window 1920×1080; **FlowOS language set to English** (account settings → language), because Google reviewers read English.
- Staging at `https://staging.mykhalchenko.org`, signed in as the review teacher `google.review`; its Google account must be disconnected in FlowOS first, and its test Google account must not have granted FlowOS before (or revoke at `myaccount.google.com/permissions`), so that the consent screen appears.
- For part C you need a **space (studio) administrator account on staging** with «Integrations» in the space settings. The review account is a teacher without a studio, so it cannot show part C — **not checked: which staging account is a space administrator**; use an owner-held one, or create a scratch space on staging.
- Screen recorder with a microphone; speak English; do not show passwords (type nothing on the camera — be signed in beforehand).
- Do not record on production. Do not show real customers' data.

## Script (about 6–7 minutes)

**A. What the app is (0:00–0:30).** On staging (not the production site), show the signed-in teacher's schedule. Say: «FlowOS schedules classes for independent movement teachers and studios. A teacher can connect their own Google Calendar so their classes appear there; a studio can connect a shared calendar.»

**B. Personal calendar — the two non-sensitive scopes (0:30–3:30).**
1. Open `/settings?place=teach` → «Google Calendar». Say the state is «Not connected».
2. Click «Connect». On the Google screens, **pause on the account chooser and on the unverified-app screen** (say: «the app is in verification; this warning is expected»). Click through «Advanced → Go to FlowOS».
3. On the consent screen **zoom on the address bar so the client ID is readable**, then on the two permissions: «Make secondary Google calendars, and see, create, change, and delete events on them» and «View your availability in your calendars». Say: «FlowOS asks only for these two. It never reads existing events.» Click Allow.
4. Back in FlowOS: «Connected». Open `calendar.google.com` in a second tab: show the new calendar **«FlowOS»** in the left list. Say: «FlowOS created its own calendar and writes only there.»
5. In FlowOS create a class (Calendar → «+»: discipline, tomorrow, an address, Create). In Google Calendar, reload: the class is in «FlowOS». Say: «only the title, time and place of the class are sent — no student names, prices or contacts.»
6. In FlowOS cancel that class (class panel → Cancel, reason). In Google Calendar: the event is gone. Say: «cancelling removes it.»
7. Say: «Availability: every 15 minutes FlowOS asks Google only whether the teacher is busy — start and end, no titles — to avoid double-booking.» (There is nothing to click: it is the free/busy request; if wanted, create a personal event in the primary calendar and show that FlowOS does not display its title.)
8. Back in settings press «Disconnect»; say tokens are deleted and the «FlowOS» calendar stays in the person's Google account until they delete it. (The policy says the same.)

**C. Studio shared calendar — `calendar.app.created` (3:30–5:30).** *Space administrator account, staging.*
1. Space settings → «Integrations» → Google Calendar → «Connect». On the consent screen **zoom on the client ID and on the one permission «Make secondary Google calendars, and see, create, change, and delete events on them»**. Say why: «a studio connects its shared calendar so every class of the studio appears on it; FlowOS creates its own calendar and writes only there.»
2. Allow. Show «Connected» and the new calendar «FlowOS» in Google Calendar. Create a class in the studio schedule; show it appears in «FlowOS»; cancel it; show it disappears.
3. Say: «Nothing else in the Google account is read.»

**D. Privacy and the second client (5:30–6:30).**
1. Open the privacy policy on staging (`/privacy`, English): scroll to the section «Google user data» and read its five headings; show the Limited Use statement and the retention/deletion paragraph (disconnect deletes the tokens).
2. In the Google Cloud console → «Clients»: show both `flowos-staging` and `flowos-prod` with their client IDs, and say that the video was recorded on staging with the staging client and that production uses the same code with the `flowos-prod` client — **Google asked that every client be included; this segment is how it is covered without touching production**.

## After recording

Upload to YouTube as **unlisted**, put the link in «Data access → Demo video» (the field already holds an older link), reply on the Trust and Safety thread that the privacy policy was updated (PR #10274) and the video replaced, and mention the new non-sensitive scopes. One submission, once.

## Unverified in this draft

The consent-screen wording was not seen by the agent (the owner clicked it); the exact label texts in parts B3 and C1 are from the console and must be read off the screen while recording. Which staging account is a space administrator is unknown. The count of «two clients» is from the console audit of 12 Nov.
