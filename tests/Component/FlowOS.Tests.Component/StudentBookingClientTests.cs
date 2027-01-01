using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;

namespace FlowOS.Tests.Component;

// #2965 — a booking is stored under the per-tenant CRM client id (ResolveOrCreateLinkedClient), NOT the
// student's actor id, and crm.clients.id != linked_actor_id (ADR-0016). The «Актуальне» commitment feed
// used to query bookings by new ClientId(actorId.Value) directly, so a student's own booking never
// matched and was invisible in their feed. StudentBookingClient now resolves the actor → their linked
// CRM client(s) and unions those bookings; these tests fail on the old actor-keyed read.
public sealed class StudentBookingClientTests
{
    [Fact]
    public async Task Upcoming_FindsBookingStoredUnderTheCrmClientId_ResolvedFromTheActor()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();

        // The student's CRM client in this studio — a DIFFERENT id than the actor: this inequality is the
        // whole bug. Querying bookings by the actor id would find nothing.
        var client = Client.CreateLinked(tenantId, actor, "student@example.com");
        Assert.NotEqual(actor.Value, client.Id.Value);

        // A confirmed FUTURE booking stored under the CRM client id (never the actor id).
        var booking = Booking.Create(tenantId, new BookingClientId(client.Id.Value), new BookingSlotId(slotId.Value), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        var sut = Build(
            new FakeBookingRepository(booking, forClientId: client.Id.Value),
            new FakeClientRepository(actor, client),
            new FakeSlotRepository(SeedFutureSlot(tenantId, slotId)),
            new NullTenantRepository(),
            new FakeInstructorRepository());

        var upcoming = await sut.GetUpcomingBookingsAsync(actor, CancellationToken.None);

        Assert.Equal(booking.Id.Value, Assert.Single(upcoming).BookingId);
    }

    // #5565 — a student's own booked class carried neither the instructor's name nor their face: this
    // client never resolved the slot's instructor at all. Paired with the no-instructor case below,
    // because "the name/actor is set" passes just as well on a client that always returns something.
    [Fact]
    public async Task Upcoming_SlotHasALinkedInstructor_CarriesTheirNameAndActorId()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var teacherActor = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(tenantId, "Маргарита");
        instructor.LinkActor(teacherActor);

        var client = Client.CreateLinked(tenantId, actor, "student@example.com");
        var booking = Booking.Create(tenantId, new BookingClientId(client.Id.Value), new BookingSlotId(slotId.Value), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        var sut = Build(
            new FakeBookingRepository(booking, forClientId: client.Id.Value),
            new FakeClientRepository(actor, client),
            new FakeSlotRepository(SeedFutureSlot(tenantId, slotId, instructor.Id)),
            new NullTenantRepository(),
            new FakeInstructorRepository(instructor));

        var upcoming = Assert.Single(await sut.GetUpcomingBookingsAsync(actor, CancellationToken.None));

        Assert.Equal("Маргарита", upcoming.InstructorDisplayName);
        Assert.Equal(teacherActor.Value, upcoming.InstructorActorId);
    }

    [Fact]
    public async Task Upcoming_SlotHasNoInstructor_LeavesInstructorFieldsEmpty()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();

        var client = Client.CreateLinked(tenantId, actor, "student@example.com");
        var booking = Booking.Create(tenantId, new BookingClientId(client.Id.Value), new BookingSlotId(slotId.Value), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        var sut = Build(
            new FakeBookingRepository(booking, forClientId: client.Id.Value),
            new FakeClientRepository(actor, client),
            new FakeSlotRepository(SeedFutureSlot(tenantId, slotId)),
            new NullTenantRepository(),
            new FakeInstructorRepository());

        var upcoming = Assert.Single(await sut.GetUpcomingBookingsAsync(actor, CancellationToken.None));

        Assert.Equal(string.Empty, upcoming.InstructorDisplayName);
        Assert.Null(upcoming.InstructorActorId);
    }

    [Fact]
    public async Task Upcoming_ActorWithNoLinkedClient_ReturnsEmpty()
    {
        var actor = new PlatformActorId(Guid.NewGuid());

        var sut = Build(
            new FakeBookingRepository(booking: null, forClientId: Guid.Empty),
            new FakeClientRepository(actor, linked: null),
            new FakeSlotRepository(seeded: null),
            new NullTenantRepository(),
            new FakeInstructorRepository());

        Assert.Empty(await sut.GetUpcomingBookingsAsync(actor, CancellationToken.None));
    }

