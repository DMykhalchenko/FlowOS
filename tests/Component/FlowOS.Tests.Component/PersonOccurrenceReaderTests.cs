using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using NSubstitute;

namespace FlowOS.Tests.Component;

// DEC-377 / #8294, slice 2 — the data side of «Календар» and «Актуальне»: what a person is to which occurrences in a period. No view here.
public sealed class PersonOccurrenceReaderTests
{
    private static readonly DateTimeOffset From = new(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset To = From.AddDays(7);
    private readonly PlatformActorId _person = PlatformActorId.New();
    private readonly TenantId _space = TenantId.New();
    private readonly FakePersonOccurrenceRelationRepository _rows = new();
    private readonly ISpaceAuthority _spaces = Substitute.For<ISpaceAuthority>();
    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();
    private readonly IFollowedOccurrences _followed = Substitute.For<IFollowedOccurrences>();
    private readonly PersonOccurrenceReader _reader;
    private readonly List<ScheduleSlot> _spaceSlots = [];
    private readonly List<FollowedOccurrence> _followedSlots = [];

    public PersonOccurrenceReaderTests()
    {
        _spaces.GetSpacesOfAsync(_person, Arg.Any<CancellationToken>()).Returns([_space]);
        _slots.GetActiveByTenantAndDateRangeAsync(_space, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<IReadOnlyList<ScheduleSlot>>(_spaceSlots.ToList()));
        _followed.ListAsync(_person, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<IReadOnlyList<FollowedOccurrence>>(_followedSlots.ToList()));
        _reader = new PersonOccurrenceReader(_rows, _spaces, _slots, _followed);
    }

    private ScheduleSlot SlotInSpace(DateTimeOffset start, bool published = true)
    {
        var slot = ScheduleSlot.CreateHistoricalFixture(_space, "Hatha", new TimeRange(start, start.AddHours(1)), 10, "Hatha", HallId.New());
        if (published)
            slot.OpenBooking();
        _spaceSlots.Add(slot);
        return slot;
    }

    private ScheduleSlotId Related(OccurrenceRelationFlags flag, DateTimeOffset start)
    {
        var slot = ScheduleSlotId.New();
        _rows.SlotStarts[slot] = start;
        var row = PersonOccurrenceRelation.Begin(_person, slot, flag, start, DateTimeOffset.UtcNow);
        _rows.TryAddAsync(row, default).GetAwaiter().GetResult();
        return slot;
    }

    private Task<IReadOnlyList<PersonOccurrence>> Read(PersonOccurrenceRoles roles = PersonOccurrenceRoles.None) =>
        _reader.GetAsync(_person, From, To, roles, CancellationToken.None);

    [Fact]
    public async Task ThePersonalRelations_AreReadByPeriod_AndOnlyThePeriod()
    {
        var inside = Related(OccurrenceRelationFlags.Booked, From.AddDays(2));
        Related(OccurrenceRelationFlags.Booked, From.AddDays(-1));
        Related(OccurrenceRelationFlags.Booked, To);

        var found = await Read();

        Assert.Equal(inside.Value, Assert.Single(found).SlotId);
    }

    [Fact]
    public async Task ASpaceOwnersClasses_ComeFromTheSpaceEdge_AndADraftIsNobodys()
    {
        var published = SlotInSpace(From.AddDays(1));
        SlotInSpace(From.AddDays(2), published: false);

        var found = await Read();

        var row = Assert.Single(found);
        Assert.Equal((published.Id.Value, PersonOccurrenceRoles.OwnSpace), (row.SlotId, row.Roles));
    }

    [Fact]
    public async Task OneOccurrenceIsOneRow_LabelledByTheStrongestRelation()
    {
        var slot = SlotInSpace(From.AddDays(1));
        _rows.SlotStarts[slot.Id] = From.AddDays(1);
        await _rows.TryAddAsync(PersonOccurrenceRelation.Begin(_person, slot.Id, OccurrenceRelationFlags.Leads, From.AddDays(1), DateTimeOffset.UtcNow), default);

        var row = Assert.Single(await Read());

        Assert.Equal(PersonOccurrenceRoles.Teaching | PersonOccurrenceRoles.OwnSpace, row.Roles);
        Assert.Equal(PersonOccurrenceRoles.Teaching, row.Strongest);
    }

    [Fact]
    public async Task AFollowedClass_IsOutByDefault_AndIn_WhenFollowingIsChosen()
    {
        _followedSlots.Add(new FollowedOccurrence(Guid.NewGuid(), From.AddDays(3)));

        Assert.Empty(await Read());

        var row = Assert.Single(await Read(PersonOccurrenceRoles.Following));
        Assert.Equal(PersonOccurrenceRoles.Following, row.Roles);
    }

    // 22m: a followed class the person already has as their own is one row, by the own relation.
    [Fact]
    public async Task AFollowedClassThePersonAlreadyHas_IsNotMarkedFollowedToo()
    {
        var booked = Related(OccurrenceRelationFlags.Booked, From.AddDays(1));
        _followedSlots.Add(new FollowedOccurrence(booked.Value, From.AddDays(1)));

        var row = Assert.Single(await Read(PersonOccurrenceRoles.Attending | PersonOccurrenceRoles.Following));

        Assert.Equal(PersonOccurrenceRoles.Attending, row.Roles);
    }

    [Fact]
    public async Task TheRoleFilter_KeepsAnOccurrenceWhenAnyOfItsRelationsIsChosen()
    {
        var teaching = Related(OccurrenceRelationFlags.Leads, From.AddDays(1));
        var attending = Related(OccurrenceRelationFlags.Waitlisted, From.AddDays(2));
        var inSpace = SlotInSpace(From.AddDays(3));

        Assert.Equal([attending.Value], (await Read(PersonOccurrenceRoles.Attending)).Select(o => o.SlotId));
        Assert.Equal([teaching.Value, inSpace.Id.Value], (await Read(PersonOccurrenceRoles.Teaching | PersonOccurrenceRoles.OwnSpace)).Select(o => o.SlotId));
        Assert.Equal(3, (await Read()).Count);
    }

    // The edges are read only for the roles asked for.
    [Fact]
    public async Task TheSpaceAndFollowEdges_AreNotReadForARoleThatWasNotChosen()
    {
        await Read(PersonOccurrenceRoles.Attending);

        await _spaces.DidNotReceiveWithAnyArgs().GetSpacesOfAsync(default, default);
        await _followed.DidNotReceiveWithAnyArgs().ListAsync(default, default, default, default);
    }

    private ScheduleSlot Stored(ScheduleSlot slot)
    {
        _slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(slot);
        return slot;
    }

    private Task<PersonOccurrence?> ReadOne(ScheduleSlot slot) => _reader.GetOneAsync(_person, slot.Id, CancellationToken.None);

    private async Task Relate(ScheduleSlot slot, OccurrenceRelationFlags flag)
    {
        _rows.SlotStarts[slot.Id] = slot.TimeRange!.Value.StartUtc;
        await _rows.TryAddAsync(PersonOccurrenceRelation.Begin(_person, slot.Id, flag, slot.TimeRange!.Value.StartUtc, DateTimeOffset.UtcNow), default);
    }

    [Fact]
    public async Task TheDetail_ReadsTheStoredRelation_OfOneOccurrence()
    {
        var slot = Stored(SlotInSpace(From.AddDays(1)));
        _spaceSlots.Clear();
        await Relate(slot, OccurrenceRelationFlags.Booked);

        var one = await ReadOne(slot);

        Assert.Equal((PersonOccurrenceRoles.Attending, slot.TimeRange!.Value.StartUtc), (one!.Roles, one.StartUtc));
    }

    [Fact]
    public async Task TheDetail_OfASpaceOwner_IsTheSpaceRelation_AndTheEdgeIsAskedForThatSlotsSpaceOnly()
    {
        var slot = Stored(SlotInSpace(From.AddDays(1)));
        _spaces.IsOwnerOrAdminAsync(_person, _space, Arg.Any<CancellationToken>()).Returns(true);

        var one = await ReadOne(slot);

        Assert.Equal(PersonOccurrenceRoles.OwnSpace, one!.Roles);
        await _spaces.DidNotReceiveWithAnyArgs().GetSpacesOfAsync(default, default);
    }

    [Fact]
    public async Task TheDetail_OfAFollower_IsFollowing_WhenTheFollowLegsReturnTheClass()
    {
        var slot = Stored(SlotInSpace(From.AddDays(1)));
        _followedSlots.Add(new FollowedOccurrence(slot.Id.Value, slot.TimeRange!.Value.StartUtc));

        Assert.Equal(PersonOccurrenceRoles.Following, (await ReadOne(slot))!.Roles);
    }

    // A closed or private class, and a blocked follower, are both «the follow legs do not return it» — the follower has no class.
    [Fact]
    public async Task TheDetail_OfAClassTheFollowLegsDoNotReturn_IsNothing()
    {
        var slot = Stored(SlotInSpace(From.AddDays(1)));

        Assert.Null(await ReadOne(slot));
    }

    // 22m: a followed class the person already has as their own is one view, by the own relation — and the follow edge is not even read.
    [Fact]
    public async Task TheDetail_OfAnOwnClassThatIsAlsoFollowed_IsNotFollowing()
    {
        var slot = Stored(SlotInSpace(From.AddDays(1)));
        await Relate(slot, OccurrenceRelationFlags.Leads);
        _followedSlots.Add(new FollowedOccurrence(slot.Id.Value, slot.TimeRange!.Value.StartUtc));

        Assert.Equal(PersonOccurrenceRoles.Teaching, (await ReadOne(slot))!.Roles);
        await _followed.DidNotReceiveWithAnyArgs().ListAsync(default, default, default, default);
    }

    [Fact]
    public async Task TheDetail_OfADraft_OrACancelledClass_OrAMissingOne_IsNothing()
    {
        var draft = Stored(SlotInSpace(From.AddDays(1), published: false));
        await Relate(draft, OccurrenceRelationFlags.Leads);
        var cancelled = Stored(SlotInSpace(From.AddDays(2)));
        await Relate(cancelled, OccurrenceRelationFlags.Booked);
        cancelled.Cancel("test", From);

        Assert.Null(await ReadOne(draft));
        Assert.Null(await ReadOne(cancelled));
        Assert.Null(await _reader.GetOneAsync(_person, ScheduleSlotId.New(), CancellationToken.None));
    }

    // #10828 — a paused class is still the host's class: the detail of it reads the same relation as one that is open, or the host is sent back to the old body at the very moment «Відновити» is on the dock.
    // The list of the space already keeps every class that is not cancelled and not a draft (GetActiveByTenantAndDateRangeAsync), and the detail now says the same.
    [Fact]
    public async Task TheDetail_OfAPausedClass_IsTheSpaceRelation_ForItsOwner()
    {
        var slot = Stored(SlotInSpace(From.AddDays(1)));
        _spaces.IsOwnerOrAdminAsync(_person, _space, Arg.Any<CancellationToken>()).Returns(true);
        slot.Pause(slot.TimeRange!.Value.StartUtc.AddMinutes(30), slot.TimeRange!.Value.StartUtc.AddMinutes(10));

        var one = await ReadOne(slot);

        Assert.Equal(ScheduleSlotStatus.Paused, slot.Status);
        Assert.Equal(PersonOccurrenceRoles.OwnSpace, one!.Roles);
    }

    [Fact]
    public async Task TheRowsComeInTheOrderOfTheirStart()
    {
        var later = Related(OccurrenceRelationFlags.Booked, From.AddDays(4));
        var earlier = Related(OccurrenceRelationFlags.Leads, From.AddDays(1));
        var middle = SlotInSpace(From.AddDays(2));

        Assert.Equal([earlier.Value, middle.Id.Value, later.Value], (await Read()).Select(o => o.SlotId));
    }
}
