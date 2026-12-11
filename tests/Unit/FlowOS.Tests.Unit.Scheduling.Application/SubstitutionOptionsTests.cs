// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// DEC-255 D21-S2 (#7432, board Subst) — the leaders the host's sheet offers: the one who leads the class is not among them, a leader with another class at that time is listed busy,
// and a teacher is told from an instructor by the account she has.
public sealed class SubstitutionOptionsTests
{
    private static readonly DateTimeOffset Start = new(2099, 6, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly TenantId _tenant = TenantId.New();
    private readonly FakeScheduleSlotRepository _slots = new();
    private readonly FakeStudioInstructorRepository _instructors = new();
    private readonly FakePractitionerAvailabilityRepository _availability = new();
    private readonly FakeSubstitutionRequestRepository _requests = new();
    private readonly PlatformActorId _teacherActor = PlatformActorId.New();
    private readonly StudioInstructor _maria;
    private readonly StudioInstructor _teacher;
    private readonly StudioInstructor _instructor;

    public SubstitutionOptionsTests()
    {
        _maria = StudioInstructor.Create(_tenant, "Марія Бондар");
        _teacher = StudioInstructor.Create(_tenant, "Олена Коваль");
        _teacher.LinkActor(_teacherActor);
        _instructor = StudioInstructor.Create(_tenant, "Остап Гнатюк");
        foreach (var i in new[] { _maria, _teacher, _instructor })
            _instructors.AddAsync(i, CancellationToken.None).GetAwaiter().GetResult();
    }

    private ScheduleSlot OpenClass(DateTimeOffset start, StudioInstructorId? leader, HallId? hall = null)
    {
        var slot = ScheduleSlot.Create(_tenant, "Практика", new TimeRange(start, start.AddMinutes(60)), 10, "yoga", hall ?? HallId.New(), leader);
        slot.OpenBooking();
        slot.ClearDomainEvents();
        _slots.AddAsync(slot, CancellationToken.None).GetAwaiter().GetResult();
        return slot;
    }

    private Task<SubstitutionOptionsDto?> Options(ScheduleSlotId slotId) =>
        new GetSubstitutionOptionsHandler(_slots, _instructors, _availability, _requests).HandleAsync(new GetSubstitutionOptionsQuery(_tenant, slotId), CancellationToken.None);

    [Fact]
    public async Task TheLeaderOfTheClass_IsNotOffered_AndTheOthersAreToldApart()
    {
        var slot = OpenClass(Start, _maria.Id);

        var options = await Options(slot.Id);

        Assert.NotNull(options);
        Assert.DoesNotContain(options.Candidates, c => c.Id == _maria.Id);
        Assert.True(options.Candidates.Single(c => c.Id == _teacher.Id).IsTeacher);
        Assert.False(options.Candidates.Single(c => c.Id == _instructor.Id).IsTeacher);
        Assert.All(options.Candidates, c => Assert.Null(c.BusyFromUtc));
    }

    // #12607 — the card linked to the person looking is marked as theirs (the sheet assigns it at once); nobody else's is, and with no viewer none is.
    [Fact]
    public async Task TheViewersOwnCard_IsMarkedAsTheirs_AndOnlyIt()
    {
        var slot = OpenClass(Start, _maria.Id);
        var handler = new GetSubstitutionOptionsHandler(_slots, _instructors, _availability, _requests);

        var mine = await handler.HandleAsync(new GetSubstitutionOptionsQuery(_tenant, slot.Id, _teacherActor), CancellationToken.None);
        var someoneElse = await handler.HandleAsync(new GetSubstitutionOptionsQuery(_tenant, slot.Id, PlatformActorId.New()), CancellationToken.None);

        Assert.True(mine!.Candidates.Single(c => c.Id == _teacher.Id).IsYou);
        Assert.Single(mine.Candidates, c => c.IsYou);
        Assert.DoesNotContain(someoneElse!.Candidates, c => c.IsYou);
        Assert.DoesNotContain((await Options(slot.Id))!.Candidates, c => c.IsYou);
    }

    [Fact]
    public async Task ALeaderWithAnotherClassAtThatTime_IsListedBusy_AndTheRestAreFree()
    {
        var slot = OpenClass(Start, _maria.Id);
        OpenClass(Start.AddMinutes(30), _teacher.Id);

        var options = await Options(slot.Id);

        Assert.NotNull(options);
        Assert.Equal(Start, options.Candidates.Single(c => c.Id == _teacher.Id).BusyFromUtc);
        Assert.Null(options.Candidates.Single(c => c.Id == _instructor.Id).BusyFromUtc);
    }

    [Fact]
    public async Task AnArchivedInstructor_IsNotOffered()
    {
        var slot = OpenClass(Start, _maria.Id);
        _instructor.Archive(Start);

        var options = await Options(slot.Id);

        Assert.NotNull(options);
        Assert.DoesNotContain(options.Candidates, c => c.Id == _instructor.Id);
    }

    [Fact]
    public async Task ARequestStillAwaited_IsNamed_SoTheHostCanAskAnother()
    {
        var slot = OpenClass(Start, _maria.Id);
        var id = await new RequestSubstitutionHandler(_slots, _instructors, _availability, _requests, new FixedTimeProvider(Start.AddDays(-7)))
            .HandleAsync(new RequestSubstitutionCommand(_tenant, slot.Id, _teacher.Id, SubstitutionScope.ThisClass, PlatformActorId.New()), CancellationToken.None);

        var options = await Options(slot.Id);

        Assert.Equal(id, options!.PendingRequestId);
    }

    [Fact]
    public async Task AClassOfAnotherStudio_ReadsNothing()
    {
        var slot = OpenClass(Start, _maria.Id);

        var options = await new GetSubstitutionOptionsHandler(_slots, _instructors, _availability, _requests)
            .HandleAsync(new GetSubstitutionOptionsQuery(TenantId.New(), slot.Id), CancellationToken.None);

        Assert.Null(options);
    }
}
