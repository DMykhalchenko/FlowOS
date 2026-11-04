// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Payments;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

public sealed class DebtClassEndsTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Start = new(2099, 1, 2, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ABookingsDebt_GetsTheEndOfItsClass_AndAnythingElseGetsNone()
    {
        var slot = ScheduleSlot.Create(Studio, "Hatha", new TimeRange(Start, Start.AddHours(1)), 10, "Hatha", HallId.New());
        var booking = Guid.NewGuid();
        var withoutSlot = Guid.NewGuid();

        var lookup = Substitute.For<IBookingSlotLookup>();
        lookup.GetSlotIdsAsync(Arg.Any<IReadOnlyCollection<BookingId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<BookingId, Guid>>(new Dictionary<BookingId, Guid> { [new BookingId(booking)] = slot.Id.Value }));
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.GetByIdsAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyCollection<ScheduleSlotId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ScheduleSlot>>([slot]));
        var services = new ServiceCollection()
            .AddSingleton(lookup)
            .AddSingleton(new GetSlotsByIdsQueryHandler(slots))
            .BuildServiceProvider();

        var ends = await DebtClassEnds.ResolveAsync(
            services, Studio,
            [BookingPaymentOrderId.For(booking), BookingPaymentOrderId.For(withoutSlot), $"shop-order-{Guid.NewGuid()}"], CancellationToken.None);

        Assert.Equal(Start.AddHours(1), ends[BookingPaymentOrderId.For(booking)]);
        Assert.Single(ends);
    }

    [Fact]
    public async Task WithNoBookingAmongTheDebts_NothingIsLookedUp()
    {
        var services = new ServiceCollection().BuildServiceProvider();

        var ends = await DebtClassEnds.ResolveAsync(services, Studio, [$"shop-order-{Guid.NewGuid()}"], CancellationToken.None);

        Assert.Empty(ends);
    }
}
