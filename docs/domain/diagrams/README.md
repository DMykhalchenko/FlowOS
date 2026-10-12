# Domain diagrams — снимок 2026-10-12, перегенерировать через `flowos diagram generate` (D16 v2.1)

Snapshot of the current model for the D16 transfer. The full derived diagrams stay host-local
(`flowos diagram generate`, ADR-0018); these are the D16-relevant slices with gaps marked
(`<<GAP>>` = absent in code, `<<exists…>>` = present). Regenerate the real ones before relying on them.

| File | Module |
|---|---|
| 00-overview-events-contracts | cross-module events and BuildingBlocks contracts |
| 01..08 | Scheduling, Booking, Attendance, Leasing, Payments, Memberships, Notifications, Platform (incl. Auth) |

## D16 v2 §6 against the code

| § | Item | Status | Evidence |
|---|---|---|---|
| 1 | Premises descriptor `PremisesKind` | нет | `Tenant` has Name, Slug, StreetAddress, AddressLocality, Coordinates; no kind |
| 2 | `OperatingMode` (Rental / OwnSchedule / Both) | нет | no occurrence anywhere |
| 3 | `HallBooking` Pending→Confirmed/Declined/Cancelled | нет | Leasing has `HostLease` (host proposes) and `RentCharge`; no teacher-initiated request |
| 3 | Hall occupancy Free / OwnSchedule / Rented | нет | `GetOverlappingAsync(hallId)` returns own slots only; no free-hours-per-day read |
| 4 | Rent calculation | частично | `RentCharge` exists, raised at `ScheduleCreated` under a live lease at `HostLease.RateKopecks`; Cancelled by `ClassCancelled`. Record-only (DEC-096) |
| 4 | Free cancel 24 h | нет | `RentChargeOnClassCancelledHandler` cancels the charge on ANY cancellation, no time window |
| 5 | Quotas (rentable halls, online) | нет | only the binary `IProEntitlementQuery.IsProAsync`; no counts, no limits |
| 6 | Online by quota instead of Pro gate | нет | `EnsureOwnerIsProAsync` in `CreateScheduleSlotCommand`/`CreateSlotSeriesCommand`, key `platform.pro_required` |
| 7 | Amenities, incl. child-friendly | нет | `PlaceCharacteristics` (Platform, per tenant) holds only `DisciplinesWelcomed` |
| 7 | Nearby | нет | — |
| 8 | `RentalTerms` | частично | `HostLease.RateKopecks` per lease; no per-hall hourly/evening price, confirmation mode, free-for list |
| 9 | `ClassPlace` | частично | `HallId?` + `GeoLocation?` + `Location?` exist; tenant-owned slot REQUIRES a hall; Online forbids hall/address (INV-SCH-010); Hybrid = #7308 |
| 9 | Format default from context | нет | `ClassFormat` InPerson/Online only; creation takes the format explicitly |
| 10 | `AlarmPolicy` | нет | — |
| 10 | Slot status Alarm = 4 | нет | `ScheduleSlotStatus` Draft/BookingOpen/Cancelled; Paused = 3 is #7309 |
| — | Class parts | нет | `ScheduleSlot.Discipline` is one string, `InstructorId` one leader |
| — | Phone + passkey sign-in | есть | `FlowOSUser.PhoneNumber`, `PhoneVerificationCode`, `PhoneOtpPurpose.UnauthenticatedBooking`, `MapPasskeyEndpoints` |
