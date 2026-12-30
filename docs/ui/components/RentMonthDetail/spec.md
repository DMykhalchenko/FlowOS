# RentMonthDetail — spec

| field | value |
|---|---|
| **Type** | `RentMonthDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/RentMonthDetail.razor` (#13165) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6b — detail-sheet family |
| **Board** | `canvas/RentMonth.html`, `canvas/RentMonthEmpty.html`, `canvas/RentMonthDark.html`, `canvas/DeskRentMonth.html`, `canvas/DeskRentMonthEmpty.html`, `canvas/DeskRentMonthDark.html` — via [`board-index.md`](../../redesign/board-index.md); decision D52-P13 |

What the halls of a space brought in one month, for its owner. Opened from the month's figure at the head of «Оплати → Оренда» (`RentLedgerSummary`). It reads; it changes nothing.

## What is counted

| Figure | Rule |
|---|---|
| The month | a class or a rented window belongs to the month it **starts** in, in the space's time zone, whenever the money came — so «отримано» here may differ from the head of the ledger, which counts by the day the money was marked |
| Sum | the rent charges `Due` + `Settled`, a late cancellation included; `Waived` and `Cancelled` are not owed |
| Hours | confirmed rented windows that are over, plus a class of a teacher in the hall outside any such window (a class under a lease). A window given for free counts: the hall was in use |
| Classes | a teacher's classes in the hall that are over and were not cancelled; the space's own classes are not rental |
| People | present in **closed** classes, summed per hall. A class with fewer than `AggregateDisclosure.MinimumGroupSize` (3) is not added; it is said in words («на одному менше 3», «менше 3 людей») |
| Halls | only those with a charge, hours or a class in the month, by sum. A class under a lease that named no hall, and a hall that no longer exists, stand under «Зал не вказано» |

The computation is `RentMonthCalculator`; `IRentMonthClient` reads Leasing, Scheduling and Attendance in one scope of its own (ADR-0014). No name of a person reaches the DTO.

## States

- **Month switch** — two 44 px steps; «Наступний місяць» is disabled on the month that runs now. A late answer of a month already left is dropped.
- **Empty** — one line «У серпні зали не орендували.» and no file key.
- **Loading** — `FlowSkeleton`; **failure** — `FlowErrorState` with a retry.

## The file

One key, «Завантажити CSV» (the dock on a phone, the panel's foot from 768 px): `rent-YYYY-MM.csv`, UTF-8 with a BOM, a row per hall and «Разом», the rows of the screen. The decimal mark follows the interface language, and the separator is `;` beside a decimal comma. The two people columns say the threshold in their headings. A name that starts like a formula is written as text.

## API

| Parameter | Type | Purpose |
|---|---|---|
| `LandlordTenantId` | `Guid` | the space |
| `Year`, `Month` | `int` | the month it opens on |
| `OnClose` | `EventCallback` | the dock's «Назад» |
