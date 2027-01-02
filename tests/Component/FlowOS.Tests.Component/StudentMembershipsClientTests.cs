// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Memberships;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// D52-X44 (#11629) — the student reads their own memberships, across every space they belong to, through the CRM clients linked to their account. The client is the real one over the real handler; only the stores are doubles.
public sealed class StudentMembershipsClientTests
{
    private static readonly PlatformActorId Person = PlatformActorId.New();
    private static readonly DateTimeOffset LongAgo = new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly IClientRepository _clients = Substitute.For<IClientRepository>();
    private readonly IMembershipRepository _memberships = Substitute.For<IMembershipRepository>();
    private readonly ITenantRepository _tenants = Substitute.For<ITenantRepository>();
    private readonly List<IReadOnlyCollection<MembershipClientId>> _asked = [];

    private readonly ITeacherMembershipRepository _teacherMemberships = Substitute.For<ITeacherMembershipRepository>();
    private readonly IPractitionerClient _practitioners = Substitute.For<IPractitionerClient>();
    private IReadOnlyList<TeacherMembership> _fromTeachers = [];
    private readonly IMembershipPurchaseRepository _purchases = Substitute.For<IMembershipPurchaseRepository>();
    private readonly IActOccurrenceRepository _occurrences = Substitute.For<IActOccurrenceRepository>();
    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();
    private readonly ISlotOriginReader _origins = Substitute.For<ISlotOriginReader>();
    private readonly IBookingRepository _bookings = Substitute.For<IBookingRepository>();

    private bool _shared = true;

    private StudentMembershipsClient Sut()
    {
        _memberships.GetByClientsAcrossTenantsAsync(Arg.Any<IReadOnlyCollection<MembershipClientId>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                _asked.Add(call.Arg<IReadOnlyCollection<MembershipClientId>>());
                return Task.FromResult<IReadOnlyList<Membership>>(_held);
            });

        _teacherMemberships.GetHeldByAsync(Person, Arg.Any<CancellationToken>()).Returns(Task.FromResult(_fromTeachers));

