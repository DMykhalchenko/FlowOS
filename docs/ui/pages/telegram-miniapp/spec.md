# Telegram Mini App (`/telegram-miniapp/`) — page spec

| field | value |
|---|---|
| **Route** | `/telegram-miniapp/?t=<tenantId>` — static bundle, **not** a Blazor route |
| **Files** | `src/Web/FlowOS.Web/wwwroot/telegram-miniapp/{index.html, app.js, app.css}` |
| **Layout** | **None — this page renders OUTSIDE the FlowOS shell**, inside Telegram's webview. See *Archetype* below. |
| **Auth** | `POST /api/telegram/miniapp/auth` exchanges Telegram `initData` for a JWT; the data read requires the `PlatformActorId` claim, present only for an **active** binding |
| **Archetype** | *(none of the three — see below)* |
| **Mockup** | `mockup.html` in this folder |
| **Эталон** | Telegram `themeParams` at runtime, **not** the washi token set — see *Visual language* |
| **Status** | spec written for #3052; slice 1 (`#2971`) shipped the auth/state screens, the data screen is unbuilt |

## Purpose

Answer one question, in the two seconds someone spends tapping **Open App** from a studio's bot: **what have I got coming up here?**

Everything else is a handoff to the web app. This is deliberate and it comes from `docs/ui/blueprints/telegram-experience.md` → *Allowed and Web-Only Actions*: viewing one's own upcoming bookings is allowed in Telegram; payments, refunds, roles, tenant settings and admin reporting are web-only; *"long, sensitive, or multi-step workflows hand off to Web UI."*

## Archetype — why this fits none of the three

`page-canon.md` §1 defines one shell (thin top-bar + floating nav-dock: Стрічка · Календар · Профіль) that every authenticated screen lives inside, and the `frontend-ux` skill sorts surfaces into **feed**, **form** or **settings** within it. **This surface is in none of them, because it is not inside the shell at all.** It renders in Telegram's webview: Telegram draws the header, the back affordance and the close control, and a nav-dock of our own would be a second, competing navigation inside someone else's chrome.

The skill says to state the reason in the spec rather than force the fit, so, stated: **the Mini App is a satellite of the Стрічка feed.** It shows the same projection «Актуальне» shows — the person's confirmed upcoming commitments — with a strict subset of actions and none of the shell. Where the two disagree about what a commitment *is*, the feed is canon and this follows.

Consequences that fall out of that, and are binding:

- **No nav-dock, no top-bar, no gear/bell/logout.** Telegram owns that chrome.
- **No action-dock.** There is no batch to submit; §4a's form pattern does not apply.
- **One mobile-width column.** Same as a feed, but not scroll-driven and with no «зараз» focus row — the list is short and bounded (see *Data*), so a drum would be motion for its own sake.

## Visual language — Telegram's theme, not washi

`app.css` already states this and it is hereby canon rather than an implementation accident:

> *this document renders inside Telegram's webview, where looking like the surrounding client matters more than looking like flowos.io*

Colours come from Telegram's `themeParams` at runtime (`applyTelegramTheme` in `app.js`) via `--tg-*` custom properties, with FlowOS neutrals as the fallback. So the screen follows the person's own Telegram light/dark setting with no media query, and a FlowOS palette override would make it the one screen in their client that looks foreign.

**Hard constraint — CSP.** `/telegram-miniapp` is the only route whose policy admits `telegram.org` (for the required `telegram-web-app.js` bridge), and that policy grants **neither** `unsafe-inline` for scripts **nor** for styles. No inline `<script>`, no `style="…"`, ever, on this page. See `SecurityHeadersMiddleware`.

## Data

`GET /api/telegram/miniapp/me/commitments` → `MiniAppCommitmentDto(SlotId, Title, StartUtc, EndUtc)[]`.

Already shipped, already correct, and **currently called by nobody** — that gap is #3052. Three properties of the read that the UI must not undo:

