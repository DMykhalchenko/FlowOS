// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Tenancy;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.BuildingBlocks.Infrastructure.Privacy;
using FlowOS.BuildingBlocks.Infrastructure.Tenancy;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Web.Privacy;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #4629 — the claim under test: an aggregate that existed BEFORE the outbox landed (so it never
// described itself into the projection — no DomainEventOutboxInterceptor in this test's DbContexts)
// gets exactly one Backfill-origin row per instance, and a second run of the job writes nothing new.
// Every DbContext here is built WITHOUT the interceptor, deliberately: that omission is what "predates
// the outbox" looks like in this test, the same way it looks in a database seven weeks old.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class PersonalDataProjectionBackfillJobTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public PersonalDataProjectionBackfillJobTests(OutboxFixture db) => _db = db;

    private OutboxDbContext Outbox() => new(new DbContextOptionsBuilder<OutboxDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private CrmDbContext Crm() => new(new DbContextOptionsBuilder<CrmDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private BookingDbContext BookingDb() => new(new DbContextOptionsBuilder<BookingDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private AttendanceDbContext Attendance() => new(new DbContextOptionsBuilder<AttendanceDbContext>()
        .UseNpgsql(_db.ConnectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "attendance"))
        .Options);

    private async Task<PersonalDataBackfillResult> RunJobAsync()
    {
        await using var outbox = Outbox();
        await using var crm = Crm();
        await using var booking = BookingDb();
        await using var attendance = Attendance();

        return await PersonalDataProjectionBackfillJob.RunAsync(
            outbox, crm, booking, attendance, new ScopedTenantContextAccessor(), NullLogger.Instance);
    }

    private async Task<List<PersonalDataRecord>> RecordsForAsync(TenantId tenant, string section)
    {
        await using var outbox = Outbox();
        return await outbox.PersonalDataRecords
            .Where(r => r.SubjectTenantId == tenant && r.Section == section)
            .OrderBy(r => r.Id)
            .ToListAsync();
    }

    [Fact]
    public async Task ClientPredatingTheOutbox_GetsExactlyOneBackfillRow()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var client = Client.Create(tenant, "Ніна", $"Д{Guid.NewGuid():N}", $"{Guid.NewGuid():N}@example.com", gdprConsentGiven: true);

        await using (var db = Crm())
        {
            db.Clients.Add(client);
            await db.SaveChangesAsync();
        }

        var result = await RunJobAsync();

        var records = await RecordsForAsync(tenant, "crm.client");
        var record = Assert.Single(records);
        Assert.Equal(PersonalDataRecordOrigin.Backfill, record.Origin);
        Assert.Equal(client.Id.Value, record.SubjectId);

        var fields = JsonSerializer.Deserialize<Dictionary<string, string?>>(record.Fields)!;
        Assert.Equal("Ніна", fields["first_name"]);

        Assert.True(result.ClientRowsWritten >= 1);
        Assert.True(result.ActorsTouched >= 1);
    }

    // DEC-282 (#8781) — a practitioner's student queued as an ACTOR has no client to file the entry under. Reading the entry's ClientId throws for such an
    // entry, so the job must leave it out rather than fail for every tenant's waitlist behind it; the client entry beside it is still backfilled.
    [Fact]
    public async Task WaitlistBackfill_FilesAClientsEntry_AndLeavesAnActorsEntryAlone_WithoutFailing()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var slot = SlotId.New();
        var start = new DateTimeOffset(2099, 1, 2, 9, 0, 0, TimeSpan.Zero);
        var now = start.AddDays(-1);
        var clientEntry = WaitlistEntry.Join(
            tenant, ClientId.New(), slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false,
            slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: start, nowUtc: now, bookerHasActiveBooking: false);
        var actorEntry = WaitlistEntry.Join(
            tenant, BookingSubject.OfActor(PlatformActorId.New()), slot, bookerIsSlotInstructor: false, slotAtCapacity: true,
            duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 2, slotStartUtc: start, nowUtc: now,
            bookerHasActiveBooking: false);
        await using (var db = BookingDb())
        {
            db.WaitlistEntries.AddRange(clientEntry, actorEntry);
            await db.SaveChangesAsync();
        }

        await RunJobAsync();

        var record = Assert.Single(await RecordsForAsync(tenant, "booking.waitlist"));
        Assert.Equal(clientEntry.ClientId.Value, record.SubjectId);
    }

    [Fact]
    public async Task ErasedClient_IsNeverBackfilled()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var client = Client.Create(tenant, "Ніна", $"Д{Guid.NewGuid():N}", $"{Guid.NewGuid():N}@example.com", gdprConsentGiven: true);
        client.Erase(DateTimeOffset.UtcNow);

        await using (var db = Crm())
        {
            db.Clients.Add(client);
            await db.SaveChangesAsync();
        }

        await RunJobAsync();

        Assert.Empty(await RecordsForAsync(tenant, "crm.client"));
    }

    [Fact]
    public async Task SecondRun_WritesNothingNew_ForAlreadyBackfilledData()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var client = Client.Create(tenant, "Ніна", $"Д{Guid.NewGuid():N}", $"{Guid.NewGuid():N}@example.com", gdprConsentGiven: true);

        await using (var db = Crm())
        {
            db.Clients.Add(client);
            await db.SaveChangesAsync();
        }

        await RunJobAsync();
        var afterFirst = await RecordsForAsync(tenant, "crm.client");

        var second = await RunJobAsync();
        var afterSecond = await RecordsForAsync(tenant, "crm.client");

        Assert.Single(afterFirst);
        Assert.Single(afterSecond);
        Assert.Equal(afterFirst[0].Id, afterSecond[0].Id);
    }

    // Two bookings for the SAME client is the case that breaks a naive "does this subject+section
    // already have a row" check: both bookings share the subject (the client) and the section
    // ("booking.booking"), and only their booking_id inside Fields tells them apart.
    [Fact]
    public async Task TwoBookingsForTheSameClient_EachGetsItsOwnBackfillRow()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var clientId = ClientId.New();
        var now = DateTimeOffset.UtcNow;

        var confirmed = Booking.Create(
            tenant, clientId, SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: now.AddDays(1), nowUtc: now);
        confirmed.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        var cancelled = Booking.Create(
            tenant, clientId, SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: now.AddDays(2), nowUtc: now);
        cancelled.Cancel(nowUtc: now, classStartUtc: now.AddDays(2), cancellationWindow: TimeSpan.Zero, reasonCode: "client_request");

        await using (var db = BookingDb())
        {
            db.Bookings.Add(confirmed);
            db.Bookings.Add(cancelled);
            await db.SaveChangesAsync();
        }

        await RunJobAsync();

        var records = await RecordsForAsync(tenant, "booking.booking");
        Assert.Equal(2, records.Count);
        Assert.All(records, r => Assert.Equal(PersonalDataRecordOrigin.Backfill, r.Origin));

        var statuses = records
            .Select(r => JsonSerializer.Deserialize<Dictionary<string, string?>>(r.Fields)!["status"])
            .OrderBy(s => s)
            .ToList();
        Assert.Equal(["Cancelled", "Confirmed"], statuses);
    }

    // #7480 — a practitioner's class in a rented hall carries the hall's tenant AND the student's actor. Booking.ClientId
    // throws for it, and keyed by tenant it would be filed as a studio Client of a hall with no CRM record for them.
    // It backfills as the ACTOR, once, and a second run writes nothing.
    [Fact]
    public async Task RentedHallBooking_IsBackfilledAsTheActor_NotAsAStudioClient()
    {
        var hall = new TenantId(Guid.NewGuid());
        var student = PlatformActorId.New();
        var now = new DateTimeOffset(2030, 1, 5, 9, 0, 0, TimeSpan.Zero);

        var rented = Booking.CreateForActorOnTenantSlot(
            student, hall, SlotId.New(), slotOwnerIsPractitioner: true, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: now.AddDays(1), nowUtc: now);
        rented.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        await using (var db = BookingDb())
        {
            db.Bookings.Add(rented);
            await db.SaveChangesAsync();
        }

        await RunJobAsync();
        await RunJobAsync();

        Assert.Empty(await RecordsForAsync(hall, "booking.booking"));
        await using var outbox = Outbox();
        var records = await outbox.PersonalDataRecords
            .Where(r => r.SubjectKind == PersonalDataSubjectKind.Actor && r.SubjectId == student.Value && r.Section == "booking.booking")
            .ToListAsync();
        var record = Assert.Single(records);
        Assert.Equal(rented.Id.Value.ToString(), JsonSerializer.Deserialize<Dictionary<string, string?>>(record.Fields)!["booking_id"]);
    }

    // #6546 — a venue-less booking (platform-actor subject, DEC-119/#5158) has no tenant, and
    // Booking.TenantId/ClientId both throw for one by construction. Mixed in alongside a real
    // tenant-scoped booking, it used to crash the WHOLE job (an unhandled InvalidOperationException on
    // every boot once any venue-less booking existed) rather than being skipped as out-of-scope for
    // this tenant-scoped export.
    [Fact]
    public async Task VenuelessBooking_IsSkipped_TenantScopedBookingStillBackfills()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var clientId = ClientId.New();
        var now = DateTimeOffset.UtcNow;

        var tenantScoped = Booking.Create(
            tenant, clientId, SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: now.AddDays(1), nowUtc: now);
        tenantScoped.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        var venueless = Booking.CreateForVenuelessEvent(
            PlatformActorId.New(), SlotId.New(), bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: now.AddDays(1), nowUtc: now);

        await using (var db = BookingDb())
        {
            db.Bookings.Add(tenantScoped);
            db.Bookings.Add(venueless);
            await db.SaveChangesAsync();
        }

        // The whole point: this must not throw booking.tenant_id_not_applicable_for_platform_subject.
        await RunJobAsync();

        var records = await RecordsForAsync(tenant, "booking.booking");
        var record = Assert.Single(records);
        Assert.Equal(tenantScoped.Id.Value.ToString(), JsonSerializer.Deserialize<Dictionary<string, string?>>(record.Fields)!["booking_id"]);
    }

    // Booking/waitlist/attendance existence is checked via LoadKnownInstanceIdsAsync (JSON-parse +
    // Guid.TryParse on booking_id/entry_id), a different code path from the CRM subject-level check
    // SecondRun_WritesNothingNew_ForAlreadyBackfilledData exercises above -- a regression in that
    // parsing (field-name typo, JSON casing, a Guid that fails to round-trip) would duplicate rows on
    // every boot and go undetected without a run-twice test on THIS path too (#4629 review).
    [Fact]
    public async Task SecondRun_WritesNothingNew_ForAnAlreadyBackfilledBooking()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var clientId = ClientId.New();
        var now = DateTimeOffset.UtcNow;

        var confirmed = Booking.Create(
            tenant, clientId, SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: now.AddDays(1), nowUtc: now);
        confirmed.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        await using (var db = BookingDb())
        {
            db.Bookings.Add(confirmed);
            await db.SaveChangesAsync();
        }

        await RunJobAsync();
        var afterFirst = await RecordsForAsync(tenant, "booking.booking");

        await RunJobAsync();
        var afterSecond = await RecordsForAsync(tenant, "booking.booking");

        Assert.Single(afterFirst);
        Assert.Single(afterSecond);
        Assert.Equal(afterFirst[0].Id, afterSecond[0].Id);
    }

    // The bug the review caught: ClientInactivated describes into the SAME "crm.client" section as
    // ClientCreated, with only status/occurred_at. A naive "does a crm.client row already exist" check
    // would read that stub as "already backfilled" and permanently skip writing the client's actual
    // name and email.
    [Fact]
    public async Task ClientWithOnlyAnInactivationStub_StillGetsItsNameAndEmailBackfilled()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var client = Client.Create(tenant, "Ніна", $"Д{Guid.NewGuid():N}", $"{Guid.NewGuid():N}@example.com", gdprConsentGiven: true);

        await using (var db = Crm())
        {
            db.Clients.Add(client);
            await db.SaveChangesAsync();
        }

        // Simulate a live ClientInactivated event landing (status-only, "crm.client" section) BEFORE
        // the backfill ever runs -- the exact shape a pre-outbox client that was later deactivated
        // would have.
        await using (var outbox = Outbox())
        {
            var described = new DescribedPersonalData();
            described.About(PersonalDataSubject.Client(tenant, client.Id.Value), "crm.client")
                .Field("status", "Inactivated")
                .Field("occurred_at", DateTimeOffset.UtcNow);
            foreach (var entry in described.Entries)
            {
                outbox.PersonalDataRecords.Add(PersonalDataRecord.Described(entry.Subject, entry.Section, entry.ToJson(), DateTimeOffset.UtcNow));
            }
            await outbox.SaveChangesAsync();
        }

        await RunJobAsync();

        var records = await RecordsForAsync(tenant, "crm.client");
        Assert.Equal(2, records.Count);
        Assert.Contains(records, r => r.Origin == PersonalDataRecordOrigin.Backfill
            && JsonSerializer.Deserialize<Dictionary<string, string?>>(r.Fields)!.ContainsKey("email"));
    }

    [Fact]
    public async Task AttendanceMarkedPresent_PredatingTheOutbox_IsBackfilled()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var bookingId = FlowOS.Modules.Attendance.Domain.ValueObjects.BookingId.New();
        var clientId = new FlowOS.Modules.Attendance.Domain.ValueObjects.ClientId(Guid.NewGuid());

        var record = AttendanceRecord.Create(tenant, bookingId, clientId);
        record.MarkPresent();

        await using (var db = Attendance())
        {
            db.AttendanceRecords.Add(record);
            await db.SaveChangesAsync();
        }

        await RunJobAsync();

        var stored = Assert.Single(await RecordsForAsync(tenant, "attendance.attendance_record"));
        Assert.Equal(PersonalDataRecordOrigin.Backfill, stored.Origin);
        var fields = JsonSerializer.Deserialize<Dictionary<string, string?>>(stored.Fields)!;
        Assert.Equal(bookingId.Value.ToString(), fields["booking_id"]);
        Assert.Equal("Present", fields["status"]);
    }
}