        var services = new ServiceCollection()
            .AddSingleton(_teacherMemberships)
            .AddSingleton(_practitioners)
            .AddScoped<GetTeacherMembershipsHeldQueryHandler>()
            .AddSingleton(_clients)
            .AddSingleton(_tenants)
            .AddSingleton(_memberships)
            .AddSingleton(new StudioTime(new ConfigurationBuilder().Build()))
            .AddScoped<GetMembershipsOfClientsQueryHandler>()
            .AddSingleton(_purchases)
            .AddSingleton(_occurrences)
            .AddSingleton(_slots)
            .AddSingleton(_origins)
            .AddSingleton(_bookings)
            .AddSingleton(TimeProvider.System)
            .AddScoped<GetVisitSlotsQueryHandler>()
            .AddScoped<GetSlotsByIdsQueryHandler>()
            .AddScoped<CreateClientHandler>()
            .AddScoped<AddMembershipChildHandler>()
            .AddScoped<RemoveMembershipMemberHandler>()
            .AddSingleton<IReleaseFlagGate>(_shared ? new OnlyReleaseFlagGate(ReleaseFlags.MembershipsShared) : new OffReleaseFlagGate());
        return new StudentMembershipsClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }

    private List<Membership> _held = [];

    private Client LinkedClient(TenantId tenant, string spaceName)
    {
        var client = Client.CreateLinked(tenant, Person, "olena@example.com");
        _clients.GetByLinkedActorAcrossTenantsAsync(Person, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Client>>(_linked.Append(client).ToList()));
        _linked.Add(client);
        _tenants.FindAsync(tenant, Arg.Any<CancellationToken>()).Returns(Tenant.Create(tenant, spaceName, $"slug-{Guid.NewGuid():N}"));
        return client;
    }

    private readonly List<Client> _linked = [];

    private static Membership Held(TenantId tenant, Client client, string plan, DateTimeOffset validUntil) =>
        Membership.Create(tenant, new MembershipClientId(client.Id.Value), plan, 8, LongAgo, validUntil);

    private static ScheduleSlot Slot(TenantId tenant, int day)
    {
        var start = new DateTimeOffset(2099, 2, day, 10, 0, 0, TimeSpan.Zero);
        return ScheduleSlot.Create(tenant, "Практика", new TimeRange(start, start.AddHours(1)), 8, "yoga", HallId.New());
    }

    private Booking Booked(TenantId tenant, Client client, ScheduleSlot slot, Guid? membership)
    {
        var booking = Booking.Create(tenant, new FlowOS.Modules.Booking.Domain.ValueObjects.ClientId(client.Id.Value), new FlowOS.Modules.Booking.Domain.ValueObjects.SlotId(slot.Id.Value),
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slot.TimeRange!.Value.StartUtc, LongAgo, membershipId: membership);
        _bookings.FindAsync(booking.Id, tenant, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Booking?>(booking));
        return booking;
    }

    // #13219 — «after this one» leaves out this class and the earlier ones still ahead on the same membership.
    [Theory]
    [InlineData(false, 7)]
    [InlineData(true, 6)]
    public async Task ABookedClass_LeavesOneFewer_AndAnEarlierBookedOneOneMore(bool earlierBooked, int left)
    {
        var tenant = TenantId.New();
        var client = LinkedClient(tenant, "Йога-простір");
        var membership = Held(tenant, client, "Абонемент", new DateTimeOffset(2099, 6, 1, 0, 0, 0, TimeSpan.Zero));
        _held = [membership];
        var earlier = Slot(tenant, 1);
        var mine = Slot(tenant, 2);
        var booking = Booked(tenant, client, mine, membership.Id.Value);
        IReadOnlyList<Booking> onIt = earlierBooked ? [booking, Booked(tenant, client, earlier, membership.Id.Value)] : [booking];
        _bookings.GetByMembershipAsync(tenant, membership.Id.Value, Arg.Any<CancellationToken>()).Returns(Task.FromResult(onIt));
        _bookings.FindByActorSubjectAsync(Person, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Booking>>([]));
        _origins.GetOriginsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<Guid, SlotOrigin>>(new Dictionary<Guid, SlotOrigin> { [earlier.Id.Value] = new(SlotOwnerKind.Studio, tenant.Value, ClassFormat.InPerson) }));
        _slots.GetByIdsAsync(tenant, Arg.Any<IReadOnlyCollection<ScheduleSlotId>>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<ScheduleSlot>>([earlier]));

        var view = await Sut().GetBookedAsync(Person, booking.Id.Value, tenant.Value, mine.TimeRange!.Value.StartUtc, CancellationToken.None);

        Assert.Equal(left, view!.LeftAfter);
        Assert.Equal(8, view.Total);
    }

    // #14110 — a shared membership holds several bookings on one class: each is a visit, here and on an earlier class.
    [Fact]
    public async Task ABookedClassOfAFamily_CountsEveryBookingOnItAndOnTheEarlierOnes()
    {
        var tenant = TenantId.New();
        var client = LinkedClient(tenant, "Йога-простір");
        var membership = Held(tenant, client, "Абонемент", new DateTimeOffset(2099, 6, 1, 0, 0, 0, TimeSpan.Zero));
        _held = [membership];
        var earlier = Slot(tenant, 1);
        var mine = Slot(tenant, 2);
        var booking = Booked(tenant, client, mine, membership.Id.Value);
        IReadOnlyList<Booking> onIt =
        [
            booking, Booked(tenant, client, mine, membership.Id.Value),
            Booked(tenant, client, earlier, membership.Id.Value), Booked(tenant, client, earlier, membership.Id.Value),
        ];
        _bookings.GetByMembershipAsync(tenant, membership.Id.Value, Arg.Any<CancellationToken>()).Returns(Task.FromResult(onIt));
        _bookings.FindByActorSubjectAsync(Person, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Booking>>([]));
        _origins.GetOriginsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<Guid, SlotOrigin>>(new Dictionary<Guid, SlotOrigin> { [earlier.Id.Value] = new(SlotOwnerKind.Studio, tenant.Value, ClassFormat.InPerson) }));
        _slots.GetByIdsAsync(tenant, Arg.Any<IReadOnlyCollection<ScheduleSlotId>>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<ScheduleSlot>>([earlier]));

        var view = await Sut().GetBookedAsync(Person, booking.Id.Value, tenant.Value, mine.TimeRange!.Value.StartUtc, CancellationToken.None);

        Assert.Equal(4, view!.LeftAfter);
    }

    [Fact]
    public async Task ABookingOnNoMembershipOfMine_SaysNothing()
    {
        var tenant = TenantId.New();
        var client = LinkedClient(tenant, "Йога-простір");
        _held = [Held(tenant, client, "Абонемент", new DateTimeOffset(2099, 6, 1, 0, 0, 0, TimeSpan.Zero))];
        var slot = Slot(tenant, 2);
        _bookings.FindByActorSubjectAsync(Person, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Booking>>([]));

        foreach (var onWhat in new Guid?[] { null, Guid.NewGuid() })
        {
            var booking = Booked(tenant, client, slot, onWhat);
            Assert.Null(await Sut().GetBookedAsync(Person, booking.Id.Value, tenant.Value, slot.TimeRange!.Value.StartUtc, CancellationToken.None));
        }
    }

    [Fact]
    public async Task TheMembershipsOfEverySpace_AreRead_ByTheNameOfTheSpace_TheOneThatCanBeUsedFirst()
    {
        var yoga = TenantId.New();
        var dance = TenantId.New();
        var inYoga = LinkedClient(yoga, "Йога-простір");
        var inDance = LinkedClient(dance, "Танцювальна студія");
        _held =
        [
            Held(yoga, inYoga, "Старий абонемент", LongAgo.AddDays(30)),
            Held(dance, inDance, "Пізніший", new DateTimeOffset(2099, 6, 1, 0, 0, 0, TimeSpan.Zero)),
            Held(yoga, inYoga, "Раніший", new DateTimeOffset(2099, 3, 1, 0, 0, 0, TimeSpan.Zero)),
        ];

        var rows = await Sut().GetMineAsync(Person, CancellationToken.None);

        Assert.Equal(["Раніший", "Пізніший", "Старий абонемент"], rows.Select(r => r.PlanName));
        Assert.Equal(["Йога-простір", "Танцювальна студія", "Йога-простір"], rows.Select(r => r.SpaceName));
        Assert.Equal([true, true, false], rows.Select(r => r.IsCurrent));
        Assert.Equal([yoga.Value, dance.Value, yoga.Value], rows.Select(r => r.TenantId));
    }

    // #12916 — a teacher's membership (sold or an activated gift) has no space client: it is read by the person, and the teacher's name stands for the space.
    [Fact]
    public async Task ATeachersMembership_IsListedByTheTeachersName_WithoutASpaceClient()
    {
        var teacher = PlatformActorId.New();
        var sold = new DateTimeOffset(2099, 1, 1, 9, 0, 0, TimeSpan.Zero);
        var plan = TeacherMembershipPlan.Create(teacher, "Пакет учителя", 4, false, 30, 80000, sold);
        _fromTeachers = [plan.Sell(Person, new DateOnly(2099, 1, 1), sold)];
        _clients.GetByLinkedActorAcrossTenantsAsync(Person, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Client>>([]));
        _practitioners.GetOwnProfileAsync(teacher, Arg.Any<CancellationToken>()).Returns(Task.FromResult<PractitionerProfileDto?>(null));

        var row = Assert.Single(await Sut().GetMineAsync(Person, CancellationToken.None));

        Assert.Equal("Пакет учителя", row.PlanName);
        Assert.Equal(4, row.RemainingVisits);
        Assert.Equal(4, row.TotalVisits);
        Assert.Equal(Guid.Empty, row.TenantId);
        Assert.Equal(string.Empty, row.SpaceSlug);
        Assert.False(row.IsFinished);
    }

    // A membership stores what is left, not what it was issued with: «5 з 8» is what is left plus what was drawn.
    [Fact]
    public async Task TheTotal_IsWhatIsLeftPlusWhatWasDrawn_AndASpentOneIsFinished()
    {
        var yoga = TenantId.New();
        var inYoga = LinkedClient(yoga, "Йога-простір");
        var partly = Held(yoga, inYoga, "Частково", new DateTimeOffset(2099, 3, 1, 0, 0, 0, TimeSpan.Zero));
        var spent = Held(yoga, inYoga, "Витрачений", new DateTimeOffset(2099, 4, 1, 0, 0, 0, TimeSpan.Zero));
        var day = new DateOnly(2026, 11, 28);
        for (var i = 0; i < 3; i++)
            Assert.True(partly.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), day, new DateTimeOffset(2026, 11, 28, 9, 0, 0, TimeSpan.Zero)));
        for (var i = 0; i < 8; i++)
            Assert.True(spent.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), day, new DateTimeOffset(2026, 11, 28, 9, 0, 0, TimeSpan.Zero)));
        _held = [spent, partly];

        var rows = await Sut().GetMineAsync(Person, CancellationToken.None);

        Assert.Equal(["Частково", "Витрачений"], rows.Select(r => r.PlanName));
        Assert.Equal([(5, 8, false), (0, 8, true)], rows.Select(r => (r.RemainingVisits, r.TotalVisits, r.IsFinished)));
    }

    [Fact]
    public async Task OnlyTheIdsOfThePersonsOwnClients_AreEverAskedFor()
    {
        var yoga = TenantId.New();
        var dance = TenantId.New();
        var inYoga = LinkedClient(yoga, "Йога-простір");
        var inDance = LinkedClient(dance, "Танцювальна студія");

        await Sut().GetMineAsync(Person, CancellationToken.None);

        var asked = Assert.Single(_asked);
        Assert.Equal(new[] { inYoga.Id.Value, inDance.Id.Value }.Order(), asked.Select(c => c.Value).Order());
    }

    // #13852 — the card of a child is tied to the person who added it, and stays tied when the child leaves the membership.
    [Fact]
    public async Task AChild_IsAddedAsThePersonsChild()
    {
        var space = TenantId.New();
        var mine = LinkedClient(space, "Лотос");
        var family = Family(space, mine);
        Client? added = null;
        await _clients.AddAsync(Arg.Do<Client>(c => added = c), Arg.Any<CancellationToken>());

        await Sut().AddChildAsync(Person, family.Id.Value, "Марко", CancellationToken.None);

        Assert.Equal(Person, added!.GuardianActorId);
    }

    [Fact]
    public async Task AChildTakenOffTheMembership_StaysThePersonsChild_AndAnAdultDoesNot()
    {
        var space = TenantId.New();
        var mine = LinkedClient(space, "Лотос");
        var family = Family(space, mine);
        var child = Client.Create(space, "Марко", string.Empty, gdprConsentGiven: true, lastNameOptional: true);
        var adult = Client.Create(space, "Ірина", string.Empty, gdprConsentGiven: true, lastNameOptional: true);
        family.AddMember(new MembershipClientId(child.Id.Value), isChild: true, LongAgo);
        family.AddMember(new MembershipClientId(adult.Id.Value), isChild: false, LongAgo);
        _clients.FindAsync(child.Id, space, Arg.Any<CancellationToken>()).Returns(child);
        _clients.FindAsync(adult.Id, space, Arg.Any<CancellationToken>()).Returns(adult);

        await Sut().RemoveMemberAsync(Person, family.Id.Value, child.Id.Value, CancellationToken.None);
        await Sut().RemoveMemberAsync(Person, family.Id.Value, adult.Id.Value, CancellationToken.None);

        Assert.Equal(Person, child.GuardianActorId);
        Assert.Null(adult.GuardianActorId);
        await _clients.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // #13905 — the flag is the server's to read: the app has no configuration of its own, so it is told, and an address called without the screen is refused too.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InvitingIsTold_AndRefusedWhileItIsNotReleased(bool released)
    {
        _shared = released;
        var space = TenantId.New();
        var family = Family(space, LinkedClient(space, "Лотос"));

        var detail = await Sut().GetDetailAsync(Person, family.Id.Value, CancellationToken.None);

        Assert.Equal(released, detail.Shared!.TakesInvites);
        if (released)
            return;

        foreach (var act in new Func<Task>[]
        {
            () => Sut().CreateInviteAsync(Person, family.Id.Value, CancellationToken.None),
            () => Sut().AddChildAsync(Person, family.Id.Value, "Марко", CancellationToken.None),
        })
            Assert.Equal("membership.not_shared", (await Assert.ThrowsAsync<InvalidOperationException>(act)).Message);
        Assert.Single(family.Members.Select(m => m.ClientId).Append(family.ClientId));
    }

    private Membership Family(TenantId tenant, Client owner)
    {
        var family = Membership.Create(tenant, new MembershipClientId(owner.Id.Value), "Сімейний", 8, LongAgo, new DateTimeOffset(2099, 3, 1, 0, 0, 0, TimeSpan.Zero), seats: 4, allowsChildren: true);
        _memberships.FindAsync(family.Id, tenant, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Membership?>(family));
        return family;
    }

    [Fact]
    public async Task APersonWithNoClientRecord_HasNoMemberships_AndTheStoreIsNotAsked()
    {
        _clients.GetByLinkedActorAcrossTenantsAsync(Person, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Client>>([]));

        var rows = await Sut().GetMineAsync(Person, CancellationToken.None);

        Assert.Empty(rows);
        Assert.Empty(_asked);
    }
    [Fact]
    public async Task TheDetail_OfAnotherPersonsMembership_IsEmpty()
    {
        var space = TenantId.New();
        var mine = LinkedClient(space, "Йога-простір");
        var theirs = Membership.Create(space, new MembershipClientId(Guid.NewGuid()), "Чужий", 8, LongAgo, LongAgo.AddDays(30));
        _memberships.FindAsync(theirs.Id, space, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Membership?>(theirs));
        _purchases.FindSalePriceKopecksAsync(space, theirs.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<long?>(240000));

        var detail = await Sut().GetDetailAsync(Person, theirs.Id.Value, CancellationToken.None);

        Assert.NotEqual(mine.Id.Value, theirs.ClientId.Value);
        Assert.Empty(detail.Visits);
        Assert.Null(detail.Purchase);
    }

    [Theory]
    [InlineData(240000L, true)]
    [InlineData(null, false)]
    public async Task TheDetail_OfOnesOwnMembership_CarriesThePriceOnlyWhenOneIsRecorded(long? price, bool shown)
    {
        var space = TenantId.New();
        var client = LinkedClient(space, "Йога-простір");
        var membership = Held(space, client, "Мій", LongAgo.AddDays(30));
        _memberships.FindAsync(membership.Id, space, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Membership?>(membership));
        _purchases.FindSalePriceKopecksAsync(space, membership.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult(price));

        var detail = await Sut().GetDetailAsync(Person, membership.Id.Value, CancellationToken.None);

        Assert.Equal(shown, detail.Purchase is not null);
    }


    // DEC-451 — the owner reads how many visits each adult drew and never when or to what; a member reads only their own.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASharedMembership_HandsNobodyAnotherAdultsClasses(bool asOwner)
    {
        var tenant = TenantId.New();
        var mine = LinkedClient(tenant, "Йога-простір");
        var other = Client.CreateLinked(tenant, PlatformActorId.New(), "iryna@example.com");
        _clients.FindAsync(Arg.Any<FlowOS.Modules.CRM.Domain.ValueObjects.ClientId>(), tenant, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Client?>(other));
        var me = new MembershipClientId(mine.Id.Value);
        var them = new MembershipClientId(other.Id.Value);
        var membership = Membership.Create(tenant, asOwner ? me : them, "Family", 8, LongAgo, new DateTimeOffset(2099, 6, 1, 0, 0, 0, TimeSpan.Zero), seats: 2);
        membership.AddMember(asOwner ? them : me, isChild: false, LongAgo);
        var theirs = Guid.NewGuid();
        membership.TryConsumeVisit(theirs, Guid.NewGuid(), new DateOnly(2026, 1, 5), LongAgo, them);
        _memberships.FindAsync(membership.Id, tenant, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Membership?>(membership));
        _teacherMemberships.GetHeldByAsync(Person, Arg.Any<CancellationToken>()).Returns(Task.FromResult(_fromTeachers));

        var detail = await Sut().GetDetailAsync(Person, membership.Id.Value, CancellationToken.None);

        Assert.Empty(detail.Visits);
        await _occurrences.DidNotReceiveWithAnyArgs().FindSlotsOfPartsAsync(default!, default);
        Assert.Equal(asOwner, detail.Shared!.IsOwner);
        if (asOwner)
        {
            var adult = detail.Shared.Members.Single(m => !m.IsOwner);
            Assert.Equal(1, adult.Visits);
            Assert.Null(adult.Last);
        }
        else
        {
            Assert.Empty(detail.Shared.Members);
        }
    }
}
