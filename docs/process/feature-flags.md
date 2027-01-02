# Feature-Flag Policy

Trace ID: TRC-PROC-FEATURE-FLAGS-001

## Purpose

State **when** behaviour must sit behind a flag, and the lifecycle a flag follows — so a
release (`project-management/release-windows.md`) can promote `main` on any day without ever
choosing between shipping broken behaviour and waiting.

This is the **policy**. The **mechanism** — scopes, the provider rules, `IsProAsync` plan gating — is
`docs/architecture/feature-flags.md` (TRC-FEATURE-FLAGS-001). Policy says *what and when*; architecture
says *how*. The two must not be conflated, and this document does not restate the mechanism.

## The one flag kind this policy governs: the release flag

FlowOS already has runtime gates — but **none of them is a release flag**, and reaching for one of them
to hide unfinished work is a category error:

| Existing gate | Answers | Not a release flag because |
|---|---|---|
| `ExternalCapability` (`IProviderCapabilityRegistry`) | is this provider licensed/configured/active for this **tenant** | it is tenant-scoped provider *licensing*, not a dev toggle |
| `IIntegrationFeatureFlags` / `IPaymentFeatureFlags` | which providers the platform *offers* | a static platform list, flipped by config, not per-change |
| `IProEntitlementQuery.IsProAsync` | is this subscription **paid** | it gates a *finished* capability by plan, not an *unfinished* one by readiness |

A **release flag** answers a fourth question none of those does: *is this user-visible behaviour finished
and verified enough to be seen?* It exists so that incomplete work can be **merged and promoted while
staying dark**, and it is removed once the work is done. This is the kind this policy is about.

