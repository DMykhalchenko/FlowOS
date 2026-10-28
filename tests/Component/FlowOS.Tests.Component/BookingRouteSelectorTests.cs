// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class BookingRouteSelectorTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 2, 18, 0, 0, TimeSpan.Zero);

    private static TimeRange Range() => new(Start, Start.AddHours(1));

    [Fact]
    public void AStudiosOwnClass_RoutesToAClient_UnderTheStudiosTenant()
    {
        var studio = TenantId.New();
        var slot = ScheduleSlot.Create(studio, "Morning Yoga", Range(), 10, "Hatha", HallId.New());

        var route = BookingRouteSelector.For(slot);

        Assert.Equal(new BookingRoute(BookingRouteKind.Client, studio), route);
    }

    [Fact]
    public void APractitionersVenuelessClass_RoutesToAnActor_WithNoTenant()
    {
        var slot = ScheduleSlot.Create(
            tenantId: null, "Solo Session", Range(), 1, "Hatha", hallId: null,
            location: "Park", ownedBy: SlotOwner.Practitioner(PlatformActorId.New()));

        var route = BookingRouteSelector.For(slot);

        Assert.Equal(new BookingRoute(BookingRouteKind.Actor, null), route);
    }

    [Fact]
    public void APractitionersClassInALeasedHall_RoutesToAnActor_KeepingTheTenantOfThePlace()
    {
        var venue = TenantId.New();
        var slot = ScheduleSlot.Create(
            venue, "Morning Yoga", Range(), 10, "Hatha", HallId.New(),
            ownedBy: SlotOwner.Practitioner(PlatformActorId.New()));

        var route = BookingRouteSelector.For(slot);

        Assert.Equal(new BookingRoute(BookingRouteKind.Actor, venue), route);
    }
}
