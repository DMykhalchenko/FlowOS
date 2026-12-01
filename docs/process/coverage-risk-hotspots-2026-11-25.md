# Coverage Risk Hotspots — snapshot 2026-11-25

Trace ID: TRC-PROC-COVERAGE-HOTSPOTS-001

The second reading of the «Risk Hotspots» table of the coverage report (task #11443, epic #11147), the successor of [the 2026-11-24 snapshot](coverage-risk-hotspots-2026-11-24.md) (#11308). That reading tested what needed a test and LEFT AS IS nine code-to-text lookup maps and a generated render tree; this one resolves the maps instead of reading them again. Policy as in #11149: a trend, no coverage threshold.

## Where it comes from

| | |
|---|---|
| Report | the `coverage-report` artifact of the `nightly` workflow, run `45526989916` (`gh run download 45526989916 -n coverage-report`) |
| Commit | `2003e55e729fa06d78afbf464fe2a82972fb9715`, scheduled run of 2026-11-25 01:36 UTC |
| Merged from | 269 Cobertura files, 65 assemblies, 6 313 classes, line coverage 94 % (448 386 of 476 682 lines) |
| The table | ReportGenerator prints the 20 worst rows by Crap score and has no setting that lists more, so «above the cut» is the whole table |
| The cut | every listed row (lowest Crap score 506): Crap = CC² × (1 − coverage)³ + CC, so 506 is what a method of complexity 22 scores at 0 % coverage |
| Read from | the same table the owner showed in chat on 2026-11-25; its twenty rows are the ones below, in the same order |

The «coverage» column is NOT read from the report: the table prints only the Crap score and the complexity, so the coverage is what those two imply (Crap − CC = CC² × (1 − coverage)³). A method of complexity 26 and Crap 702 is at 0 %.

## What moved since 2026-11-24

Off the table since 2026-11-24: the seven rows that snapshot classified «tested» (`ActionItemSheetHost.BuildRenderTree`, `PeopleClient.ResolveNamesAsync`, `ProfileHeroClient.GetPractitionerHeroAsync`, `PublicVenuelessGuestRegisterEndpoints.HandleRegister`, `ActivateFacetPage.PrepareSheetAsync`, `EventDetailClient.GetLeaderReplacedOfferAsync`, `AccountEndpoints.HandleResetPassword`), the three measurement gaps (`TelegramCreateBookingHandler.HandleAsync`, `MetaSendApi.PostAsync`, `TelegramUpdateDispatcher.DispatchAsync`) and the generated `ActivateFacetPage.BuildRenderTree`. The nine maps of the 24.11 table are still there and now head it. Eleven rows are new, six of them at 0 % (`StudentWaitlistClient`, `MyTeachersClient`, `SignUpListClient`, `ClassInvitationClient`, `TeamChatPane`, `SubscriptionBillingScheduler`).

## The 20 rows

Kinds: **lookup** — each arm is `code → text/status`, the complexity counts arms, not decisions (resolved by turning the map into data, with a table-driven test that reads every row); **test** — untested logic that takes a test; **generated** — the Razor compiler's render tree. The last column is the layer of the stack of #11443 that takes the row.

| # | Method | Assembly | CC | Crap | Implied coverage | Kind | Layer |
|---|---|---|---|---|---|---|---|
| 1 | `SecuritySettingsBody.get_StatusMessage()` | Web | 180 | 4852 | 48 % | lookup | 2 |
| 2 | `DomainErrorLocalizer.HttpStatusFor(...)` | BuildingBlocks.Application | 155 | 4639 | 43 % | lookup | 1 |
| 3 | `SignInPage.get_ErrorMessage()` | Web | 244 | 3537 | 62 % | lookup | 2 |
| 4 | `VenuelessBookingPage.get_GuestErrorMessage()` | Web | 77 | 1957 | 32 % | lookup | 3 |
| 5 | `BookingWidgetPage.RefusalKey(...)` | Web | 84 | 1608 | 40 % | lookup | 3 |
| 6 | `PrivacyRequestsPage.MapError(...)` | Web | 39 | 1560 | 0 % | lookup | 4 |
| 7 | `SubscriptionDetailPage.MapActionError(...)` | Web | 61 | 1337 | 30 % | lookup | 4 |
| 8 | `FeedbackQueuePage.MapError(...)` | Web | 54 | 1284 | 25 % | lookup | 4 |
| 9 | `CompletePhoneSignupPage.get_ErrorMessage()` | Web | 56 | 846 | 37 % | lookup | 2 |
| 10 | `StudentWaitlistClient.GetQueuedAsync()` | Web | 26 | 702 | 0 % | test | 5 |
| 11 | `MyTeachersClient.GetAsync()` | Web | 26 | 702 | 0 % | test | 6 |
| 12 | `SignUpListClient.GetAsync()` | Web | 26 | 702 | 0 % | test | 7 |
| 13 | `BookingPage.GuestErrorMessageFor(...)` | Web | 85 | 679 | 57 % | lookup | 3 |
| 14 | `EventDetail.BuildRenderTree(...)` | Web | 624 | 651 | 96 % | generated | — |
| 15 | `SubscriptionBillingScheduler.RunFinalizeCancellationSweepAsync()` | Platform.Infrastructure | 24 | 600 | 0 % | test | 8 |
| 16 | `ClassInvitationClient.GetAsync()` | Web | 24 | 600 | 0 % | test | 7 |
| 17 | `TeamChatPane.LoadOlderAsync()` | Web | 24 | 600 | 0 % | test | 8 |
| 18 | `PaymentsSettingsBody.MapError(...)` | Web | 53 | 598 | 42 % | lookup | 4 |
| 19 | `ConductorPhoneAddClient.ConfirmAsync()` | Web | 30 | 513 | 19 % | test | 9 |
| 20 | `ConductorPhoneAddClient.AttachAsWalkInAsync()` | Web | 22 | 506 | 0 % | test | 9 |

Totals: 11 lookup maps (layers 1–4), 8 rows to test (layers 5–9), 1 generated render tree left as is.

## Layers of the stack

Ten layers: the first plan had five, and the fifth («the untested logic», eight methods that each need a real client over real handlers with stores as doubles) is cut into pull requests of one to two rows each so every one is reviewable — the rows did not change, only the cut (layers 5–9; layers 6–9 re-cut once more on 2026-11-25 when the clients turned out to need a fixture of their own each). Every row of the table is in exactly one of layers 1–9, and the tenth is the reading of the next nightly — the issue's last item, which cannot be true before that nightly has run; `Closes #11443` belongs to it.

1. **`DomainErrorLocalizer.HttpStatusFor`** (row 2) — the 36-arm switch is a `Dictionary<string, int>` (the localizer's own message tables are the precedent in the same file). `DomainErrorHttpStatusTableTests` reads every row (the recorded status of each of the 36 codes), proves every other code of the catalogue answers the 422 default, and an unknown code too; shown red against a table with a row removed. This snapshot is part of it.
2. **The account and security family** (rows 1, 3, 9: `SecuritySettingsBody.StatusMessage`, `SignInPage.ErrorMessage`, `CompletePhoneSignupPage.ErrorMessage`) — they share the OTP codes and their copy, so one table class serves all three.
3. **The booking family** (rows 4, 5, 13: `VenuelessBookingPage.GuestErrorMessage`, `BookingWidgetPage.RefusalKey`, `BookingPage.GuestErrorMessageFor`) — one guest-refusal table.
4. **The operator and settings pages** (rows 6, 7, 8, 18: `PrivacyRequestsPage.MapError`, `SubscriptionDetailPage.MapActionError`, `FeedbackQueuePage.MapError`, `PaymentsSettingsBody.MapError`).
5. **`StudentWaitlistClient.GetQueuedAsync`** (row 10) — the student's «у черзі · N» rows: the real client over real handlers, stores as doubles; the class that is cancelled, begun or unreadable is not a row, the rest are earliest first with their studio and leader.
6. **`MyTeachersClient.GetAsync`** (row 11) — «Мої викладачі»: a teacher's row from an open channel, the student's own contact shown only where the student shares it and the edge does not switch it off, the spaces from the CRM clients.
7. **The two other scope-per-operation clients** (rows 12, 16: `SignUpListClient.GetAsync`, `ClassInvitationClient.GetAsync`).
8. **A sweep and a pane** (rows 15, 17: `SubscriptionBillingScheduler.RunFinalizeCancellationSweepAsync`, `TeamChatPane.LoadOlderAsync`).
9. **The conductor's phone add** (rows 19, 20: `ConductorPhoneAddClient.ConfirmAsync`, `AttachAsWalkInAsync`) — `ConfirmAsync` on a real in-memory Identity with the real verification-code aggregate (what is refused before the code is spent, what a refused code leaves behind, the account a new person gets, an existing one), and `AttachAsWalkInAsync` (widened from `private` to `internal`, as `TryAttachOnActorRouteAsync` beside it is) over the real occurrence aggregate. Not reached, and why: `create_failed` and the «a holder appeared in between» refusal both need a race the in-memory store cannot make, and the booking route before the start is no hotspot row.
10. **The reading of the next nightly** (the issue's fourth item) — after the nightly of 2026-11-26 01:30 (`gh run list --workflow nightly.yml`) the table is read as the last section says, a dated section is added here, and `Closes #11443` goes on that pull request.

Each test of layers 5–9 is shown red against a mutated method first.

In layers 2–4 each `switch` of `code → Localizer[key]` becomes a table class of `code → resource key` (a type of its own, so a test can reach it), and one table-driven test per table proves that every code resolves to a key that exists in both the neutral and the Ukrainian resource file, and that an unknown code takes the stated default. Each test is shown red against a table with a row removed.

**Left as is, with the reason:** row 14, `EventDetail.BuildRenderTree` (CC 624, implied coverage 96 %) — the render tree the Razor compiler generates from `EventDetail.razor`; its score is the 624 branches, which are the page's `@if`s and `foreach`es, not untested logic, and it falls only when the component is split, which is a UI task with its own board work, not a coverage one.

## The next reading

The next nightly `coverage-report` artifact (`gh run list --workflow nightly.yml`, then `gh run download <run-id> -n coverage-report`; the table is `index.html`, the block `<risk-hotspots>`). After layer 3 the top rows should be below the cut above, or each row still above it names its reason here.
