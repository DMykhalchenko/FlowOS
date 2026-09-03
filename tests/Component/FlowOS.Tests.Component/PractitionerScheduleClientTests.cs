// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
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
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow.Date.AddDays(1).AddHours(12);

    [Fact]
    public async Task GetCalendarAsync_FillsBookedCount_FromBookingRepository()
    {
        var slot = ScheduleSlot.Create(Tenant, "Morning Flow", new TimeRange(Now.AddHours(1), Now.AddHours(2)), capacity: 10, "Hatha", hallId: null);

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.GetBookingOpenByTenantIdsAndDateRangeAsync(Arg.Any<IReadOnlyList<TenantId>>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns([slot]);

        var bookings = Substitute.For<IBookingRepository>();
        bookings.CountConfirmedForSlotsAsync(Arg.Any<IReadOnlyCollection<SlotId>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<SlotId, int> { [new SlotId(slot.Id.Value)] = 1 });

        var sut = Build(slots, bookings, out var provider);
        using var _ = provider;

        var days = await sut.GetCalendarAsync([Tenant], Now, Now.AddDays(1), CancellationToken.None);

        var resultSlot = Assert.Single(Assert.Single(days).Slots);
        Assert.Equal(1, resultSlot.BookedCount);
    }

    // The control for the early-return branch: when nothing in the window has a real capacity, the client
    // must not call Booking at all (empty slotIds list) — Substitute throws if it's invoked with anything
    // it wasn't configured for, so an unconfigured call surfaces as a test failure rather than passing by
    // accident.
    [Fact]
    public async Task GetCalendarAsync_NoBillableSlots_NeverCallsBookingRepository()
    {
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.GetBookingOpenByTenantIdsAndDateRangeAsync(Arg.Any<IReadOnlyList<TenantId>>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns([]);

        var bookings = Substitute.For<IBookingRepository>();

        var sut = Build(slots, bookings, out var provider);
        using var _ = provider;

        var days = await sut.GetCalendarAsync([Tenant], Now, Now.AddDays(1), CancellationToken.None);

        Assert.Empty(days);
        await bookings.DidNotReceiveWithAnyArgs().CountConfirmedForSlotsAsync(default!, default);
    }

    private static PractitionerScheduleClient Build(
        IScheduleSlotRepository slots, IBookingRepository bookings, out ServiceProvider provider)
    {
        var services = new ServiceCollection();
        services.AddSingleton(slots);
        services.AddSingleton(bookings);
        services.AddScoped<GetPractitionerCalendarHandler>();
        provider = services.BuildServiceProvider();
        return new PractitionerScheduleClient(provider.GetRequiredService<IServiceScopeFactory>());
    }
}
