---
paths:
  - "tests/Component/**"
  - "tests/Integration/**"
---

# Learned gotchas — Component and host tests

Trace ID: TRC-PROC-LEARNED-RULES-001

Fakes, bUnit and the test host; the build and CI entries are in `learned-tests-and-build.md`. Same entry contract as `learned-gotchas.md`.

## Entries

### A Component test: no started slot, no `Microsoft.Extensions.Time.Testing`, the EN copy
- **Symptom / check:** `ScheduleSlot.Create` throws `schedule.slot_start_in_past` for a «class that has started» test (it reads the REAL clock): build the slot in 2099 and move the `TimeProvider` of the code under test past its start. `CS0234` on `using Microsoft.Extensions.Time.Testing;` (`time-and-clocks.md` says to write it; wrong in `tests/Component` — declare a small clock class). `FlowOSTestContext` sets no culture, so `IStringLocalizer` uses the neutral `.resx`: assert the English value (16 of 30 new tests failed on «більше не продається» vs "This membership is no longer on sale.") and add the uk copy; for Ukrainian plural forms set `CurrentUICulture = new CultureInfo("uk")` in a try/finally (`StudioPlansSheetTests`).
- 2026-08-12 … 2026-11-20 · Brushka, Tesseract

### A fake registered before `UseClient` in `EventDetailPageTests` is silently replaced
- **Symptom / check:** three tests failed on an empty step (#11698): the helper `UseClient` registers `NullWalkInPaymentClient`. Register your fake AFTER it.
- 2026-11-28 · Brushka

### NSubstitute throws `AmbiguousArgumentsException` when a matcher and a raw value share a type
- **Symptom / check:** `x.Find(Arg.Any<PlatformActorId>(), Student, …)` → «more than one argument of type PlatformActorId»: use `Arg.Any<T>()` for every argument of that type, read the real one with `call.ArgAt<T>(i)` in `Returns`.
- 2026-11-25 · Tesseract

### An in-memory database named inside the options lambda is a new, empty database for every scope
- **Cause / check:** `AddDbContext<…>(o => o.UseInMemoryDatabase("x-" + Guid.NewGuid()))` runs the lambda for every `DbContext`, so each scope gets its own store. Compute the name once outside it, and have one test create in one scope and read in another.
- 2026-11-25 · Tesseract

### A bUnit `SetupVoid(...)` without `.SetVoidResult()` never completes, and completing it runs the code after it for the first time
- **Cause / check:** the pending call is not an error, so a test hangs only when its render reaches it in time (#12119); once completed, 100 launcher tests failed on an undeclared `focusSearch`. After completing a shared handler run the WHOLE Component project. · 2026-12-04 · Tesseract

### A test host that writes media fails with `UnauthorizedAccessException '/var/flowos'`, and `UpdateAsync` does not throw
- **Check:** `services.PostConfigure<FilesystemMediaStoreOptions>(o => o.RootPath = <temp>)`, delete it in `DisposeAsync` (#12132). `UserManager.UpdateAsync` RETURNS a failed `IdentityResult` on a concurrency conflict: check `.Succeeded`. · 2026-12-04

### NSubstitute cannot proxy an internal localizer type, and a bare `ISchedulingHiddenActors` gives a NullReference
- **Check:** declare a small `IStringLocalizer<SharedResource>` class; use `AllVisibleSchedulingHiddenActors` (#12250). · 2026-12-06