- **Confirmed bookings only**, ordered by start. Not "requested", not "cancelled".
- **This tenant only.** A student's bookings are cross-tenant by design (#2017), but a Mini App is launched from *one* studio's bot; returning the whole span would tell this studio what the person booked at a competitor. The endpoint filters, and the UI must never reintroduce a cross-studio view here.
- **Both identities come from the token**, never a query string or header.

Bounded by nature: a person's confirmed upcoming bookings at one studio. No pagination, no infinite scroll, no filters.

## Required states

Nine, and every one must be reachable and styled. The first four already exist in `app.js`; the rest are the work.

| state | condition | content |
|---|---|---|
| `loading` | before auth resolves | skeleton (see below) |
| `outsideTelegram` | no `Telegram.WebApp` / no `initData` | "Відкрийте це в Telegram" + why |
| `misconfigured` | URL has no valid `?t=<guid>` | "Застосунок не налаштований" — names the studio-link problem, not the user's |
| `authFailed` | `initData` HMAC rejected | "Не вдалося увійти" + retry affordance |
| `notLinked` | authenticated but no active binding | shown only after `tg.requestContact()` has had its chance (see *Interaction*); current copy: how to link, from the web app — its **Web handoff** link (below) opens `/me/settings?active=notifications` directly, not the site root |
| **`list`** | linked, ≥1 commitment | **greeting line + the commitments** |
| **`empty`** | linked, 0 commitments | "Найближчих записів немає" + web handoff — **not** an error, not a blank screen |
| **`error`** | commitments fetch failed | "Не вдалося завантажити записи" + **Retry**, and the greeting still renders |
| **`stale`** | fetch succeeded earlier, refresh failed | keep the last list, mark it stale — never blank out data the person is reading |

**Skeleton** reserves the exact final row dimensions (three rows), 150 ms show-delay so a fast response never flashes. Zero layout shift.

**No illustration glyph on `empty`.** An emoji rendered as a broken box when the mockup was actually looked at, and it renders inconsistently across Telegram clients and platforms. A washi icon would be equally wrong — this screen follows Telegram's visual language, not the FlowOS icon system. The heading carries the meaning; type alone.

**Layout note, load-bearing:** `.ma` sets `justify-content: center`, which is right for a one-paragraph message and wrong for a list — a list must start at the top and grow down.

The rule is **by content, not by state name**: `.ma--top` is applied when there is at least one row, and removed when there is not. So `list` and `stale` top-align, while `empty` and `error` — which are a heading and a sentence, with no rows — centre like every other message state.

*(This corrects an earlier draft of this spec, which said `empty`/`error` top-align. The mockup had them centred, the spec contradicted it, and rendering the implementation settled it: pinned to the top, a one-sentence empty state leaves a phone-screen of dead space beneath it. The mockup was right.)*

## Row anatomy

One commitment, one row. Hairline between rows, no cards, no borders per row.

```
Ранкова практика                     ← title, 16px, primary text colour
завтра, 09:00 – 10:30                ← when, hint colour, 15px
```

- **Title** — `Title` verbatim from the DTO.
- **When** — humanised, never a raw ISO datetime: *сьогодні* / *завтра* / weekday + date for anything further out, then `HH:mm – HH:mm`. Never a bare GUID; `SlotId` is not shown.
- Rows are **not** interactive in v1 (see *Deferred*). No hover-only affordance — there is nothing to hover on a phone.

**Greeting** stays as slice 1 shipped it (`Вітаємо, <first_name>`), directly above the list. It is the one thing that proves the link worked; deleting it would make a successful link look identical to a stranger's session.

## Interaction

Almost none, by design.

