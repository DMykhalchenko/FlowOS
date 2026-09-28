// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #5018 — GetPractitionerCalendarHandler (Scheduling.Application) never asked Booking for a confirmed
// count, so PractitionerCalendarSlotDto.BookedCount stayed 0/uncomputed and the host's own schedule
// always read as fully open no matter how many students had booked. The fix enriches at the Web layer
// (PractitionerScheduleClient), same pattern as DefaultActiveFeedStore's feed enrichment (#3191) — these
// tests exercise that enrichment directly, since SchedulePageTests fakes IPractitionerScheduleClient
// wholesale and never runs the real implementation.
public sealed class PractitionerScheduleClientTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PlatformActorId Actor = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow.Date.AddDays(1).AddHours(12);

    private static PractitionerScheduleClient Build(
        IScheduleSlotRepository slots, IBookingRepository bookings, IClientRepository clients, out ServiceProvider provider)
    {
        var services = new ServiceCollection();
        services.AddSingleton(slots);
        services.AddSingleton(bookings);
        services.AddSingleton(clients);
        services.AddScoped<GetPractitionerCalendarHandler>();
        provider = services.BuildServiceProvider();
        return new PractitionerScheduleClient(provider.GetRequiredService<IServiceScopeFactory>());
    }

    private static IClientRepository NoLinkedClients()
    {
        var clients = Substitute.For<IClientRepository>();
        clients.GetByLinkedActorAcrossTenantsAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<Client>)[]);
        return clients;
    }

    [Fact]
    public async Task GetCalendarAsync_FillsBookedCount_FromBookingRepository()
    {
        var slot = ScheduleSlot.Create(Tenant, "Morning Flow", new TimeRange(Now.AddHours(1), Now.AddHours(2)), capacity: 10, "Hatha", hallId: null);

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.GetBookingOpenByTenantIdsAndDateRangeAsync(Arg.Any<IReadOnlyList<TenantId>>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns([slot]);

        var bookings = Substitute.For<IBookingRepository>();
        bookings.GetBySlotIdsAsync(Arg.Any<IReadOnlyCollection<SlotId>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<Booking>)[]);
        bookings.CountConfirmedForSlotsAsync(Arg.Any<IReadOnlyCollection<SlotId>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<SlotId, int> { [new SlotId(slot.Id.Value)] = 1 });

        var sut = Build(slots, bookings, NoLinkedClients(), out var provider);
        using var _ = provider;

        var days = await sut.GetCalendarAsync(Actor, [Tenant], Now, Now.AddDays(1), CancellationToken.None);

        var resultSlot = Assert.Single(Assert.Single(days).Slots);
        Assert.Equal(1, resultSlot.BookedCount);
    }

    // The control for the early-return branch: when nothing in the window has a real capacity, the client
    // must not call Booking's count lookup at all — Substitute throws if it's invoked with anything it
    // wasn't configured for, so an unconfigured call surfaces as a test failure rather than passing by
    // accident. (The #6473 exclusion lookup still runs — it applies regardless of capacity.)
    [Fact]
    public async Task GetCalendarAsync_NoBillableSlots_NeverCallsBookingCountRepository()
    {
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.GetBookingOpenByTenantIdsAndDateRangeAsync(Arg.Any<IReadOnlyList<TenantId>>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns([]);

        var bookings = Substitute.For<IBookingRepository>();

        var sut = Build(slots, bookings, NoLinkedClients(), out var provider);
        using var _ = provider;

        var days = await sut.GetCalendarAsync(Actor, [Tenant], Now, Now.AddDays(1), CancellationToken.None);

        Assert.Empty(days);
        await bookings.DidNotReceiveWithAnyArgs().CountConfirmedForSlotsAsync(default!, default);
    }

    // #6473 — the regression: a dual-role account's teacher-facet «Розклад студій» must not show a
    // session where the viewer is themselves the booked PARTICIPANT (student facet), even though #2329
    // deliberately keeps colleagues' sessions visible here for coordination.
    [Fact]
    public async Task GetCalendarAsync_ExcludesSlotTheViewerIsBookedIntoAsAClient()
    {
        var slotIAttend = ScheduleSlot.Create(Tenant, "Class I Attend", new TimeRange(Now.AddHours(1), Now.AddHours(2)), capacity: 10, "Hatha", hallId: null);
        var colleagueSlot = ScheduleSlot.Create(Tenant, "Colleague Class", new TimeRange(Now.AddHours(3), Now.AddHours(4)), capacity: 10, "Hatha", hallId: null);

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.GetBookingOpenByTenantIdsAndDateRangeAsync(Arg.Any<IReadOnlyList<TenantId>>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns([slotIAttend, colleagueSlot]);

        var myClient = Client.CreateLinked(Tenant, Actor, "me@example.com");
        var myBooking = Booking.Create(
            Tenant, new ClientId(myClient.Id.Value), new SlotId(slotIAttend.Id.Value),
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: Now.AddHours(1), nowUtc: Now);

        var bookings = Substitute.For<IBookingRepository>();
        bookings.GetBySlotIdsAsync(Arg.Any<IReadOnlyCollection<SlotId>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<Booking>)[myBooking]);
        bookings.CountConfirmedForSlotsAsync(Arg.Any<IReadOnlyCollection<SlotId>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<SlotId, int>());

        var clients = Substitute.For<IClientRepository>();
        clients.GetByLinkedActorAcrossTenantsAsync(Actor, Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<Client>)[myClient]);

        var sut = Build(slots, bookings, clients, out var provider);
        using var _ = provider;

        var days = await sut.GetCalendarAsync(Actor, [Tenant], Now, Now.AddDays(1), CancellationToken.None);

        var resultSlot = Assert.Single(Assert.Single(days).Slots);
        Assert.Equal("Colleague Class", resultSlot.Title);
    }

    // The venue-less/platform-actor-subject counterpart: a hoteling booking carries the actor directly,
    // with no CRM Client at all, so the exclusion must also match on BookingSubjectKind.PlatformActor.
    [Fact]
    public async Task GetCalendarAsync_ExcludesSlotTheViewerIsBookedIntoAsAPlatformActor()
    {
        var slotIAttend = ScheduleSlot.Create(Tenant, "Class I Attend", new TimeRange(Now.AddHours(1), Now.AddHours(2)), capacity: 10, "Hatha", hallId: null);

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.GetBookingOpenByTenantIdsAndDateRangeAsync(Arg.Any<IReadOnlyList<TenantId>>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns([slotIAttend]);

        var myBooking = Booking.CreateForVenuelessEvent(
            Actor, new SlotId(slotIAttend.Id.Value),
            bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: Now.AddHours(1), nowUtc: Now);

        var bookings = Substitute.For<IBookingRepository>();
        bookings.GetBySlotIdsAsync(Arg.Any<IReadOnlyCollection<SlotId>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<Booking>)[myBooking]);

        var sut = Build(slots, bookings, NoLinkedClients(), out var provider);
        using var _ = provider;

        var days = await sut.GetCalendarAsync(Actor, [Tenant], Now, Now.AddDays(1), CancellationToken.None);

        Assert.Empty(days);
    }

    // A CANCELLED booking no longer makes the viewer a participant — the exclusion must not hide the
    // colleague's class just because the viewer once booked and then cancelled.
    [Fact]
    public async Task GetCalendarAsync_DoesNotExcludeSlot_WhenViewersBookingWasCancelled()
    {
        var slot = ScheduleSlot.Create(Tenant, "Class I Cancelled", new TimeRange(Now.AddHours(1), Now.AddHours(2)), capacity: 10, "Hatha", hallId: null);

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.GetBookingOpenByTenantIdsAndDateRangeAsync(Arg.Any<IReadOnlyList<TenantId>>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns([slot]);

        var myClient = Client.CreateLinked(Tenant, Actor, "me@example.com");
        var myBooking = Booking.Create(
            Tenant, new ClientId(myClient.Id.Value), new SlotId(slot.Id.Value),
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: Now.AddHours(1), nowUtc: Now);
        myBooking.Cancel(Now, Now.AddHours(1), TimeSpan.Zero, "client.requested");

        var bookings = Substitute.For<IBookingRepository>();
        bookings.GetBySlotIdsAsync(Arg.Any<IReadOnlyCollection<SlotId>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<Booking>)[myBooking]);
        bookings.CountConfirmedForSlotsAsync(Arg.Any<IReadOnlyCollection<SlotId>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<SlotId, int>());

        var clients = Substitute.For<IClientRepository>();
        clients.GetByLinkedActorAcrossTenantsAsync(Actor, Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<Client>)[myClient]);

        var sut = Build(slots, bookings, clients, out var provider);
        using var _ = provider;

        var days = await sut.GetCalendarAsync(Actor, [Tenant], Now, Now.AddDays(1), CancellationToken.None);

        var resultSlot = Assert.Single(Assert.Single(days).Slots);
        Assert.Equal("Class I Cancelled", resultSlot.Title);
    }
}
