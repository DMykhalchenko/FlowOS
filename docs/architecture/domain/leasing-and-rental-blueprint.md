# Leasing and the Rental of a Hall — Design Note for Chain B

Trace ID: TRC-LEASING-RENTAL-001

Status: living note; the owner's answers of 2026-10-17 are recorded in DEC-362 and repeated in section 3. Sources: DEC-094/096/098, DEC-221, DEC-228, DEC-235..237, DEC-284, D16, D18, D28.

## 1. What exists (as of 2026-10-17)

| Piece | Where | PR |
|---|---|---|
| `RentalTerms` — hour and evening price, the evening window «Від – До» and the weekend option (DEC-284, #7981), confirmation mode, `FreeCancelHours`, «Безкоштовно для», `IsRentable`, `RentableSince` | Leasing | #7857, #7869 |
| The free-cancel window on the per-class charge (`RentChargeOnClassCancelledHandler`) | Web | #7857 |
| `ScheduleSlot.CreateDraft`, the invariants at `OpenBooking`, the Pro gate / taxonomy / overlap checks for a draft | Scheduling | #7858, #7863 |
| `HallRentalRequest` — Pending → Confirmed / Declined / Cancelled; confirmation prices the window, creates a `HostLease` (active, zero per-class rate), under a per-hall advisory lock | Leasing | #7867 |
| `IPlanQuotaQuery` + `PlanQuotaQuery` (`Platform:PlanQuotas`) | BuildingBlocks, Platform | #7861 |
| The rentable-halls quota guards `SetRentalTerms`; a hall beyond a lowered limit takes no new request or confirmation; per-studio lock; `RentableSince` | Leasing | #7869 |
| The rental's charge (`rental-<requestId>`), the free-cancel rule on `HallRentalCancelled`, `LateCancelledAt` | Leasing, Web | #7872 |
| The landlord's list of charges with «чекає» and «отримано за місяць», the month in the studio's zone | Leasing | #7878 |

The money is recorded and never moved (DEC-096). A confirmed rental is billed ONCE, for its window (DEC-237); a class inside the window raises no per-class charge because the lease a confirmation creates carries a zero rate.

## 2. How the pieces meet

A teacher requests a window (`HallRentalRequest.Request`); the hall's `RentalTerms` must say it is for rent, the quota must keep the hall, the studio's own classes and other confirmed rentals must not fill the window. Confirmation (by the studio, or at once under `Auto`) re-checks all of that, prices the window from the terms in force at that moment, and writes the request and its lease in one unit of work. The charge is raised by an outbox handler from `HallRentalConfirmed`; the free-cancel rule runs on `HallRentalCancelled`.

## 3. The owner's answers of 2026-10-17 (DEC-362 is the authority; this table is its summary)

| # | Question | Answer |
|---|---|---|
| B-1 | The 24 h default without `RentalTerms` | **Without `RentalTerms` a hall is not for rent.** `IsRentable` requires terms. The wizard pre-fills 24 h; the host saves it explicitly. No hidden default in the domain. Prod blocker; staging rows without terms get `IsRentable` cleared. |
| B-2 | «Hall hours» | **In `RentalTerms`:** «Години для оренди» by weekday — the condition of renting, not the physical opening hours. Outside them windows are not offered and a request is refused with a domain error carrying the module prefix, uk and en texts in the same PR. Prod blocker. The key name and the treatment of rows without hours are the author's proposals, open in #7884 (DEC-362). |
| B-3 | Which halls a lowered limit keeps | **The earliest by `Hall.CreatedAt`** — so #7876 first. Confirmed rentals are never cancelled by a lowered limit. Order by name is acceptable on staging only until #7876. |
| B-4 | `FreeCancelHours`: snapshot or current | **A snapshot at the request,** like the price. #7872 is corrected. |
| B-5 | A practitioner renting a studio's hall | **The class belongs to the practitioner** (`SlotOwner` is the person), the hall to the studio by `HostLease`. The draft opens as the practitioner's. The studio sees only the occupancy of the hall (D18). A method on the aggregate, named by its author, with a test. |
| B-6 | A practitioner's draft with no tenant, and the Pro gate | **A new P1 task:** the path that opens it and the gate through `IPlanQuotaQuery` by the person's plan. Until it exists such a draft is not put on a screen. |
| B-7 | The date of the month filter | **The moment the row is about** (the start of the rental window), as built. `RecordedAt` goes into the row's details. |

## 3a. Built for B-2 (#7884)

`RentalTerms.Hours` is a `RentalHours` value: per weekday one span of whole minutes of the hall's local day, or closed. `RequestHallRentalHandler` refuses a window not wholly inside the span of its local day with `hall_rental.window_outside_rentable_hours` (uk and en in `DomainErrorLocalizer`). **Accepted by the owner on 2026-10-17 (§3b):** the key name; a window across midnight is not covered; existing rows migrate to «closed» (nothing requestable until the host states the hours) while staying `IsRentable`.

## 3b. The owner's answers of 2026-10-17, evening (team chat §4; recorded here because an answer left only in chat does not count)

| Question | Answer | Where it lands |
|---|---|---|
| B-2: the key `hall_rental.window_outside_rentable_hours`, a window across midnight, the existing rows | **Accepted as built.** A window across midnight is not supported — one line in the spec. A row without hours is not rented (B-1). | §3a above: the three «author's choices» are now the owner's. |
| B-3: «the earliest» | **Yes, by the age of the hall** (`Hall.CreatedAt`), not by the date the rental was switched on. | Built in #7892; `RentableSince` stays data, never a ranking key. |
| A long rental shows the hall «Rented» for the whole window | **A new P2 task:** a marker of the rental window in the rental event and a correct occupancy by the hour. | #7918 |
| «The visit is restored» for a membership | **A new task to verify.** Until the consumer is found and covered by a test, the UI does not promise «повне повернення» to a membership holder. **If there is no consumer, it is a bug of severity S2:** the person loses a paid visit (owner, 2026-10-17 23:15). | #7919 |
| #7393: an occurrence for a class without a studio | **`INullableTenantOwned`**, like `ActionItem`. Needs a DEC and a row in the scope register of `AGENTS.md`. Unique keys with an empty tenant use `NULLS NOT DISTINCT` (D24-Q15). | #7393 (taken out of `deferred`) |
| #7480: a booking by the owner of the slot (a change of the DEC-119 axiom, privacy) | **Not now.** First a design note, in the way of A0: which 8 places, what changes in DEC-119, who sees what. Then a review by another agent and the owner's word. Code after. | #7480 — the note first |
| The host's task in a rental (`ActionItem`, #7903) | **Accepted that it is deliberately not closed.** One separate line in the chain B epic. | §5 below |

## 3b-1. #7919, measured (2026-10-17): the visit is not drawn until the class seals

There is no consumer of `BookingCancelled` that «returns the visit», and none is needed. A membership visit is drawn **when the occurrence seals** (#3120, owner ruling 2026-07-20: «визит списывается при закрытии») and only for a person who was Present, through one of two doors: the membership recorded on their **Confirmed** booking, or — when no confirmed booking claims them — the membership recorded at a walk-in's admission (#6398, `SealedVisitConsumptionAdapter.cs:138–145`; a confirmed booking always wins, so nobody is drawn on twice). The only caller of `ConsumeVisitHandler` is `MembershipConsumeAdapter`, reached from `SealedVisitConsumptionAdapter`, which skips every booking whose status is not Confirmed. Making a booking by membership only *validates* the membership (`IMembershipValidationPort.ValidateForBookingAsync`); nothing is drawn. So a booking cancelled before the class — as `moved_online` or any other way — has drawn nothing, and there is nothing to restore: **the S2 case does not exist on this path.** Pinned by `SealedVisitConsumptionAdapterTests.ABookingCancelledBeforeTheClass_NeverDrawsTheMembership_ButTheConfirmedOneBesideItDoes` (a mutation that removes the status guard turns it red). **Not measured:** the money side for a pay-per-class booking cancelled as `moved_online` (`PaymentRefundOwedOnBookingCancellationHandler` writes the refund obligation on `BookingCancelled`; whether it is written for this reason was not read); a person who cancels and is admitted again as a walk-in is drawn on by design.

## 3c. The owner's answers of 2026-10-17, 23:15 (team chat; recorded here because an answer left only in chat does not count)

| Question | Answer |
|---|---|
| Where do new chain B tasks hang? | On **#7633**, and its part V is opened at 90 sub-issues. **Not on #7209** — that is a different epic. (Both #7286 and #7402 are at the limit of 100.) |
| The marker of the rental window in `HostLeaseActivated` | **Yes**, a P2 task (#7918). |
| The membership visit | See the row for #7919 in §3b: no consumer means a bug S2. |

## 3c-1. Built for #7918: the marker of the rental window

`HostLeaseActivated` carries `ForRentalWindow` — `true` from `HostLease.GrantForRental` (a confirmed hall rental: its hours are taken), `false` from `Propose` + `Accept` (a standing grant: leave to create classes over weeks, which takes no hour by itself). Scheduling's `LeasedHostGrant` keeps it (`for_rental_window`), and `GetHallOccupancyHandler` paints `Rented` only from a grant that has it set; a class a renter creates under a standing grant is a slot and paints its own hours as before. Rows and outbox messages from before the marker are read by the length of the window — up to 25 hours (a rental never crosses midnight, B-2) is a rental, longer is a standing grant; the migration backfills the same way, and a short standing grant read as a rental only keeps its hours painted, the side that cannot double-book.

## 3d. «Знайти зал» — who sees what (owner's ruling of 2026-10-18, 09:30; built in #7361 slice 1)

The search reads across studios, so what leaves a studio is decided once and pinned by the shape of `FoundHall` (`FoundHallPrivacyTests`).

| Question | Answer |
|---|---|
| Which halls appear | Only a hall whose terms exist and say `IsRentable` (its own row, else the studio's default), inside the plan's rentable-halls limit (`ListOfferedHallsHandler`). A studio that is not Active, or has no coordinates, has no halls in the list. |
| What a teacher sees | Hall and space name, the space's address (public on `/s` already), distance, the hour price, D48 amenity keys, the free hours. «Години для оренди» are applied, not shown as a table. |
| What is never shown | Why an hour is busy: the studio's own class, another rental, and «not offered» all read the same — the hour is absent from `FreeStartsUtc`. No instructor, booking, attendee or the list of teachers a studio lets in free (`FreeForSearcher` answers only for the asker). |
| The searcher's position | A parameter of the call. Not stored. |
| Who may search | A signed-in person with a practitioner profile (`hall_search.practitioner_required`). |

**Amended by the owner, 2026-10-18 10:25.** The hall's own photo (`Hall.PhotoUrl`) **is** given out — the studio publishes it itself — as `HallPhotoUrl`; with none, the space's cover (`CoverKey`); with neither, no preview. A studio the searcher runs as Host is not offered back (they dispose of their own halls directly): the caller passes those studios as `OwnStudios`, and a studio where the person only teaches stays visible. A `Pending` request does not make an hour busy (the host confirms, the first confirmed wins — the same rule as the request handler). The list is the 30 nearest (`FindFreeHallsHandler.DefaultTake`), «Показати ще» is a screen concern; reads are not batched until a measurement says they are slow.

Not built here: the page (slice 2), the rental sheet and «Забронювати» through `RequestHallRentalCommand` (slice 3).

## 3e. The owner's answers of 2026-10-18, 10:20: the evening window and the rental step (DEC-284; #7981)

| Question | Answer | Where it lands |
|---|---|---|
| Can `EveningTo` cross midnight? | **No** — the same rule as «Години для оренди» (B-2). `EveningFrom < EveningTo ≤ 24:00`; 24:00 is allowed so that «до півночі» can be said. `EveningTo ≤ EveningFrom` is a domain error. | `RentalTerms.EveningToMinutes`; `rental_terms.evening_window_invalid` (uk and en in `DomainErrorLocalizer`). |
| Must the evening lie inside the rental hours? | **Yes, inside the «Години для оренди» of that day. If it does not, it is an error, not a silent clip.** Judged on every day that offers any hours; a studio that has stated none has no day to check. | `rental_terms.evening_outside_rental_hours`. A consequence for the wizard: a preset such as «Будні 9–21» needs an evening that ends by 21:00, so the pre-filled 18:00–22:00 has to follow the hours the host picks. |
| A rental not on the 30-minute step | **Rejected, not rounded.** Rounding silently changes the time and the sum the tenant agreed to. Start and end lie on the :00 / :30 grid of the **studio's** clock (Europe/Kyiv), not UTC; the minimum (a rule of the studio's row, DEC-381) is one step unless the host set a longer one (`RentalTerms.MinimumMinutes`, DEC-379 — shorter is `hall_rental.window_below_minimum`). The pickers give only 30-minute steps (D47-P3), so a person does not meet this error: it guards the API and imports. | `RentalTerms.EnsureOnStep`, called by `HallRentalRequest.Request` only (new requests); `hall_rental.window_not_on_step`. The check comes after «in the past» and «too far», so those reasons still win. |
| Weekends | Saturday and Sunday in the studio's time zone, no holidays (DEC-284 item 6, unchanged). | `RentalTerms.WeekendAllDayEvening`. |

**Two rules the author added, accepted by the owner on 2026-10-18 11:05:** the evening's own bounds sit on the same :00 / :30 grid (steps are classified by their start, so an evening of 18:15–21:50 would price differently from what the host set); and a row from before the window is checked against the open days only when its evening or its hours change, so an unrelated save (a price, a cancellation window) is not blocked by the `24:00` the migration gave it.

**The grid binds NEW requests only (owner, 2026-10-18 11:05).** `HallRentalRequest.Request` refuses an off-grid window; `PriceOf` does not ask for the grid, so a request left `Pending` off the grid before the rule existed is still confirmed and is priced by the minute, as it always was. On the grid the minute price and the step price are the same number (the sum of the minute rates over 60 equals the sum of the step rates over 2), so there is one formula, not two. Pinned by `AnOldPendingRequestOffTheGrid_IsStillConfirmed_AndPricedByTheMinute` (the row is moved off the grid in SQL, because the aggregate no longer lets one be made). No production data was read: with this rule it does not matter how many such requests exist.

**For the wizard (#7359), the evening follows the hours — by squeezing (owner, 2026-10-18 11:05).** The pre-filled evening is cut to the hours the host picks: «Будні 9–21» with the default 18–22 gives an evening of 18–21; if the hours end before the evening would begin (9–17), the pre-fill is removed. The host sees the result before saving. The domain checks as usual and corrects nothing.

**Price.** Each minute is charged at the tariff in force on the hall's local clock and the sum is rounded once, half up; on the grid this is the price of each 30-minute step at the tariff of its own start, summed and halved once, so an odd hourly rate loses no kopeck. **Existing rows** keep their price: the old rule charged the evening rate from `EveningFrom` to midnight, so the migration gives them `EveningTo = 24:00` (not the 22:00 a new row is offered).

## 4. The work that follows, in order

1. **Prod blockers (B-1, B-2, B-4):** terms mandatory and the pre-fill separated from the domain; the weekly hours in `RentalTerms` with the refusal and its texts; the `FreeCancelHours` snapshot on the request and the cancel rule reading it.
2. **#7876** `Hall.CreatedAtUtc` (built: set at `Hall.Create`, never changed; `StudioHallDirectory` lists halls oldest first, then name, then id — and `RentableHallQuota` now ranks by that order alone, ahead of «offered first» (`RentableSince`, kept as data but no longer a ranking key) — so the quota keeps the halls longest in use and a rename moves nothing). Halls that predate it carry the time of their `HallCreated` fact where the log still has it, else one shared earliest instant (they rank equal and fall back to name).
3. **#7389** the one-operation cancel of a rental (the class first, then `HallRentalCancelled`).
4. **B-5** the aggregate method that makes the owner follow the lease, and **B-6** the new task.
5. **#7339** the occupancy of a hall by the hour, which now reads the hours of B-2.
6. The screens: the premises wizard **#7359** (it pre-fills the 24 h and asks for the hours) → **#7373 / #7502** the quota row → **#7360, #7361, #7354**.

## 5. Not decided here

The hall's physical opening hours (D16 does not model them); revenue share or any mixed model (DEC-228 rules them out); a Postgres exclusion constraint for overlapping confirmed windows (the advisory lock holds the rule today).

The host's own task for a rental (`ActionItem`, #7903) is deliberately **not** closed by the cancel operation — the owner accepted that on 2026-10-17; it is a separate line of the chain B epic, not a gap of #7903.
