// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// DEC-255 / #7427 — a teacher is asked and the class changes leader only on Accepted; an instructor is assigned at once; a series changes every future class.
public sealed class SubstitutionHandlerTests
{
    private static readonly DateTimeOffset Now = new(2099, 5, 25, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset FirstStart = new(2099, 6, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly TenantId _tenant = TenantId.New();
    private readonly HallId _hall = HallId.New();
    private readonly PlatformActorId _host = PlatformActorId.New();
    private readonly PlatformActorId _teacherActor = PlatformActorId.New();
    private readonly FakeScheduleSlotRepository _slots = new();
    private readonly FakeStudioInstructorRepository _instructors = new();
    private readonly FakePractitionerAvailabilityRepository _availability = new();
    private readonly FakeSubstitutionRequestRepository _requests = new();
    private readonly FixedTimeProvider _clock = new(Now);

    private StudioInstructor Maria = null!;
    private StudioInstructor Teacher = null!;
    private StudioInstructor Instructor = null!;

    public SubstitutionHandlerTests()
    {
        Maria = StudioInstructor.Create(_tenant, "Марія Бондар");
        Teacher = StudioInstructor.Create(_tenant, "Олена Коваль");
        Teacher.LinkActor(_teacherActor);
        Instructor = StudioInstructor.Create(_tenant, "Іван Петренко");
        foreach (var i in new[] { Maria, Teacher, Instructor })
            _instructors.AddAsync(i, CancellationToken.None).GetAwaiter().GetResult();
    }

    private ScheduleSlot OpenClass(DateTimeOffset start, StudioInstructorId? leader, Guid? group = null, TenantId? tenant = null, HallId? hall = null)
    {
        var slot = ScheduleSlot.Create(tenant ?? _tenant, "Практика", new TimeRange(start, start.AddMinutes(60)), 10, "yoga", hall ?? _hall, leader, recurrenceGroupId: group,
            eventType: group is null ? ScheduleEventType.Class : ScheduleEventType.Series);
        slot.OpenBooking();
        slot.ClearDomainEvents();
        _slots.AddAsync(slot, CancellationToken.None).GetAwaiter().GetResult();
        return slot;
    }

    private ReplaceLeaderHandler Replace() => new(_slots, _instructors, _availability, _requests, _clock);
    private RequestSubstitutionHandler Request() => new(_slots, _instructors, _availability, _requests, _clock);
    private AcceptSubstitutionHandler Accept() => new(_requests, _slots, _instructors, _availability, _clock);

    private static async Task<string> KeyOf(Func<Task> act) => (await Assert.ThrowsAsync<InvalidOperationException>(act)).Message;

    [Fact]
    public async Task AnInstructor_IsAssignedAtOnce_AndTheOriginalLeaderIsKept()
    {
        var slot = OpenClass(FirstStart, Maria.Id);

        var changed = await Replace().HandleAsync(new ReplaceLeaderCommand(_tenant, slot.Id, Instructor.Id, SubstitutionScope.ThisClass), CancellationToken.None);

        Assert.Equal(1, changed);
        Assert.Equal(Instructor.Id, slot.InstructorId);
        Assert.Equal(Maria.Id, slot.OriginalLeaderId);
    }

    [Fact]
    public async Task ATeacher_IsNotAssigned_ShesAsked()
    {
        var slot = OpenClass(FirstStart, Maria.Id);

        Assert.Equal("substitution.teacher_must_be_asked",
            await KeyOf(() => Replace().HandleAsync(new ReplaceLeaderCommand(_tenant, slot.Id, Teacher.Id, SubstitutionScope.ThisClass), CancellationToken.None)));
        Assert.Equal(Maria.Id, slot.InstructorId);
    }

    // #12607 — the host puts THEMSELVES in: the person acting is the person agreeing, so nobody is asked and the class changes leader at once.
    [Fact]
    public async Task TheHostPuttingThemselvesIn_IsAssignedAtOnce()
    {
        var slot = OpenClass(FirstStart, Maria.Id);

        var changed = await Replace().HandleAsync(new ReplaceLeaderCommand(_tenant, slot.Id, Teacher.Id, SubstitutionScope.ThisClass, _teacherActor), CancellationToken.None);

        Assert.Equal(1, changed);
        Assert.Equal(Teacher.Id, slot.InstructorId);
    }

    // The control: the same teacher put in by SOMEONE ELSE is still asked, not assigned.
    [Fact]
    public async Task ATeacherPutInByAnotherPerson_IsStillAsked()
    {
        var slot = OpenClass(FirstStart, Maria.Id);

        Assert.Equal("substitution.teacher_must_be_asked",
            await KeyOf(() => Replace().HandleAsync(new ReplaceLeaderCommand(_tenant, slot.Id, Teacher.Id, SubstitutionScope.ThisClass, _host), CancellationToken.None)));
        Assert.Equal(Maria.Id, slot.InstructorId);
    }

    [Fact]
    public async Task AskingATeacher_ChangesNothingUntilSheAccepts()
    {
        var slot = OpenClass(FirstStart, Maria.Id);

        var id = await Request().HandleAsync(new RequestSubstitutionCommand(_tenant, slot.Id, Teacher.Id, SubstitutionScope.ThisClass, _host), CancellationToken.None);

        var request = Assert.Single(_requests.Store);
        Assert.Equal(id, request.Id);
        Assert.Equal(SubstitutionStatus.Pending, request.Status);
        Assert.Equal(Maria.Id, slot.InstructorId);
        Assert.Null(slot.OriginalLeaderId);
    }

    // Found live on #7432: the availability check takes the hall's window lock, which opens a transaction that only the SLOT repository's save commits — a request saved through its own
    // repository alone was written and then rolled back with the scope. The slot repository must be saved too, so that the transaction ends.
    [Fact]
    public async Task AskingATeacher_SavesTheSlotRepository_SoTheHallLockTransactionIsCommitted()
    {
        var slot = OpenClass(FirstStart, Maria.Id);

        await Request().HandleAsync(new RequestSubstitutionCommand(_tenant, slot.Id, Teacher.Id, SubstitutionScope.ThisClass, _host), CancellationToken.None);

        Assert.True(_slots.SaveCount > 0);
    }

    [Fact]
    public async Task Accepting_ChangesTheLeader_AndMarksTheRequestAccepted()
    {
        var slot = OpenClass(FirstStart, Maria.Id);
        var id = await Request().HandleAsync(new RequestSubstitutionCommand(_tenant, slot.Id, Teacher.Id, SubstitutionScope.ThisClass, _host), CancellationToken.None);

        var changed = await Accept().HandleAsync(new AcceptSubstitutionCommand(_tenant, id, _teacherActor), CancellationToken.None);

        Assert.Equal(1, changed);
        Assert.Equal(Teacher.Id, slot.InstructorId);
        Assert.Equal(Maria.Id, slot.OriginalLeaderId);
        Assert.Equal(SubstitutionStatus.Accepted, _requests.Store.Single().Status);
    }

    [Fact]
    public async Task Declining_LeavesTheClassWithTheHost()
    {
        var slot = OpenClass(FirstStart, Maria.Id);
        var id = await Request().HandleAsync(new RequestSubstitutionCommand(_tenant, slot.Id, Teacher.Id, SubstitutionScope.ThisClass, _host), CancellationToken.None);

        await new DeclineSubstitutionHandler(_requests, _clock).HandleAsync(new DeclineSubstitutionCommand(_tenant, id, _teacherActor), CancellationToken.None);

        Assert.Equal(SubstitutionStatus.Declined, _requests.Store.Single().Status);
        Assert.Equal(Maria.Id, slot.InstructorId);
    }

    [Fact]
    public async Task AnExpiredRequest_LeavesTheClassWithTheHost_AndCannotBeAcceptedLate()
    {
        var slot = OpenClass(FirstStart, Maria.Id);
        var id = await Request().HandleAsync(
            new RequestSubstitutionCommand(_tenant, slot.Id, Teacher.Id, SubstitutionScope.ThisClass, _host, Now.AddHours(2)), CancellationToken.None);

        var later = new FixedTimeProvider(Now.AddHours(3));
        var expired = await new ExpireDueSubstitutionRequestsHandler(_requests, later).HandleAsync(new ExpireDueSubstitutionRequestsCommand(), CancellationToken.None);

        Assert.Equal(1, expired);
        Assert.Equal(SubstitutionStatus.Expired, _requests.Store.Single().Status);
        Assert.Equal(Maria.Id, slot.InstructorId);
        Assert.Equal("substitution.not_pending",
            await KeyOf(() => new AcceptSubstitutionHandler(_requests, _slots, _instructors, _availability, later)
                .HandleAsync(new AcceptSubstitutionCommand(_tenant, id, _teacherActor), CancellationToken.None)));
    }

    [Fact]
    public async Task ASecondRequest_WhileOneIsPending_IsRefused_UntilTheFirstIsCancelled()
    {
        var slot = OpenClass(FirstStart, Maria.Id);
        var id = await Request().HandleAsync(new RequestSubstitutionCommand(_tenant, slot.Id, Teacher.Id, SubstitutionScope.ThisClass, _host), CancellationToken.None);

        Assert.Equal("substitution.already_pending",
            await KeyOf(() => Request().HandleAsync(new RequestSubstitutionCommand(_tenant, slot.Id, Teacher.Id, SubstitutionScope.ThisClass, _host), CancellationToken.None)));

        await new CancelSubstitutionHandler(_requests, _clock).HandleAsync(new CancelSubstitutionCommand(_tenant, id, _host), CancellationToken.None);
        await Request().HandleAsync(new RequestSubstitutionCommand(_tenant, slot.Id, Teacher.Id, SubstitutionScope.ThisClass, _host), CancellationToken.None);

        Assert.Equal(2, _requests.Store.Count);
    }

    [Fact]
    public async Task Assigning_AnInstructor_WithdrawsThePendingRequest()
    {
        var slot = OpenClass(FirstStart, Maria.Id);
        await Request().HandleAsync(new RequestSubstitutionCommand(_tenant, slot.Id, Teacher.Id, SubstitutionScope.ThisClass, _host), CancellationToken.None);

        await Replace().HandleAsync(new ReplaceLeaderCommand(_tenant, slot.Id, Instructor.Id, SubstitutionScope.ThisClass), CancellationToken.None);

        Assert.Equal(SubstitutionStatus.Cancelled, _requests.Store.Single().Status);
    }

    [Fact]
    public async Task AnInstructorWithoutAnAccount_CannotBeAsked()
    {
        var slot = OpenClass(FirstStart, Maria.Id);

        Assert.Equal("substitution.instructor_is_assigned_directly",
            await KeyOf(() => Request().HandleAsync(new RequestSubstitutionCommand(_tenant, slot.Id, Instructor.Id, SubstitutionScope.ThisClass, _host), CancellationToken.None)));
    }

    [Fact]
    public async Task ABusyTeacher_IsRefusedWhenAsked_NotLeftPending()
    {
        var slot = OpenClass(FirstStart, Maria.Id, hall: HallId.New());
        OpenClass(FirstStart, Teacher.Id);

        Assert.Equal("schedule.instructor_unavailable",
            await KeyOf(() => Request().HandleAsync(new RequestSubstitutionCommand(_tenant, slot.Id, Teacher.Id, SubstitutionScope.ThisClass, _host), CancellationToken.None)));
        Assert.Empty(_requests.Store);
    }

    [Fact]
    public async Task TheAnswer_OfSomeoneElse_ChangesNothing()
    {
        var slot = OpenClass(FirstStart, Maria.Id);
        var id = await Request().HandleAsync(new RequestSubstitutionCommand(_tenant, slot.Id, Teacher.Id, SubstitutionScope.ThisClass, _host), CancellationToken.None);

        Assert.Equal("substitution.not_the_asked_teacher",
            await KeyOf(() => Accept().HandleAsync(new AcceptSubstitutionCommand(_tenant, id, PlatformActorId.New()), CancellationToken.None)));
        Assert.Equal(Maria.Id, slot.InstructorId);
    }

    [Fact]
    public async Task ASeries_ChangesEveryFutureClass_EachKeepingItsOwnOriginalLeader()
    {
        var group = Guid.NewGuid();
        var first = OpenClass(FirstStart, Maria.Id, group);
        var second = OpenClass(FirstStart.AddDays(7), Maria.Id, group);
        var third = OpenClass(FirstStart.AddDays(14), Instructor.Id, group);
        var cancelled = OpenClass(FirstStart.AddDays(21), Maria.Id, group);
        cancelled.Cancel("host_cancelled", Now);
        var past = OpenClass(FirstStart.AddDays(-30), Maria.Id, group);

        var changed = await Replace().HandleAsync(new ReplaceLeaderCommand(_tenant, first.Id, Instructor.Id, SubstitutionScope.WholeSeries), CancellationToken.None);

        Assert.Equal(2, changed);
        Assert.Equal(Instructor.Id, first.InstructorId);
        Assert.Equal(Instructor.Id, second.InstructorId);
        Assert.Equal(Maria.Id, first.OriginalLeaderId);
        Assert.Equal(Maria.Id, second.OriginalLeaderId);
        Assert.Null(third.OriginalLeaderId);
        Assert.Equal(Maria.Id, cancelled.InstructorId);
        Assert.Equal(Maria.Id, past.InstructorId);
    }

    [Fact]
    public async Task AnAcceptedSeriesRequest_ChangesEveryFutureClass()
    {
        var group = Guid.NewGuid();
        var first = OpenClass(FirstStart, Maria.Id, group);
        var second = OpenClass(FirstStart.AddDays(7), Maria.Id, group);
        var id = await Request().HandleAsync(new RequestSubstitutionCommand(_tenant, first.Id, Teacher.Id, SubstitutionScope.WholeSeries, _host), CancellationToken.None);

        var changed = await Accept().HandleAsync(new AcceptSubstitutionCommand(_tenant, id, _teacherActor), CancellationToken.None);

        Assert.Equal(2, changed);
        Assert.All(new[] { first, second }, s => Assert.Equal(Teacher.Id, s.InstructorId));
    }

    [Fact]
    public async Task ASeriesWhereTheNewLeaderIsBusyOnALaterClass_ChangesNoClass()
    {
        var group = Guid.NewGuid();
        var first = OpenClass(FirstStart, Maria.Id, group);
        var second = OpenClass(FirstStart.AddDays(7), Maria.Id, group);
        OpenClass(FirstStart.AddDays(7), Instructor.Id, hall: HallId.New());

        Assert.Equal("schedule.instructor_unavailable",
            await KeyOf(() => Replace().HandleAsync(new ReplaceLeaderCommand(_tenant, first.Id, Instructor.Id, SubstitutionScope.WholeSeries), CancellationToken.None)));
        Assert.Equal(Maria.Id, first.InstructorId);
        Assert.Equal(Maria.Id, second.InstructorId);
    }

    [Fact]
    public async Task AnotherStudio_CannotReplaceOrAnswer_ForThisOne()
    {
        var slot = OpenClass(FirstStart, Maria.Id);
        var id = await Request().HandleAsync(new RequestSubstitutionCommand(_tenant, slot.Id, Teacher.Id, SubstitutionScope.ThisClass, _host), CancellationToken.None);
        var other = TenantId.New();

        Assert.Equal("schedule.slot_not_found",
            await KeyOf(() => Replace().HandleAsync(new ReplaceLeaderCommand(other, slot.Id, Instructor.Id, SubstitutionScope.ThisClass), CancellationToken.None)));
        Assert.Equal("substitution.not_found",
            await KeyOf(() => Accept().HandleAsync(new AcceptSubstitutionCommand(other, id, _teacherActor), CancellationToken.None)));
        Assert.Equal(Maria.Id, slot.InstructorId);
    }

    private CloseSubstitutionsForCancelledClassHandler Close() => new(_requests, _slots, _clock);

    private Task<int> CancelAndClose(ScheduleSlot slot)
    {
        slot.Cancel("host_cancelled", Now);
        return Close().HandleAsync(new CloseSubstitutionsForCancelledClassCommand(_tenant, slot.Id), CancellationToken.None);
    }

    // #13506
    [Fact]
    public async Task CancellingTheClass_ClosesItsRequest_AndARedeliveryChangesNothing()
    {
        var slot = OpenClass(FirstStart, Maria.Id);
        await Request().HandleAsync(new RequestSubstitutionCommand(_tenant, slot.Id, Teacher.Id, SubstitutionScope.ThisClass, _host), CancellationToken.None);

        Assert.Equal(1, await CancelAndClose(slot));
        Assert.Equal(SubstitutionStatus.Cancelled, _requests.Store.Single().Status);
        Assert.Contains(_requests.Store.Single().DomainEvents, e => e is SubstitutionCancelled);

        Assert.Equal(0, await Close().HandleAsync(new CloseSubstitutionsForCancelledClassCommand(_tenant, slot.Id), CancellationToken.None));
    }

    [Fact]
    public async Task CancellingTheAskedClassOfASeries_KeepsTheRequest_AndAcceptingTakesTheRest()
    {
        var group = Guid.NewGuid();
        var first = OpenClass(FirstStart, Maria.Id, group);
        var second = OpenClass(FirstStart.AddDays(7), Maria.Id, group);
        var id = await Request().HandleAsync(new RequestSubstitutionCommand(_tenant, first.Id, Teacher.Id, SubstitutionScope.WholeSeries, _host), CancellationToken.None);

        Assert.Equal(0, await CancelAndClose(first));

        var changed = await Accept().HandleAsync(new AcceptSubstitutionCommand(_tenant, id, _teacherActor), CancellationToken.None);

        Assert.Equal(1, changed);
        Assert.Equal(Teacher.Id, second.InstructorId);
        Assert.Equal(Maria.Id, first.InstructorId);
    }

    [Fact]
    public async Task CancellingTheLastClassOfASeries_ClosesTheRequest()
    {
        var group = Guid.NewGuid();
        var first = OpenClass(FirstStart, Maria.Id, group);
        var second = OpenClass(FirstStart.AddDays(7), Maria.Id, group);
        await Request().HandleAsync(new RequestSubstitutionCommand(_tenant, first.Id, Teacher.Id, SubstitutionScope.WholeSeries, _host), CancellationToken.None);

        Assert.Equal(0, await CancelAndClose(first));
        Assert.Equal(1, await CancelAndClose(second));
        Assert.Equal(SubstitutionStatus.Cancelled, _requests.Store.Single().Status);
    }
}

