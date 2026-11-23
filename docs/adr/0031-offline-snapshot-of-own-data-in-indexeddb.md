# ADR-0031: An Offline Snapshot of the Person's Own Schedule — a Narrow Read Model in IndexedDB, Off by Default, Keyed by Actor, Short-Lived, Cleaned at Every Change of Hands

Trace ID: TRC-ADR-0031
Status: Accepted — merged by the owner 2026-11-23 (PR #11318); open questions answered and the text brought in line with the code 2026-11-24 (owner, design chat). Its acceptance records the decision DEC-285 item 3 asks for
Related: D29-K1 (`docs/ui/redesign/decisions-D29-connection-empty.md`), DEC-285 item 3, #7506, #3839 (`service-worker.js`), DEC-336 (an optional channel is off until the person switches it on), `docs/ui/blueprints/mobile-pwa-experience.md` → *Offline & Degraded-Network Behavior*, ADR-0014 (the circuit), ADR-0008

## Context

DEC-285 replaced the reconnect card with a thin band («Немає звʼязку…») and deliberately did **not** promise «Показуємо збережене»: `service-worker.js` (#3839) guarantees that nothing carrying tenant or user data ever enters Cache Storage — only a fixed allowlist of tenant-agnostic static assets does — and an offline cache of data contradicts that guarantee. It needs its own decision: what is stored, by whom it is keyed, for how long, how it is cleaned, and what happens on a shared phone. Until this ADR is accepted the guarantee stands and the band does not say «збережене».

What an offline copy can and cannot be here. FlowOS is Blazor Server: every screen is rendered by the server over a circuit. When the circuit is lost on a screen that is already drawn, the screen stays readable (the band mutes it) — that needs no cache. What cannot work without one is **opening the installed app with no connection at all**: the worker answers `/offline.html` because there is nothing to render a page from. A «saved» view is therefore a second, small renderer on the device, reading a copy the server handed it earlier. That is the whole size of the feature, and it is why its content must be narrow.

## Decision

1. **Where: IndexedDB, never Cache Storage.** The guarantee of #3839 stays word for word true of the worker: nothing carrying tenant or user data is ever put in Cache Storage and the worker never intercepts a data request or a navigation. The snapshot is written by the page through JS interop into one IndexedDB database of the origin — a new store: `IDraftStore` (DEC-285 item 5) is only the precedent for the interop call, it keeps drafts in `sessionStorage`. It is read by the static `/offline.html` the worker already serves; the small script that reads it is added to the worker's precached shell list (`SHELL_ASSETS`, no data in it), and the page's texts exist in uk and en like every screen. The text of `service-worker.js` and the blueprint get one added sentence saying exactly that, and nothing else about the worker changes.

2. **What: the person's OWN upcoming schedule as a student, read-only, and nothing else.** Per entry: class title, start and end, the place as the screen shows it (hall name and address, or «онлайн»), the status of the booking, and the name of the studio or teacher. At most the next 14 days and 30 entries. **Never stored:** anything about payments or money, other people's names or contacts, the person's own contact data, notes, messages, tokens or links that grant access (an online join link included), anything from the teacher, host or administrator views, and nothing from a studio the person does not belong to. The «Актуальне» cell is not copied as a cell: its rows that are own bookings are the same entries; the rest of it (assist rows, counters, invitations) is not stored.

3. **Off by default, switched on by the person.** A setting «Зберігати розклад на цьому пристрої» in «Меню → Моє → Безпека», block «На цьому пристрої» (there is no «Налаштування» since D52-N17), off until switched on, per device — the same rule DEC-336 set for an optional e-mail. While it is off nothing is written, and the band never says «збережене». Switching it off deletes the snapshot on the spot. **An installed PWA offers it once:** a row «Розклад без інтернету · Увімкнути» in «Потребує дії» (board `ActualOfflineOffer`), shown one time per device; «Не зараз» or 30 days without an answer retire it (as D52-X7c). A browser tab never shows that row.

4. **Key: the actor.** One snapshot per `PlatformActorId` per device (`flowos-offline/<actorId>`); every entry carries the `tenantId` it came from, and the offline page draws only entries of the actor that the device's last live session belonged to. A snapshot of another actor is never drawn and is deleted when found.

5. **Term: seven days from the last successful write, and never past the session.** The write happens on each live load of the schedule (the entries are replaced, not appended). The snapshot records `writtenAt` and the end of the session it was written under — the session cookie is `HttpOnly`, so the page cannot read that end itself: the server hands it over together with the entries at each write; the offline page draws it only inside both, shows «Збережено <коли>» so the age is never hidden, and deletes it when either has passed (on the next open, online or not). Entries of past classes are not kept.

6. **Cleaning, at every change of hands.** The snapshot is deleted at **sign-out** twice over: by the page, and by the worker on the same `CLEAR_CACHES` message `sw-register.js` sends (a worker can open IndexedDB; it covers a page script that did not get to run). `Clear-Site-Data: "storage"` on the sign-out response is not used: it would also unregister the worker and drop the push subscription. Deleted also at **sign-in as a different actor** (the stored actor differs from the one signing in); at a **switch of the active space** or a change of the facet (entries of the space left are removed, the page refills on the next live load); on **account erasure**; and when the setting of item 3 is switched off. A sign-out that did not happen (a session that expired, a phone handed over) is covered by the term and the session bound of item 5, not by hope.

7. **A shared phone.** The protection is not encryption — IndexedDB is readable by anyone who holds the unlocked device and the browser profile, and a key kept on the same device would add a claim without adding safety, so none is made. The protection is, in order: off by default (item 3); a narrow set that holds no contact data and no money (item 2); a short term bound to the session (item 5); deletion at sign-out and at a change of actor (item 6). The offline page says in one line that the schedule is stored on this device and how to remove it (the switch). A person who must not leave a trace on a borrowed phone leaves the switch off or signs out.

8. **No writes offline, ever.** Nothing in the snapshot is an action: the band's rule stands («дії поки недоступні»), no booking, cancellation or payment is queued, and the offline page has no button that does anything but open the live app when the connection returns.

9. **Gated and staged.** The implementation is one Task filed after acceptance, behind a default-off release flag (`Release.Pwa.OfflineSnapshot`), delivered as a stack: the setting and the writer with its cleaning; the offline page and the band wording; the help article. It is not filed by this ADR.

## Platform limits, stated

- **Safari in a browser tab** deletes an origin's script-writable storage, IndexedDB included, after seven days without a visit; an installed home-screen PWA is exempt. The seven-day term matches it, but in a Safari tab a snapshot may disappear earlier — that is the platform, not a defect.
- **No persistent storage is requested** (`navigator.storage.persist()` is not called): the browser may evict the snapshot under storage pressure, which suits a copy whose whole point is to be small and short-lived.

## Consequences

- The guarantee of #3839 is unchanged for Cache Storage and gains a precise companion: the only user data on the device outside the browser's own session is this snapshot, in IndexedDB, off by default, with the content, term and cleaning above. A test per rule (what is never written, the term, each cleaning event, the actor mismatch) is part of the implementation Task.
- A second, static renderer exists (the offline page). Its drawing is board-driven like every screen: the boards come before its code.
- Staleness is shown, not hidden: «Збережено <коли>» is the cost of promising «збережене» at all.
- Nothing about hosts, teachers or administrators works offline in this version; a person who needs the host view offline is out of scope, on purpose, because that view is other people's data.

## Owner answers (2026-11-24, design chat)

1. **Off by default** (DEC-336), with the one-time offer of item 3 in an installed PWA.
2. **Term: seven days**, never past the session.
3. **14 days ahead, at most 30 entries.**
4. **No access-granting link is stored**, the online join link included; an online class shows its time, the link appears when the live app is back.
5. **No teacher, host or administrator view** offline. A teacher's own day offline is a separate decision, because it holds students' names.

Boards come first: the offline page, the block «На цьому пристрої» in `SecurityFull`, and the offer row in «Потребує дії». The implementation Task follows them, behind `Release.Pwa.OfflineSnapshot`, delivered as a stack (item 9).

## Alternatives considered

- **Nothing — keep the guarantee and the band as DEC-285 left them.** Possible and cheap; this is what stands until acceptance. The cost is an empty screen for an installed app opened without signal.
- **Let the service worker cache page responses.** Rejected: server-rendered HTML carries tenant and user data, would sit in Cache Storage for any reader of the profile, would go stale against a circuit that renders fresh data, and would break the worker's one structural guarantee.
- **Cache the data API responses.** Rejected for the same reason, and because the screens do not read a public API: they read through the circuit.
- **A full client-side copy of the feed.** Rejected: it would hold other people's data and money state, and it would need a conflict story for writes that this product has refused (item 8).
- **Encrypt the snapshot with a key on the device.** Rejected as a claim without a defence: the key lives where the data lives.

## Rollback / Revisit Criteria

- Withdraw the feature: delete the setting and the snapshot code; the worker needs no change because it never held any of it.
- Revisit the term and the set after the first month of use and after the first report of a phone that changed hands with the switch on.
- Revisit item 1 if telemetry shows almost nobody switches it on and the owner wants the installed-only default.
- Revisit if the product ever gains a queued offline write: that is a different ADR with a conflict model, not an extension of this one.

## Related Documents

- `docs/ui/redesign/decisions-D29-connection-empty.md` (D29-C1…C4, K1…K9) and DEC-285
- `src/Web/FlowOS.Web/wwwroot/service-worker.js` (the guarantee), `docs/ui/blueprints/mobile-pwa-experience.md`
- `docs/process/feature-flags.md` (the default-off flag)
