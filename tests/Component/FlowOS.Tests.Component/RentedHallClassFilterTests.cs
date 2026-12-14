// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.DeveloperPlatform;
using NSubstitute;

namespace FlowOS.Tests.Component;

public sealed class RentedHallClassFilterTests
{
    private static readonly TenantId Hall = new(Guid.NewGuid());
    private static readonly DateTimeOffset Start = new(2030, 1, 7, 18, 0, 0, TimeSpan.Zero);

    private static Task<bool> IsHidden(SlotOwner? owner)
    {
        var slot = owner is { } o
            ? ScheduleSlot.CreateHistoricalFixture(
                Hall, "Hatha", new TimeRange(Start, Start.AddHours(1)), 10, "Hatha", HallId.New(), ownedBy: o)
            : null;
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>()).Returns(slot);

        return new RentedHallClassFilter(slots, Substitute.For<IBookingRepository>())
            .IsHiddenAsync(Hall, "{\"SlotId\":{\"Value\":\"" + Guid.NewGuid() + "\"}}", CancellationToken.None);
    }

    [Fact]
    public async Task ATeachersClassInAHall_IsHidden() =>
        Assert.True(await IsHidden(SlotOwner.Practitioner(PlatformActorId.New())));

    [Fact]
    public async Task TheStudiosOwnClass_IsSent() => Assert.False(await IsHidden(SlotOwner.Studio(Hall)));

    [Fact]
    public async Task AnUnreadableClass_IsHidden() => Assert.True(await IsHidden(null));

    [Fact]
    public async Task AnEventWithoutAClass_IsSent() => Assert.False(
        await new RentedHallClassFilter(Substitute.For<IScheduleSlotRepository>(), Substitute.For<IBookingRepository>())
            .IsHiddenAsync(Hall, "{}", CancellationToken.None));
}
