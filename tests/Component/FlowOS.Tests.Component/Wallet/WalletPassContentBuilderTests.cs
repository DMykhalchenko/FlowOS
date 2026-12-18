// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Profile;
using FlowOS.Web.Wallet;
using NSubstitute;
using Xunit;
using ClassBooking = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Component.Wallet;

// #10876 — who organises, where, when and what to bring on the pass of a booked class; never the client, the price or the payment.
public sealed class WalletPassContentBuilderTests
{
    private static readonly DateTimeOffset Now = new(2030, 1, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = new(2030, 1, 10, 8, 0, 0, TimeSpan.Zero);

    private readonly TenantId _studioId = TenantId.New();
    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly Tenant _studio;
    private readonly Hall _hall;

    public WalletPassContentBuilderTests()
    {
        _studio = Tenant.Create(_studioId, "Студія Світло", "svitlo");
        _studio.SetLogo("logo-ref");
        _studio.ChangeAddress("test", "вул. Сагайдачного, 12", "Київ", "2 поверх", new GeoCoordinates(50.46, 30.52), Now);
        _hall = Hall.Create(_studioId, "Велика зала", 12);
    }

    private ScheduleSlot Slot(TenantId? tenant, SlotOwner? owner = null, HallId? hall = null, string? location = null) =>
        ScheduleSlot.CreateHistoricalFixture(
            tenant, "Хатха-йога", new TimeRange(Start, Start.AddHours(1)), 8, "Yoga", hall,
            priceKopecks: 30_000, location: location, ownedBy: owner);

    private async Task<WalletPassContent?> BuildAsync(ScheduleSlot? slot, ClassBooking? booking = null)
    {
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>()).Returns(slot);
        var tenants = Substitute.For<ITenantRepository>();
        tenants.FindAsync(_studioId, Arg.Any<CancellationToken>()).Returns(_studio);
        var halls = Substitute.For<IHallRepository>();
        halls.FindAsync(_hall.Id, _studioId, Arg.Any<CancellationToken>()).Returns(_hall);
        var profiles = Substitute.For<IPractitionerProfileRepository>();
        profiles.FindByActorAsync(_teacher, Arg.Any<CancellationToken>()).Returns(PractitionerProfile.Create(_teacher, "Оля Коваль"));
        var avatars = Substitute.For<IPersonAvatarClient>();
        avatars.GetAsync(_teacher, Arg.Any<CancellationToken>()).Returns("face-ref");

        var builder = new WalletPassContentBuilder(slots, tenants, halls, Substitute.For<IStudioInstructorRepository>(), profiles, avatars);
        booking ??= ClassBooking.CreateForVenuelessEvent(PlatformActorId.New(), new SlotId(slot?.Id.Value ?? Guid.NewGuid()), false, true, Start, Now);
        return await builder.BuildAsync(booking, CancellationToken.None);
    }

    [Fact]
    public async Task AStudioClass_CarriesTheStudioAndItsHall()
    {
        var content = await BuildAsync(Slot(_studioId, hall: _hall.Id));

        Assert.Equal("Студія Світло", content!.OrganiserName);
        Assert.Equal("logo-ref", content.ImageRef);
        Assert.Equal("Велика зала · вул. Сагайдачного, 12, Київ · 2 поверх", content.PlaceLine);
        Assert.Equal(_studio.Coordinates, content.Coordinates);
        Assert.Equal(Start, content.StartUtc);
        Assert.False(content.IsOnline);
        Assert.False(content.IsCancelled);
    }

    [Fact]
    public async Task ATeachersClassWithoutAStudio_CarriesTheTeacherAndTheTypedPlace()
    {
        var content = await BuildAsync(Slot(null, SlotOwner.Practitioner(_teacher), location: "Парк Шевченка"));

        Assert.Equal("Оля Коваль", content!.OrganiserName);
        Assert.Equal("face-ref", content.ImageRef);
        Assert.Equal("Парк Шевченка", content.PlaceLine);
        Assert.Null(content.Coordinates);
    }

    [Fact]
    public async Task ATeachersClassInARentedHall_IsTheTeachers_AndNamesTheStudioInThePlace()
    {
        var content = await BuildAsync(Slot(_studioId, SlotOwner.Practitioner(_teacher), hall: _hall.Id));

        Assert.Equal("Оля Коваль", content!.OrganiserName);
        Assert.Equal("face-ref", content.ImageRef);
        Assert.Equal("Велика зала · Студія Світло · вул. Сагайдачного, 12, Київ · 2 поверх", content.PlaceLine);
    }

    [Fact]
    public async Task AClassWithNoVenue_HasNoPlaceAndNoGeo()
    {
        var content = await BuildAsync(Slot(null, SlotOwner.Practitioner(_teacher)));

        Assert.Null(content!.PlaceLine);
        Assert.Null(content.Coordinates);
    }

    [Fact]
    public async Task AnOnlineClass_SaysSo_AndCarriesNoPlaceOrLink()
    {
        var slot = Slot(null, SlotOwner.Practitioner(_teacher), location: "Парк Шевченка");
        slot.MoveOnline("https://meet.example/secret", Now);

        var content = await BuildAsync(slot);

        Assert.True(content!.IsOnline);
        Assert.Null(content.PlaceLine);
        Assert.DoesNotContain("meet.example", content.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AConfidentialClass_HasNoPass()
    {
        var slot = Slot(_studioId);
        slot.SetConfidentialByDefault(true);

        Assert.Null(await BuildAsync(slot));
    }

    [Fact]
    public async Task AMissingClass_HasNoPass() => Assert.Null(await BuildAsync(null));

    [Fact]
    public async Task ACancelledBooking_IsMarkedOnThePass()
    {
        var slot = Slot(_studioId);
        var booking = ClassBooking.CreateForVenuelessEvent(PlatformActorId.New(), new SlotId(slot.Id.Value), false, true, Start, Now);
        booking.Cancel(Now, Start, TimeSpan.FromHours(2), "booking.cancelled_by_student");

        Assert.True((await BuildAsync(slot, booking))!.IsCancelled);
    }

    [Fact]
    public void ThePassContent_HoldsNothingAboutTheClientOrTheMoney() => Assert.Equal(
        ["Coordinates", "EndUtc", "ImageRef", "IsCancelled", "IsOnline", "LeaderName", "OrganiserName", "PlaceLine", "StartUtc", "Title", "WhatToBring"],
        typeof(WalletPassContent).GetProperties().Select(p => p.Name).Order(StringComparer.Ordinal));
}
