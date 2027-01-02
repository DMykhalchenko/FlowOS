// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Component;

// #13667 / DEC-451 — the class sheet's family door: the real client over the real handlers, the stores as doubles.
public sealed class FamilyBookingClientTests
{
    private static readonly DateTimeOffset Start = new(2031, 3, 10, 9, 0, 0, TimeSpan.Zero);

    private sealed class DayBefore : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Start.AddDays(-1);
    }

    private readonly TenantId _space = TenantId.New();
    private readonly PlatformActorId _actor = new(Guid.NewGuid());
    private readonly IBookingRepository _bookings = Substitute.For<IBookingRepository>();
    private readonly IClientRepository _clients = Substitute.For<IClientRepository>();
    private readonly IMembershipRepository _memberships = Substitute.For<IMembershipRepository>();
    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();
    private readonly List<BookingAggregate> _added = [];
    private readonly Client _owner;
    private readonly Client _child;
    private readonly Guid _slotId;

    public FamilyBookingClientTests()
    {
        _owner = Client.Create(_space, "Олена", "Коваль", gdprConsentGiven: true);
        _child = Client.Create(_space, "Марко", "Коваль", gdprConsentGiven: true);
        var slot = ScheduleSlot.CreateHistoricalFixture(_space, "Вечірня віньяса", new TimeRange(Start, Start.AddHours(1)), 10, "Hatha", null);
        slot.OpenBooking(nowUtc: Start.AddDays(-5));
        _slotId = slot.Id.Value;
        _slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(slot);
        _slots.FindAsync(slot.Id, _space, Arg.Any<CancellationToken>()).Returns(slot);
        _clients.FindByLinkedActorAsync(_space, _actor, Arg.Any<CancellationToken>()).Returns(_owner);
        _clients.FindAsync(_child.Id, _space, Arg.Any<CancellationToken>()).Returns(_child);
        _bookings.GetByClientAsync(_space, Arg.Any<FlowOS.Modules.Booking.Domain.ValueObjects.ClientId>(), 0, 200, Arg.Any<CancellationToken>()).Returns([]);
        _bookings.GetByMembershipAsync(_space, Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([]);
        _bookings.ExecuteUnderSlotCapacityLockAsync(Arg.Any<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId>(), Arg.Any<Func<CancellationToken, Task<BookingDto>>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<Func<CancellationToken, Task<BookingDto>>>()(CancellationToken.None));
        _bookings.When(b => b.AddAsync(Arg.Any<BookingAggregate>(), Arg.Any<CancellationToken>())).Do(call => _added.Add(call.Arg<BookingAggregate>()));
    }

    private Membership Owned(bool withChild = true)
    {
        var membership = Membership.Create(_space, new MembershipClientId(_owner.Id.Value), "Family", 8, Start.AddDays(-30), Start.AddDays(3650), seats: 3, allowsChildren: true);
        if (withChild)
            membership.AddMember(new MembershipClientId(_child.Id.Value), isChild: true, Start.AddDays(-20));

        _memberships.GetByClientAsync(_space, membership.ClientId, 0, 100, Arg.Any<CancellationToken>()).Returns([membership]);
        return membership;
    }

    [Fact]
    public async Task TheOwnersFeed_ReadsWhatIsBookedForTheirChild_WhileTheClassIsNotOver()
    {
        var membership = Owned();
        await Sut().BookAsync(_slotId, _actor, [_child.Id.Value], CancellationToken.None);
        var booked = Assert.Single(_added);
        _clients.GetByLinkedActorAcrossTenantsAsync(_actor, Arg.Any<CancellationToken>()).Returns([_owner]);
        _bookings.GetByMembershipAsync(_space, membership.Id.Value, Arg.Any<CancellationToken>()).Returns([booked]);

        var rows = await Feed().GetChildBookingsAsync(_actor, CancellationToken.None);

        var row = Assert.Single(rows);
        Assert.Equal((booked.Id.Value, "Марко", _slotId), (row.Booking.BookingId, row.ChildName, row.Booking.SlotId));
        Assert.Empty(await Feed(flag: false).GetChildBookingsAsync(_actor, CancellationToken.None));
        Assert.Empty(await Feed(new TimeSpan(5, 0, 0, 0)).GetChildBookingsAsync(_actor, CancellationToken.None));
    }

    private StudentBookingClient Feed(bool flag = true) => new(Services(flag, new DayBefore()));

    private StudentBookingClient Feed(TimeSpan later) => new(Services(true, new Later(later)));

    private sealed class Later(TimeSpan by) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Start + by;
    }

    private FamilyBookingClient Sut(bool flag = true) => new(Services(flag, new DayBefore()));

    private IServiceScopeFactory Services(bool flag, TimeProvider clock) => new ServiceCollection()
        .AddSingleton<IReleaseFlagGate>(flag ? new OnlyReleaseFlagGate(ReleaseFlags.MembershipsShared) : new OffReleaseFlagGate())
        .AddSingleton(_bookings)
        .AddSingleton(_clients)
        .AddSingleton(_memberships)
        .AddSingleton(_slots)
        .AddSingleton(Substitute.For<IStudioInstructorRepository>())
        .AddSingleton(Substitute.For<FlowOS.Modules.Scheduling.Application.Queries.IHallRepository>())
        .AddSingleton<ISlotFormatLookup>(FixedSlotFormat.Group)
        .AddSingleton(new StudioTime(new ConfigurationBuilder().Build(), new DayBefore()))
        .AddSingleton(clock)
        .AddSingleton(Substitute.For<ITenantRepository>())
        .AddScoped<GetEventDetailHandler>()
        .AddScoped<CreateBookingHandler>()
        .AddScoped<GetUsableMembershipsQueryHandler>()
        .AddScoped<GetUsableMembershipQueryHandler>()
        .AddScoped<UsableMembershipLookup>()
        .BuildServiceProvider()
        .GetRequiredService<IServiceScopeFactory>();

    [Fact]
    public async Task TheOwner_SeesTheirChild_AndWhatIsLeft()
    {
        Owned();

        var family = await Sut().GetAsync(_slotId, _actor, CancellationToken.None);

        Assert.NotNull(family);
        var child = Assert.Single(family.Children);
        Assert.Equal((_child.Id.Value, "Марко", (Guid?)null), (child.ClientId, child.Name, child.BookingId));
        Assert.Equal((8, 8), (family.Visits, family.Total));
    }

    // #14110 — the visits of this class are the membership's own standing bookings on it: another adult member's counts,
    // a child's booking paid otherwise is not among them.
    [Fact]
    public async Task TheVisitsOfThisClass_AreTheMembershipsOwnBookingsOnIt()
    {
        var membership = Owned();
        await Sut().BookAsync(_slotId, _actor, [_child.Id.Value], CancellationToken.None);
        var onTheClass = Assert.Single(_added);
        _bookings.GetByMembershipAsync(_space, membership.Id.Value, Arg.Any<CancellationToken>()).Returns([onTheClass]);

        var family = await Sut().GetAsync(_slotId, _actor, CancellationToken.None);

        Assert.Equal((1, 8), (family!.Here, family.Visits));
    }

    // #14075 — only a child's own booking of the class is cancelled for them; any other id is refused before the booking is read.
    [Fact]
    public async Task ABookingThatIsNotAChilds_IsNotCancelled()
    {
        Owned();

        Assert.Equal(CancelOutcome.Failed, await Sut().CancelAsync(_slotId, _actor, Guid.NewGuid(), CancellationToken.None));
        Assert.Equal(CancelOutcome.Failed, await Sut(flag: false).CancelAsync(_slotId, _actor, Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task ThereIsNothingToOffer_WithTheFlagOff_WithoutAChild_OrToSomeoneElse()
    {
        Owned();
        Assert.Null(await Sut(flag: false).GetAsync(_slotId, _actor, CancellationToken.None));
        Assert.Null(await Sut().GetAsync(_slotId, new PlatformActorId(Guid.NewGuid()), CancellationToken.None));

        Owned(withChild: false);
        Assert.Null(await Sut().GetAsync(_slotId, _actor, CancellationToken.None));
    }

    [Fact]
    public async Task Booking_DrawsOnTheSharedMembership_AndIgnoresAnIdThatIsNotTheirChild()
    {
        var membership = Owned();

        var booked = await Sut().BookAsync(_slotId, _actor, [_child.Id.Value, Guid.NewGuid()], CancellationToken.None);

        Assert.Equal(1, booked);
        var booking = Assert.Single(_added);
        Assert.Equal((_child.Id.Value, (Guid?)membership.Id.Value), (booking.ClientId.Value, booking.MembershipId));
    }
}