    // #14076 — a class of an independent teacher is booked as the person, with no space and no client: it was on no list of theirs.
    [Fact]
    public async Task AClassWithNoSpace_IsListed_WithItsTeacherAndItsPlace()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var teacher = PractitionerProfile.Create(new PlatformActorId(Guid.NewGuid()), "Олена");
        var slot = OfTheTeacher(null, teacher.ActorId);
        var booking = Confirmed(Booking.CreateForVenuelessEvent(actor, new BookingSlotId(slot.Id.Value), bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: slot.ScheduledRange.StartUtc, nowUtc: BookedOn));

        var sut = Build(new FakeBookingRepository(null, Guid.Empty) { OfTheActor = [booking] }, new FakeClientRepository(actor, linked: null), new FakeSlotRepository(slot),
            new NullTenantRepository(), new FakeInstructorRepository(), teacher);

        var row = Assert.Single(await sut.GetUpcomingBookingsAsync(actor, CancellationToken.None));
        Assert.Equal((booking.Id.Value, Guid.Empty, string.Empty), (row.BookingId, row.TenantId, row.TenantName));
        Assert.Equal(("Олена", (Guid?)teacher.ActorId.Value, "Стрийський парк"), (row.InstructorDisplayName, row.InstructorActorId, row.StudioAddress));
        Assert.True(await sut.HasBookedAsync(actor, CancellationToken.None));
        Assert.Null(FlowOS.Web.Feed.StudentBookingRow.From(row, null).SpaceId);
        Assert.Empty(await sut.GetUpcomingBookingsAsync(new PlatformActorId(Guid.NewGuid()), CancellationToken.None));
    }

    [Fact]
    public async Task ATeachersClassInARentedHall_IsListed_AsOfThatSpace()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var hall = TenantId.New();
        var teacher = PractitionerProfile.Create(new PlatformActorId(Guid.NewGuid()), "Олена");
        var slot = OfTheTeacher(hall, teacher.ActorId);
        var booking = Confirmed(Booking.CreateForActorOnTenantSlot(
            actor, hall, new BookingSlotId(slot.Id.Value), slotOwnerIsPractitioner: true, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: slot.ScheduledRange.StartUtc, nowUtc: BookedOn));

        var sut = Build(new FakeBookingRepository(null, Guid.Empty) { OfTheActor = [booking] }, new FakeClientRepository(actor, linked: null), new FakeSlotRepository(slot),
            new NullTenantRepository(), new FakeInstructorRepository(), teacher);

        var row = Assert.Single(await sut.GetUpcomingBookingsAsync(actor, CancellationToken.None));
        Assert.Equal((hall.Value, "Олена"), (row.TenantId, row.InstructorDisplayName));
    }

    [Fact]
    public async Task ABookingOfThePersonNeverConfirmed_IsOnNoList()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var slot = OfTheTeacher(null, new PlatformActorId(Guid.NewGuid()));
        var asked = Booking.CreateForVenuelessEvent(actor, new BookingSlotId(slot.Id.Value), bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: slot.ScheduledRange.StartUtc, nowUtc: BookedOn);

        var sut = Build(new FakeBookingRepository(null, Guid.Empty) { OfTheActor = [asked] }, new FakeClientRepository(actor, linked: null), new FakeSlotRepository(slot),
            new NullTenantRepository(), new FakeInstructorRepository());

        Assert.Empty(await sut.GetUpcomingBookingsAsync(actor, CancellationToken.None));
        Assert.Empty(await sut.GetBookingHistoryAsync(actor, CancellationToken.None));
    }

    private static readonly DateTimeOffset BookedOn = new(2099, 1, 1, 9, 0, 0, TimeSpan.Zero);

    private static Booking Confirmed(Booking booking)
    {
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, BookedOn);
        return booking;
    }

    private static ScheduleSlot OfTheTeacher(TenantId? hall, PlatformActorId teacher) => ScheduleSlot.Create(
        hall, "Йога в парку", new TimeRange(BookedOn.AddDays(3), BookedOn.AddDays(3).AddHours(1)), 10, "Yoga", hall is null ? null : HallId.New(),
        location: hall is null ? "Стрийський парк" : null, ownedBy: SlotOwner.Practitioner(teacher));

    private static ScheduleSlot SeedFutureSlot(TenantId tenantId, ScheduleSlotId slotId, StudioInstructorId? instructorId = null)
    {
        var start = DateTimeOffset.UtcNow.AddDays(1);
        var slot = ScheduleSlot.Create(tenantId, "Yoga", new TimeRange(start, start.AddHours(1)), 10, "Yoga", HallId.New());
        typeof(ScheduleSlot).GetProperty(nameof(ScheduleSlot.Id))!.SetValue(slot, slotId);
        if (instructorId is { } id)
            slot.AssignInstructor(id);
        return slot;
    }

    // Returns the seeded booking ONLY when queried by the CRM client id — so a passing test proves the
    // client resolved the actor to that CRM client, not a raw actor-keyed read (which would get []).
    // #3138 — the client resolves its reads from a child scope now, so wire the fakes through a real
    // ServiceProvider and hand it the scope factory (the StudentPaymentMethodsClient test pattern).
    private static StudentBookingClient Build(
        IBookingRepository bookings, IClientRepository clients, IScheduleSlotRepository slots, ITenantRepository tenants,
        IStudioInstructorRepository instructors, params PractitionerProfile[] teachers)
    {
        var profiles = Substitute.For<IPractitionerProfileRepository>();
        profiles.GetByActorIdsAsync(default!, default).ReturnsForAnyArgs(call => [.. teachers.Where(t => call.Arg<IReadOnlyList<PlatformActorId>>().Contains(t.ActorId))]);
        var services = new ServiceCollection();
        services.AddScoped(_ => profiles);
        services.AddScoped(_ => bookings);
        services.AddScoped(_ => clients);
        services.AddScoped(_ => slots);
        services.AddScoped(_ => tenants);
        services.AddScoped(_ => instructors);
        services.AddScoped<GetClientBookingsAcrossTenantsQueryHandler>();
        var provider = services.BuildServiceProvider();
        return new StudentBookingClient(provider.GetRequiredService<IServiceScopeFactory>());
    }

    private sealed class FakeBookingRepository(Booking? booking, Guid forClientId) : IBookingRepository
    {
        public Task<IReadOnlyList<FlowOS.Modules.Booking.Application.Queries.BookingAttributionRow>> GetAttributionRowsForSlotsAsync(IReadOnlyCollection<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId> slotIds, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FlowOS.Modules.Booking.Application.Queries.BookingAttributionRow>>([]);

        public Task<IReadOnlyList<FlowOS.Modules.Booking.Application.Queries.BookingAttributionRow>> GetAttributionRowsAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId? tenant, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Booking>> GetByClientAcrossTenantsAsync(BookingClientId clientId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<Booking>>(
                booking is not null && clientId.Value == forClientId ? [booking] : []);

        public Task<Booking?> FindAsync(FlowOS.Modules.Booking.Domain.ValueObjects.BookingId id, TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Booking>> GetByClientAsync(TenantId tenantId, BookingClientId clientId, int skip, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountByClientAsync(TenantId tenantId, BookingClientId clientId, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountConfirmedByClientAsync(TenantId tenantId, BookingClientId clientId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<BookingSlotId>> GetConfirmedSlotIdsByClientAsync(TenantId tenantId, BookingClientId clientId, CancellationToken ct) => Task.FromResult<IReadOnlyList<BookingSlotId>>([]);
        public Task<bool> HasActiveBookingForSlotAsync(TenantId tenantId, BookingClientId clientId, BookingSlotId slotId, CancellationToken ct) => throw new NotSupportedException();
        // #5159 — the venue-less counterpart, unexercised in this suite.
        public Task<bool> HasActiveBookingForSlotByActorAsync(PlatformActorId actorId, BookingSlotId slotId, CancellationToken ct) => throw new NotSupportedException();
        // #7486 — the merge of two clients moves every booking of the retired one; unexercised in this suite.
        public Task<IReadOnlyList<Booking>> FindAllByClientAsync(TenantId tenantId, BookingClientId clientId, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> HasActiveBookingForSlotByClientAsync(TenantId tenantId, BookingClientId clientId, BookingSlotId slotId, CancellationToken ct) => throw new NotSupportedException();
        // #6092, DEC-137 §4 — the account-merge re-point step, unexercised in this suite.
        public IReadOnlyList<Booking> OfTheActor { get; init; } = [];
        public Task<IReadOnlyList<Booking>> FindByActorSubjectAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<Booking>>([.. OfTheActor.Where(b => b.SubjectId == actorId.Value)]);
        public Task<IReadOnlyDictionary<BookingSlotId, int>> CountConfirmedForSlotsAsync(IReadOnlyCollection<BookingSlotId> slotIds, CancellationToken ct)
            => Task.FromResult<IReadOnlyDictionary<BookingSlotId, int>>(new Dictionary<BookingSlotId, int>());
        public Task<int> CountConfirmedForSlotAsync(TenantId tenantId, BookingSlotId slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Booking>> GetBySlotAsync(TenantId tenantId, BookingSlotId slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<BookingClientId, IReadOnlyList<BookingSlotId>>> GetActiveSlotIdsByClientsAsync(TenantId tenantId, IReadOnlyCollection<BookingClientId> clientIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Booking>> GetBySlotIdsAsync(IReadOnlyCollection<BookingSlotId> slotIds, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(Booking booking, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<TResult> ExecuteUnderSlotCapacityLockAsync<TResult>(BookingSlotId slotId, Func<CancellationToken, Task<TResult>> work, CancellationToken ct) => work(ct);
    }

    private sealed class FakeClientRepository(PlatformActorId actor, Client? linked) : IClientRepository
    {
        public Task<IReadOnlyList<Client>> GetByGuardianAcrossTenantsAsync(PlatformActorId guardian, CancellationToken cancellationToken)
            => throw new NotImplementedException();

        public Task<IReadOnlyList<Client>> GetByLinkedActorAcrossTenantsAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<Client>>(linked is not null && actorId == actor ? [linked] : []);

        public Task<Client?> FindAsync(CrmClientId id, TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<Client?> FindByLinkedActorAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<Client?> FindByEmailAsync(TenantId tenantId, string email, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Client>> FindByPhoneAsync(TenantId tenantId, string normalizedPhone, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Client>> SearchAsync(TenantId tenantId, string? searchTerm, int skip, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Client>> GetByIdsAsync(TenantId tenantId, IReadOnlyCollection<CrmClientId> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Client>> GetJoinedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountAsync(TenantId tenantId, string? searchTerm, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(Client client, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeSlotRepository(ScheduleSlot? seeded) : IScheduleSlotRepository
    {
        public Task<ScheduleSlot?> FindAsync(ScheduleSlotId id, TenantId tenantId, CancellationToken ct)
            => Task.FromResult(seeded is not null && seeded.Id == id ? seeded : null);

        public Task<bool> ExistsForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetFutureForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, DateTimeOffset fromUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<InstructorLedSummary>> GetFutureLedSummaryAsync(TenantId tenantId, DateTimeOffset fromUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountFutureForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, DateTimeOffset fromUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<ScheduleSlot?> FindByIdAsync(ScheduleSlotId id, CancellationToken ct) => Task.FromResult(seeded is not null && seeded.Id == id ? seeded : null);
        public Task<IReadOnlyList<ScheduleSlot>> GetByTenantAsync(TenantId tenantId, int skip, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetByIdsAsync(TenantId tenantId, IReadOnlyCollection<ScheduleSlotId> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountByTenantAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByDateRangeAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByTenantIdsAndDateRangeAsync(IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetPublishedForFeedByTenantIdsAsync(IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlySet<TenantId>> ListTenantIdsWithBookingOpenSlotAsync(IReadOnlyCollection<TenantId> candidateTenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByInstructorIdsAsync(IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetOwnedOrLedInWindowAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetByInstructorIdsAndDateRangeAsync(IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetAllBookingOpenByDateRangeAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetActiveByTenantAndDateRangeAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountOnlineByOwnerAsync(SlotOwner owner, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct, ScheduleSlotId? excludeSlotId = null) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> ListHostingRequestDraftsAsync(PlatformActorId ownerActorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetOverlappingAsync(TenantId tenantId, DateTimeOffset startUtc, DateTimeOffset endUtc, HallId? hallId, StudioInstructorId? instructorId, ScheduleSlotId? excludeSlotId, CancellationToken ct) => throw new NotSupportedException();
        public Task RemoveAsync(ScheduleSlot slot, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(ScheduleSlot slot, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeInstructorRepository(params StudioInstructor[] instructors) : IStudioInstructorRepository
    {
        public Task<IReadOnlyList<StudioInstructor>> GetByIdsAsync(IReadOnlyList<StudioInstructorId> ids, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudioInstructor>>([.. instructors.Where(i => ids.Contains(i.Id))]);

        public Task<StudioInstructor?> FindAsync(StudioInstructorId id, TenantId tenantId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructor>> GetByTenantAsync(TenantId tenantId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructor>> GetByLinkedActorIdsAsync(IReadOnlyList<PlatformActorId> actorIds, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task AddAsync(StudioInstructor instructor, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task RemoveAsync(StudioInstructor instructor, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class NullTenantRepository : ITenantRepository
    {
        public Task<Tenant?> FindAsync(TenantId id, CancellationToken ct) => Task.FromResult<Tenant?>(null);
        public Task<Tenant?> FindBySlugAsync(string slug, CancellationToken ct) => throw new NotSupportedException();
        public Task<(IReadOnlyList<Tenant> Items, int TotalCount)> ListActiveAsync(int skip, int take, CancellationToken ct, string? addressLocality = null) => throw new NotSupportedException();
        public Task<IReadOnlyList<Tenant>> ListActiveWithCoordinatesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(Tenant tenant, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }
}
