// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #7443 / DEC-258 — the leaders list, «Показувати на сторінці», and «Замінити на N заняттях» before the archive.
public sealed class StudioLeadersHandlerTests
{
    private static readonly HallId Space = HallId.New();
    private static readonly DateTimeOffset Now = new(2099, 5, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeStudioInstructorRepository _instructors = new();
    private readonly FakeScheduleSlotRepository _slots = new();
    private readonly FakePractitionerAvailabilityRepository _availability = new();
    private readonly TenantId _tenant = TenantId.New();
    private readonly FixedClock _clock = new(Now);

    private ReplaceInstructorOnFutureClassesHandler Replace => new(_slots, _instructors, _availability, _clock);

    private async Task<StudioInstructor> AddInstructorAsync(string name)
    {
        var instructor = StudioInstructor.Create(_tenant, name);
        await _instructors.AddAsync(instructor, CancellationToken.None);
        return instructor;
    }

    private Task AddSlotAsync(StudioInstructor instructor, int daysFromNow, string discipline = "Hatha")
    {
        var start = Now.AddDays(daysFromNow);
        var slot = daysFromNow > 0
            ? ScheduleSlot.Create(_tenant, "Class", new TimeRange(start, start.AddHours(1)), 10, discipline, Space, instructor.Id)
            : ScheduleSlot.CreateHistoricalFixture(_tenant, "Class", new(start, start.AddHours(1)), 10, discipline, Space, instructor.Id);
        if (daysFromNow > 0)
            slot.OpenBooking();
        return _slots.AddAsync(slot, CancellationToken.None);
    }

    [Fact]
    public async Task Replace_MovesEveryFutureClass_AndReturnsTheCount_ThenArchiveSucceeds()
    {
        var leaving = await AddInstructorAsync("Остап");
        var staying = await AddInstructorAsync("Ірина");
        await AddSlotAsync(leaving, 1);
        await AddSlotAsync(leaving, 3);
        await AddSlotAsync(leaving, -2);

        var changed = await Replace.HandleAsync(
            new ReplaceInstructorOnFutureClassesCommand(_tenant, leaving.Id, staying.Id), CancellationToken.None);

        Assert.Equal(2, changed);
        Assert.Equal(0, await _slots.CountFutureForInstructorAsync(_tenant, leaving.Id, Now, CancellationToken.None));
        Assert.Equal(2, await _slots.CountFutureForInstructorAsync(_tenant, staying.Id, Now, CancellationToken.None));

        await new ArchiveStudioInstructorHandler(_instructors, _slots, _clock).HandleAsync(
            new ArchiveStudioInstructorCommand(_tenant, leaving.Id), CancellationToken.None);
        Assert.True(leaving.IsArchived);
    }

    [Fact]
    public async Task Replace_WithNoFutureClasses_ChangesNothing()
    {
        var leaving = await AddInstructorAsync("Остап");
        var staying = await AddInstructorAsync("Ірина");

        var changed = await Replace.HandleAsync(
            new ReplaceInstructorOnFutureClassesCommand(_tenant, leaving.Id, staying.Id), CancellationToken.None);

        Assert.Equal(0, changed);
    }

    [Fact]
    public async Task Replace_ByATeacherWithAnAccount_IsRefused_BecauseATeacherIsAsked()
    {
        var leaving = await AddInstructorAsync("Остап");
        var teacher = await AddInstructorAsync("Марія");
        teacher.LinkActor(PlatformActorId.New());
        await AddSlotAsync(leaving, 1);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Replace.HandleAsync(
            new ReplaceInstructorOnFutureClassesCommand(_tenant, leaving.Id, teacher.Id), CancellationToken.None));

        Assert.Equal("substitution.teacher_must_be_asked", ex.Message);
    }

    [Fact]
    public async Task Replace_ByTheSamePerson_IsRefused()
    {
        var leaving = await AddInstructorAsync("Остап");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Replace.HandleAsync(
            new ReplaceInstructorOnFutureClassesCommand(_tenant, leaving.Id, leaving.Id), CancellationToken.None));

        Assert.Equal("scheduling.instructor_replacement_same_person", ex.Message);
    }

    [Fact]
    public async Task Replace_ByAnArchivedInstructor_IsRefused()
    {
        var leaving = await AddInstructorAsync("Остап");
        var archived = await AddInstructorAsync("Ірина");
        archived.Archive(Now);
        await AddSlotAsync(leaving, 1);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Replace.HandleAsync(
            new ReplaceInstructorOnFutureClassesCommand(_tenant, leaving.Id, archived.Id), CancellationToken.None));

        Assert.Equal("scheduling.instructor_archived", ex.Message);
    }

    [Fact]
    public async Task Leaders_ListsTheRosterWithWhatEachStillLeads_AndSkipsArchived()
    {
        var a = await AddInstructorAsync("Остап");
        var b = await AddInstructorAsync("Ірина");
        var gone = await AddInstructorAsync("Давня");
        gone.Archive(Now);
        await AddSlotAsync(a, 1, "Sound");
        await AddSlotAsync(a, 2, "Sound");
        await AddSlotAsync(a, -5, "Yoga");

        var leaders = await new GetStudioLeadersHandler(_instructors, _slots, _clock).HandleAsync(
            new GetStudioLeadersQuery(_tenant), CancellationToken.None);

        Assert.Equal(["Ірина", "Остап"], leaders.Select(l => l.DisplayName));
        var osap = leaders.Single(l => l.Id == a.Id.Value);
        Assert.Equal(2, osap.FutureClasses);
        Assert.Equal(["Sound"], osap.Disciplines);
        Assert.Equal(0, leaders.Single(l => l.Id == b.Id.Value).FutureClasses);
    }

    [Fact]
    public async Task ShowOnPublicPage_IsSetThroughTheHandler()
    {
        var instructor = await AddInstructorAsync("Остап");

        await new SetStudioInstructorShowOnPublicPageHandler(_instructors, _clock).HandleAsync(
            new SetStudioInstructorShowOnPublicPageCommand(_tenant, instructor.Id, true), CancellationToken.None);

        Assert.True(instructor.ShowOnPublicPage);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