- **Open** → skeleton → list. One request, no interaction needed to see the answer.
- **Retry** (error state only) → re-fetch, skeleton again. ≥44 px hit area.
- **requestContact, automatic, `notLinked` only (#4501/#4513)** — before showing the `notLinked` message at all, the screen calls `tg.requestContact()`, Telegram's native phone-number prompt. Accepting it shares the number with the **bot**, server-side — Telegram's own platform docs are explicit that the number "does not return to the JavaScript callback", so this screen never sees it. It only learns the callback's `status` (`sent`/`cancelled`) and, on `sent`, re-asks `/auth` a few times (`TelegramContactSharedHandler` matches the phone against this tenant's clients off a separate webhook delivery — a race this screen waits out, briefly, rather than assumes). A match flips `isLinked` and the screen proceeds straight to the list, in one confirmation, no browser round trip. Declining, an unsupported client (`tg.requestContact` absent — pre-6.9), or a match that never resolves after the retries all fall through to the **same** `notLinked` message and Web handoff below — indistinguishable to this screen by design, since it cannot observe *why* a match did or did not happen, only that it did not.
- **Web handoff** — one text link, "Відкрити FlowOS", using `tg.openLink` so Telegram handles the jump. Present in `notLinked` (after requestContact has had its chance), `empty`, `error` and below the list. It is the escape hatch the blueprint requires for everything this surface deliberately cannot do. The target differs by state: `notLinked` opens `/me/settings?active=notifications` directly — the one settings route reachable regardless of the eventual role, since which role this person turns out to be is exactly what linking will decide — everywhere else it opens the site root, since the person is already a known, linked account by then.
- `tg.ready()` and `tg.expand()` on boot, as today.

## Deferred, with reasons

- **Cancel a booking.** Wanted, and *not* in v1. The blueprint allows it in Telegram, but only with confirmation, policy revalidation and payload expiry — and the Mini App has **no write endpoint at all** today (only `POST /auth` and `GET /me/commitments`). It needs a new authenticated endpoint plus the whole confirmation pattern, which is its own slice. *(Correcting my own earlier claim that this could reuse the existing `booking:cancel` callback: that callback belongs to the bot's inline-button path and is not reachable from the Mini App.)*
- **Today's schedule for instructors.** The read is role-shaped and the endpoint serves a student's bookings; a separate slice.
- **Notification preferences.** Web-only per the blueprint.
- **Push/refresh on focus.** Until someone reports staleness as a real problem, a fetch on open is enough.

## Open questions — flagged, not invented

1. ~~**Timezone.**~~ **SETTLED (owner, 2026-07-19): render the clock value verbatim, so this screen agrees with the web app.**

   Investigating this surfaced **#3058**: slot times are written as local wall-time labelled UTC (`TryParseUtc` uses `AssumeUniversal`) and read on a container whose `TZ` is UTC (`.ToLocalTime()` is a no-op), so the two errors cancel and the web app shows the hour the studio typed.

   That leaves two options, and only two:

   | | web shows | Mini App would show | verdict |
   |---|---|---|---|
   | device-local (`toLocaleTimeString`) | 19:00 | **22:00** | two FlowOS surfaces contradicting each other, with the *correct* one looking broken |
   | **clock value verbatim (UTC getters)** | 19:00 | **19:00** | wrong absolute instant, but consistent — and wrong in the same way, in one place, fixable once |

   Chosen: **verbatim**. Until #3058 settles what a slot's time *means*, one consistent answer beats two disagreeing ones, and a user cannot act on a discrepancy they cannot explain.

   **This is a deliberate deviation from what the code would normally do, so it must be commented at the call site.** The natural implementation — `toLocaleTimeString()` — is exactly the wrong one here, and a future reader will "fix" it to local time in good faith and silently break the agreement. When #3058 lands, this flips to real local rendering and this note is deleted.
2. **Horizon.** "Upcoming" is unbounded in the endpoint. Should the screen show all, or the next N / next 30 days? Recommendation: render all — the set is small and bounded in practice — and revisit if a real account proves otherwise.

## Discrepancies / backlog

- Slice 1's own copy on the `linked` screen tells the truth about this gap — *«Розклад і записи поки що живуть у застосунку FlowOS — цей екран їх ще не показує»* — and must be **deleted** when the list ships, or it will contradict the screen it sits on.
- No component spec exists for the row; if it is reused elsewhere, promote it to `docs/ui/components/`. Until then it lives here.
