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

    [Fact]
    public async Task TheRowsComeInTheOrderOfTheirStart()
    {
        var later = Related(OccurrenceRelationFlags.Booked, From.AddDays(4));
        var earlier = Related(OccurrenceRelationFlags.Leads, From.AddDays(1));
        var middle = SlotInSpace(From.AddDays(2));

        Assert.Equal([earlier.Value, middle.Id.Value, later.Value], (await Read()).Select(o => o.SlotId));
    }
}