The mechanism is built (#6980): declare a flag in `ReleaseFlags` and read it through `IReleaseFlagGate`
(`FlowOS.BuildingBlocks.Application.Releases`), the single injected read path usable from Web and
Application. How to declare one and its config convention are in `docs/architecture/feature-flags.md`.

## What must be flagged

**Any user-visible behaviour that is merged to `main` before it is complete and staging-verified.**

If a change is whole and verified, it does not need a flag — it simply ships. A flag is for the case
where code must land on `main` (to keep merging continuous and avoid long-lived branches) *before* its
behaviour is ready for a user to meet. The test is **user-visible**: an internal refactor, a new
unused service, a migration that adds a nullable column — none is user-visible and none needs a release
flag. A new page, a new button, a changed flow, a new field a user can see or act on — does, until it is
done.

**Default-off, always.** A release flag is born off and stays off until the behaviour behind it is
complete and verified on staging. A flag that defaults on is not a release flag — it is a merged feature
with an off switch nobody will find.

## Per environment: on at staging, off in production

"Default-off" is the code default and the **production** state. **Staging is the opposite: a flag is `true`
in `src/Web/FlowOS.Web/appsettings.Staging.json` from the PR that declares it** — owner rule, 2026-10-18.
Behaviour that is dark on the stand where it is verified cannot be verified, and "staging-verified" in
*Enable* below means exactly this: it was on, and someone used it. Production stays off until the owner says
so; `appsettings.Production.json` names no flag, or `false`.

Two guards keep this from decaying (`ReleaseFlagEnvironmentTests`): every flag in `ReleaseFlags.All` must be
`true` in `appsettings.Staging.json` unless it is on that test's named exception list, each entry carrying
its reason; and production may run only the flags on its allowlist, which is the owner's word written down.
The list is empty: every flag is on at staging (owner 2026-12-20, #13241), and only the owner's word puts one
on it.

**An environment variable beats these files.** The stand compose forwards each flag as
`Release__<Group>__<Name>: ${…:-<default>}`, so a `:-false` default on staging silently switches off a flag
FlowOS turned on (measured on the running staging container, flowos-ops#2461). Staging composes default to
`true`; prod and demo to `false`.

**Enabling a flag in production is a separate PR, on the owner's word** (owner, 2026-10-18 14:20). Nothing
else turns one on there, including the PR that declares it.

**Declaring a flag touches several places, and `ReleaseFlagDeclarationPlacesTests` (flowos-ops#2781) names every
missing one in a single message:** `ReleaseFlags.cs` (declaration and `All`), `appsettings.Staging.json`, the row in
the table below, the unit mirror `ops-release-flags.txt`, and — where flowos-ops is checked out — its
`deploy/flowos/release-flags.txt` and the `Release__…` passthrough in the staging, prod and demo composes.

### The flags — the owner's ruling per environment (DEC-368)

This table records the owner's intent and the condition each flag has before production. What is *actually*
on is `appsettings.*.json` and `ReleaseFlags.All`; the table does not replace them and goes stale when a flag
is added or removed, so read the files when the two differ.

| Flag | Staging | Production |
|---|---|---|
| `Release.Delivery.ReleaseNotifications` | on | **on** — the one flag `appsettings.Production.json` names as `true` |
| `Release.Booking.EmbedWidget` | on — `true` in `appsettings.Staging.json` and, at the owner's ruling, also on through the compose environment; keep it; the task to switch it off is cancelled | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off |
| `Release.Booking.TransferProposal` | on — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line and compose keys follow (#12188, D52-X69) | off — until it is walked on staging with the real action (propose, agree, decline, lapse, withdraw) and the owner says so |
| `Release.Booking.SaveForNextTime` | on | off — «Зберегти на наступний раз?» after a first booking with a teacher or in a space: the discipline, the teacher and the space saved in one press, on the in-app sheet and on both public booking pages (D52-X109, boards `BookedKeep`, `BookedKept`, `DeskBookedKeep`, #13771) |
| `Release.Scheduling.ClassPlaceItem` | on (owner rule 2026-10-18, everything behind a flag is on at staging) — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line follows | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off — the item «Додайте адресу заняття» (#8950, INV-SCH-020) has its row in layer 4, by the board; the owner says when |
| `Release.Attendance.SealedRosterCorrection` | on (owner rule 2026-10-18) — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line follows | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off — fixing the list of a class that is over, inside 48 hours of its end (#9161, DEC-390, boards `AttendSealed`); the owner says when |
| `Release.Feed.SoonBanner` | on (owner rule 2026-10-18) — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line follows | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off — the «Скоро» strip at the top of «Актуальне» (#8762, DEC-273, board `ActualSoon`); the owner says when |
| `Release.Feed.ReflectionRow` | on (owner rule 2026-10-18) — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line follows | off — the door to «Як пройшло?» as a row of «Потребує дії» («вчора 19:00 · … · як пройшло? · Відповісти», D20-T1, board `ActualReflect`, #12046) instead of the card in the stream; the owner says when |
| `Release.Help.Choice` | on (owner rule 2026-10-18) — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line follows | off — the «?» key stays, on the pages an article speaks of. On: the mark on every page of a signed-in person opens «Чим допомогти?» (#13702, DEC-453, D52-K25, boards `WaiterKey`, `WaiterMenu*`); the owner says when |
| `Release.Feed.WaiterHint` | on (owner rule 2026-10-18) — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line follows | off — the hint under a class that has just ended, in «Актуальне» (#13678, DEC-452, boards `Waiter*`); the owner says when |
| `Release.Feed.NextClass` | on | off — «Наступне заняття» for a student who attended a class and has nothing booked: first in «Актуальне», on «Зараховано», and «Мої» of «Викладачі» lists who taught it through a space (D52-X108, boards `ActualNext`, `ReflectDoneNext`); the owner says when |
| `Release.Account.TelegramSignIn` | on (owner 2026-12-20, every flag is on at staging, #13241) — `true` in `appsettings.Staging.json`; was off from 2026-10-30 (#9154) | off — the Telegram row of the sign-in door and sheet, the start of the Telegram sign-in and the platform-webhook monitor (#9152); the owner does not need the bot (2026-10-30) and says when it comes back, removal-by 2027-03-31 |
| `Release.Account.ReviewAccount` | on (owner rule 2026-10-18) — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line follows (flowos-ops#2735) | off — the phone-gate exemption of a review account (#10222, DEC-401) is for the days a Meta App Review runs; the owner turns it on for those days and off after, removal-by 2027-03-31 |
| `Release.Account.SpaceContactSharing` | on (owner rule 2026-10-18) — `true` in `appsettings.Staging.json` | off — the two switches «Бачать викладачі» / «Бачать простори» and a space reading the contact the student shares (D52-V1, #11042), and «Попросити контакти» for the asker (D52-V3, DEC-422: the button, the send and the state; the person's answer is not gated); the owner says when, removal-by 2027-02-28 |
| `Release.Account.ContactOfferOnce` | on (owner rule 2026-10-18) — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line follows | off — the one-time offer «Викладачі не бачать ваших контактів · Показати» to an old account that closed its contact to teachers (D52-V4, D52-X7b, #11042): the sweep, the row in «Потребує дії» and its sheet. Puts a row into the feed of every such account, so the owner turns it on after the staging check; the offer is made once per account whatever the flag does later |
| `Release.Scheduling.ConfidentialClass` | on (owner rule 2026-10-18) — `true` in `appsettings.Staging.json` | off — the leader's «Конфіденційне заняття» switch in the wizard's step 4 and the edit form, the default confidentiality of a confidential discipline's and a sensitive audience's classes (its stamp, sweep and catalogue listing), and the four sensitive «Для кого» audiences (#7673, D49-D12, D52-X10, D52-X10b); on only after the privacy-policy paragraph is through the lawyer (Q7) and the owner says so, removal-by 2027-03-31 |
| `Release.Scheduling.OwnDisciplineCheck` | on (owner 2026-12-20, every flag is on at staging, #13241) — `true` in `appsettings.Staging.json`; until layer 4 of #7669 ships, a class of a discipline missing from its leader's list is refused there | off — a class takes its discipline from its leader's own list: the check in the create, series, edit (a changed discipline only) and open handlers, refused with `schedule.discipline_not_own` (#7669, D49-D8, DEC-353 item 7); on only when layer 4 (the wizard's pills of the leader's list and «+ інша») has shipped, removal-by 2027-03-31 |
| `Release.Landing.Directions` | on (owner rule 2026-10-18) — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line follows | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off — the landing's «Напрями» section and its bar item (#7688 layer 4/4, D51): nine directions with «Знайти →» to `/practitioners?dir=`, «Для кого», the card for a skill that is in no list; the owner says when; removal-by 2027-02-28 |
| `Release.Landing.ClassDoors` | on (owner rule 2026-10-18) — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line follows | off — until the owner says so — the landing's «Знайти заняття» to `/classes/kyiv`, the request line under the hero and the direction pages (#13166, D51-L10/L11); removal-by 2027-03-31 |
| `Release.Classes.Catalogue` | on (owner rule 2026-10-18) — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line follows | on from the owner's word of 2026-11-10 (#9976): the boards of baseline §4.8 and the link boards are ratified, the pages and the guards of §4.7 are merged; the flowos-ops stand composes default it to `true` for demo and prod (flowos-ops#2715) and prod changes at its next recreate. Still the owner's to read: the real supply (`GET /api/platform/class-catalogue/supply`), the thresholds and the `classesOfUk` phrases. Off again by `Release__Classes__Catalogue=false` and a recreate |
| `Release.Attendance.StudioLessOccurrence` | on, once the fail-closed mail holds (below) | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off; **a run with the owner's mailbox is a condition for production** |
| `Release.Leasing.FindHall` | on | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off; to production **after #8008 and on the owner's word** |
| `Release.Notifications.ClassTermsChanged` | on — its mail goes to the sink or test mailboxes only (#8029) | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off; **the owner reads the rendered letter on staging first, then says so** (#8129). It is a flag of its own because the edit that triggers it also comes from the flat form, which the wizard's flag does not cover |
| `Release.Notifications.PayerPaymentReceived` | on (owner rule 2026-10-18) — `true` in `appsettings.Staging.json`; its mail goes to the sink or test mailboxes only (#8029); the flowos-ops `release-flags.txt` line and the three compose passthroughs are in a flowos-ops PR | off — the payer's «Оплату отримано» letter (#10568, DEC-337); **the owner reads the rendered letter on staging first, then says so** |
| `Release.Notifications.ReplyDeadlineReminder` | on (owner rule 2026-10-18) — `true` in `appsettings.Staging.json`; its mail goes to the sink or test mailboxes only (#8029); the flowos-ops `release-flags.txt` line and the three compose passthroughs are in a flowos-ops PR | off — the reminder two hours before the reply-by deadline of an ask (#10483, DEC-267); **the owner reads the rendered letter on staging first, then says so** |
| `Release.Platform.OperatorPro` | on (owner rule 2026-10-18, everything behind a flag is on at staging) — `true` in `appsettings.Staging.json` | off — the operator's «Видати Pro» / «Призупинити Pro» keys and forms (DEC-415, #10646), Admin only; the owner says when, after a real grant to `demo-collab` is read through the widget; removal-by 2027-02-28 |
| `Release.Pwa.OfflineSnapshot` | on (owner rule 2026-10-18, everything behind a flag is on at staging) — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line and the three compose passthroughs follow in a flowos-ops PR | off — the person's own schedule kept on this device in IndexedDB (ADR-0031, #11319): the setting «Зберігати розклад на цьому пристрої», the writer and its cleaning, then the offline page; the owner says when, after the cleaning events are read on a real phone; removal-by 2027-03-31 |
| `Release.Memberships.Gift` | on (owner rule 2026-10-18, everything behind a flag is on at staging) — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line and the three compose passthroughs are in a flowos-ops PR | off — gift memberships (D52-X39, DEC-426, #11551): the plan's «Подарунок» group, the purchase «У подарунок», the activation page, the expiry and refund, the seller's list; the owner says when, after the whole path is walked on staging; removal-by 2027-03-31 |
| `Release.Memberships.PlanTerms` | on (owner rule 2026-10-18) — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line and the three compose passthroughs are in flowos-ops PR 3391 | off — the plan's «Умови користування» (#10850): the text on the plan form and the section of the buy page; the owner says when, after both are walked on staging; removal-by 2027-03-31 |
| `Release.Memberships.Shared` | on (owner rule 2026-10-18) — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line and the three compose passthroughs follow in a flowos-ops PR | off — a shared abonement (#13667, DEC-451): the plan's «Хто користується» group, later the invite and member screens; the owner says when, after the whole path is walked on staging; removal-by 2027-03-31 |
| `Release.Memberships.TeacherGift` | on (owner rule 2026-10-18, everything behind a flag is on at staging) — `true` in `appsettings.Staging.json`; the flowos-ops staging compose passthrough follows in a flowos-ops PR | off — a gift of a teacher's own plan (#12603, D52-X88): the plan's «Подарунок» group, the order paid to the teacher directly, the confirmation, the activation; the owner says when, after the whole path is walked on staging; removal-by 2027-03-31 |
| `Release.Memberships.TeacherSales` | on (owner rule 2026-10-18, everything behind a flag is on at staging) — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line and the three compose passthroughs are in a flowos-ops PR | off — a teacher with no space sells their own abonement (#12666, DEC-417): the menu row «Мої абонементи», the sale from the student card, the money accepted in «Оплати», the redemption at a class; the owner says when, after the whole path is walked on staging; removal-by 2027-03-31 |
| `Release.Gamification.OwnerRules` | on (owner rule 2026-10-18, everything behind a flag is on at staging) — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line and the three compose passthroughs are in a flowos-ops PR | off — the owner's reward rules (#6274, DEC-369, D52-X45): the page «Нагороди» at `/admin/gamification`, its row in «Усе про простір → Люди», the rule editor and the rewards of «Навчання»; the owner says when, after the whole path is walked on staging; removal-by 2027-03-31 |
| `Release.Conversations.FounderWelcome` | on (owner rule 2026-10-18, everything behind a flag is on at staging) — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line, the three compose passthroughs and `FounderWelcome__AccountId` are in a flowos-ops PR; nothing is sent until that id is set | off — the founder's welcome in «Підтримка FlowOS» (D52-X60, D52-X60a, #12102): the student text at sign-up, the teaching text at `/activate` or a new space, in the person's interface language; the owner sets the founder's account in the prod env himself and says when; removal-by 2027-03-31 |
| `Release.Relationships.Seek` | off (owner 2026-12-05) until the match notification (#12147 layer 15) is merged — `false` in `appsettings.Staging.json` and in the flowos-ops staging compose passthrough, named in `ReleaseFlagEnvironmentTests.NotYetOnAtStaging` | off — «Шукаю» kind 1 (D52-X63, D52-X63a, D52-X63e, #12147): the public form `/s/{slug}/шукаю` and `/p/{slug}/шукаю` first, then «Мої запити», the public «Попит» and the notice on a match; the owner says when, after the whole path is walked on staging; removal-by 2027-03-31 |
| `Release.Relationships.SeekTeacher` | on (owner rule 2026-10-18, everything behind a flag is on at staging) | off — «Шукаю» kind 2 (D52-X63c, D52-X63d, #12156): a space looks for a teacher — the host's «Шукати викладача» in «Попит», the teacher's «Запити просторів», the write basis «відгукнувся на запит» and the public «Простори шукають викладачів»; the owner says when, after the whole path is walked on staging; removal-by 2027-03-31 |
| `Release.Relationships.TeachersPage` | on (owner rule 2026-10-18, everything behind a flag is on at staging) — `true` in `appsettings.Staging.json`; the flowos-ops staging compose passthrough follows in a flowos-ops PR | off — the student's page «Викладачі» (#12907, D52-X93) over «Мої викладачі»: the list and the card first, then «Обрані» and «Поруч», the keys and the help; the owner says when, after the whole page is walked on staging; removal-by 2027-03-31 |
| `Release.Leasing.SeekHall` | on at staging with the last layer of the kind 3 stack (owner 2026-12-07; `true` in `appsettings.Staging.json`, and the flowos-ops staging compose default is turned to `true` in its own PR, flowos-ops after #3318) | off — «Шукаю» kind 3 (D52-X63b, D52-X63t, #12320): a teacher's hall request from «Знайти зал» and «Викладання», «Шукають зал» at the host, «Запропонувати зал» and «Забронювати», the public «Шукають зал» and the match notice; the owner says when, after the whole path is walked on staging; removal-by 2027-03-31 |
| `Release.Account.KeyWithoutPhone` | on (owner rule 2026-10-18, everything behind a flag is on at staging) — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line and the three compose passthroughs are DMykhalchenko/flowos-ops#3301 | off — an account keyed by its confirmed e-mail or its Telegram id, with no phone (DEC-432, D52-X63h, #12166): the hard gate passes such an account, and Google, Facebook and Telegram create one without the phone step; the owner says when, after the births are walked on staging; removal-by 2027-03-31 |
| `Release.Account.TelegramOidc` | on (owner rule 2026-10-18) — `true` in `appsettings.Staging.json` | off — «Log In With Telegram» (OpenID Connect + PKCE through oauth.telegram.org) instead of the typed codes (DEC-432, D52-X63i, #12209): the Telegram button hands the browser to Telegram and `/signin-telegram` finishes the sign-in; the owner says when, after both phones are walked on staging; the code screens retire with the flag; removal-by 2027-03-31 |
| `Release.Platform.ProLimits` | on (owner rule 2026-10-18, everything behind a flag is on at staging) — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line and the three compose passthroughs are opened with layer 2a of #12216 | off — Pro lifts limits instead of blocking features (DEC-433, D52-X66, #12216): 20 online payments a month, 3 shop products, 1 widget site without Pro; connecting a provider is free and starts no trial; the owner says when, after every layer is walked on staging and the public pages are updated (layer 4); removal-by 2027-03-31 |
| `Release.Platform.MetricsByCity` | on (owner rule 2026-10-18) — `true` in `appsettings.Staging.json`; the flowos-ops `release-flags.txt` line and the three compose passthroughs ship with layer 4 of #7581 | off — the table «За містами» and the SMS tile on `/platform/metrics` (DEC-316, D37, #7581): spaces, the week's bookings and Pro spaces per city, a city or «Інші міста» row only from 3 spaces; the owner says when, after it is walked on staging; removal-by 2027-03-31 |
| `Release.Payments.ProviderReceipt` | on (owner rule 2026-10-18) — `true` in `appsettings.Staging.json`; flowos-ops `release-flags.txt` and the three compose passthroughs ship in the matching flowos-ops PR | off — monobank's receipt of a payment (D52-X1, #11064): the route that streams it with the payee's own token and the «Чек» row that opens it. Until a live monobank payment is walked on staging |
| `Release.Calendar.MyRequests` | on (owner rule 2026-10-18, everything behind a flag is on at staging) — `true` in `appsettings.Staging.json`; the compose passthrough and the flowos-ops `release-flags.txt` line follow the flowos-ops list | **on** since 2026-11-08 (`secrets/prod.sops.env`, flowos-ops#2699) — was: off — the author's requests and drafts in the phone «Календар» by the board `MyRequestsCalendar` (#8266, DEC-373); needs `Release.Calendar.PhoneBoards`; on at the owner's word, after the tap opens the wizard on «Перевірка»; removal-by 2027-01-31 |
| `Release.Calendar.QuietRequest` | on at staging — `true` in `appsettings.Staging.json` | **off** — the student's empty calendar: one quiet line, no link (#13128: the request is the key «Шукаю заняття» of the page's actions, gated by `RelationshipsSeek`) by the boards `CalendarWeekEmptyRequest`, `CalendarMonthEmptyRequest`, `DeskCalWeekEmptyRequest` (#13112); on at the owner's word after he has read it on staging; removal-by 2027-02-28 |
| `Release.DeveloperPlatform.AppConsent` | on — `true` in `appsettings.Staging.json`; flowos-ops `release-flags.txt` and the three compose passthroughs ship in the matching flowos-ops PR | off — `/apps/consent` and `POST /apps/consent/decide` answer 404 (#12887, ADR-0028), so no studio can install a third-party app until the screen that revokes one is drawn and built. | #12887 | 2027-03-31 |
| `Release.DeveloperPlatform.Console` | on — `true` in `appsettings.Staging.json`; flowos-ops `release-flags.txt` and the three compose passthroughs ship in the matching flowos-ops PR | off — `/developer` and `/developer/apps/{id}` answer 404 (#13019), so nobody can register a third-party app. | #13019 | 2027-03-31 |
| `Release.DeveloperPlatform.StudioApps` | on — `true` in `appsettings.Staging.json`; flowos-ops `release-flags.txt` and the three compose passthroughs ship in the matching flowos-ops PR (#3394) | off — the row «Застосунки» of «Інтеграції» and `/settings?active=apps` are not drawn (#13020, ADR-0028): a studio sees no list of installed apps, no revoke and no report. | #13020 | 2027-03-31
| `Release.DeveloperPlatform.Operator` | on — `true` in `appsettings.Staging.json`; flowos-ops `release-flags.txt` and the compose passthroughs ship in the matching flowos-ops PR | off — `/platform/apps` answers 404 and the operator's menu has no «Застосунки» row (#13021), so no developer or version is decided until the screen is complete. | #13021 | 2027-03-31 |
| `Release.Integrations.AdsConversions` | on — `true` in `appsettings.Staging.json`; flowos-ops `release-flags.txt` and the three compose passthroughs ship in the matching flowos-ops PR | off — no row «Конверсії реклами» in the settings of a space or of a teacher and nothing is sent to Meta, until the policy text is published and a test event with a real token has been seen at Meta (#13976, DEC-456). | #13976 | 2027-03-31 |
| `Release.Shell.DockPrimaryAction` | off — named in `ReleaseFlagEnvironmentTests.NotYetOnAtStaging` until the second layer is in; flowos-ops `release-flags.txt` and the compose passthroughs ship in the matching flowos-ops PR | off — below 1024 px the filter stays the dock's «Дії» column and the fourth key stays «Дії» (#13531, D52-K22). The Android app reads no configuration: it is on there by name in `ShellReleaseFlagGate` (#13954). | #13531 | 2027-03-31 |

**A flag that sends mail is turned on at staging only after the mail cannot reach a real person.**
`StudioLessOccurrence` starts sending reminders and closing letters (owner, 2026-10-18 14:20): staging must
send only to the sink or to test mailboxes. The recipient policy is fail-closed (#8029), and the check after
switching it on is a letter to an address outside the list: it did not leave, and it is in the log and in the
sink (owner, 2026-10-18 21:40).

## Lifecycle

A release flag has exactly three stages, and the third is not optional.

1. **Introduce** — add the flag **default-off**. Record, where the flag is declared: its **owner** (who
   decides when it flips) and a **removal deadline** (a date, not "later"). A flag with no removal date is
   debt with no creditor.
2. **Enable** — flip it on **only when** the behaviour is complete *and* staging-verified with the actual
   action taken (not a screenshot — Definition of Done). The owner flips it. Enabling is a deliberate act,
   not a side effect of merging.
3. **Remove** — once enabled and stable, **delete the flag and the now-dead off-branch** by the recorded
   deadline. The behaviour becomes unconditional. A flag left in after its deadline is a dead mechanism
   that decides nothing (`docs/architecture/feature-flags.md` records the `IsAtLeastAsync` case — a gate
   with no caller is worse than no gate, because it reads as protection).

## Naming

A release flag names the **behaviour** and reads true-when-visible:

```
Release.<Area>.<Behaviour>        e.g. Release.Scheduling.RecurringSlots
```

`Release.` marks it as a temporary release gate — distinct from `ExternalCapability.<Provider>` (the
architecture doc's provider convention) — so a reader and a cleanup sweep can tell a flag that is *meant
to be removed* from one that is permanent. The `ReleaseFlag` constructor enforces this `Release.<Area>.<Behaviour>`
shape; the configuration key is the same name with `:` separators (`docs/architecture/feature-flags.md`).

## In the native shell

The shell (`src/App`) has no configuration to read a flag from, so `ShellReleaseFlagGate` answers **off for every flag** and the registered flags are not mirrored there: a library page that checks a flag shows its off state in the app. This is the same default-off rule, not an exception to it. A flag that must be on in the shell needs the server to tell it, which is a separate change; until then enabling a flag on staging or production changes the web and never the app. How the shell sits next to the weekly window: `project-management/release-windows.md` → *The native shell next to the window*.

## Both states are tested

A flagged path has tests for **both** the on and the off state. Off is not "untested by default": the
whole point is that users meet the off state in production until the flip, so the off state is the one
that must be provably safe. Enabling later must not be the first time the on path runs. Neither state may
rot behind the flag.

## A hotfix never depends on a flag state

A hotfix (`release-windows.md` → *Hotfix lane*) must work **regardless of any release flag being on or
off**. An emergency fix is never gated behind a flag that must first be flipped, and never assumes a flag
has already flipped. If a fix's correctness depends on a flag's position, it is not a hotfix — it is a
feature enable, and it goes with an ordinary release. This keeps the emergency path free of the one kind of state most
likely to be wrong at 3 a.m.

## References

- `docs/architecture/feature-flags.md` — the mechanism (scopes, `ExternalCapability`, `IsProAsync`), TRC-FEATURE-FLAGS-001
- `project-management/release-windows.md` — why unfinished work must be flag-gated so a release never waits for it
- `definition-of-done.md` — the flag DoD item and the live-verification requirement enabling relies on
- `#6980` — the release-flag mechanism this policy depends on (`IReleaseFlagGate`, `ReleaseFlags`)
