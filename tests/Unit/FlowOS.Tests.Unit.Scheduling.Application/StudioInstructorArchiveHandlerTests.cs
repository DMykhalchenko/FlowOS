// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #7436 / DEC-258 D23-L4 — «Прибрати з простору»: refused with future classes (the error names the count), then succeeds after the replacement.
public sealed class StudioInstructorArchiveHandlerTests
{
    private static readonly HallId Space = HallId.New();

    private readonly FakeStudioInstructorRepository _instructors = new();
    private readonly FakeScheduleSlotRepository _slots = new();
    private readonly MutableClock _clock = new(new DateTimeOffset(2099, 5, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly TenantId _tenant = TenantId.New();

    private ArchiveStudioInstructorHandler Archive => new(_instructors, _slots, _clock);

    private async Task<StudioInstructor> AddInstructorAsync()
    {
        var instructor = StudioInstructor.Create(_tenant, "Дар'я");
        await _instructors.AddAsync(instructor, CancellationToken.None);
        return instructor;
    }

    private Task AddSlotAsync(StudioInstructor instructor, DateTimeOffset start)
    {
        var range = new TimeRange(start, start.AddHours(1));
        var future = start > _clock.GetUtcNow();
        var slot = future
            ? ScheduleSlot.Create(_tenant, "Morning Flow", range, 10, "Hatha", Space, instructor.Id)
            : ScheduleSlot.CreateHistoricalFixture(_tenant, "Morning Flow", range, 10, "Hatha", Space, instructor.Id);
        if (future)
            slot.OpenBooking();
        return _slots.AddAsync(slot, CancellationToken.None);
    }

    [Fact]
    public async Task HandleAsync_WithFutureClasses_ThrowsNamingTheCount()
    {
        var instructor = await AddInstructorAsync();
        await AddSlotAsync(instructor, _clock.GetUtcNow().AddDays(1));
        await AddSlotAsync(instructor, _clock.GetUtcNow().AddDays(2));

        var ex = await Assert.ThrowsAsync<InstructorHasFutureClassesException>(() =>
            Archive.HandleAsync(new ArchiveStudioInstructorCommand(_tenant, instructor.Id), CancellationToken.None));

        Assert.Equal("scheduling.instructor_archive_has_future_classes", ex.Message);
        Assert.Equal(2, ex.Count);
        Assert.False(instructor.IsArchived);
    }

    [Fact]
    public async Task HandleAsync_WithOnlyPastClasses_Archives_AndLeavesTheRoster()
    {
        var instructor = await AddInstructorAsync();
        await AddSlotAsync(instructor, _clock.GetUtcNow().AddDays(-3));

        await Archive.HandleAsync(new ArchiveStudioInstructorCommand(_tenant, instructor.Id), CancellationToken.None);

        Assert.True(instructor.IsArchived);
        Assert.Empty(await _instructors.GetByTenantAsync(_tenant, CancellationToken.None));
        Assert.NotNull(await _instructors.FindAsync(instructor.Id, _tenant, CancellationToken.None));
    }

    [Fact]
    public async Task HandleAsync_AfterTheFutureClassesLeave_Succeeds()
    {
        var instructor = await AddInstructorAsync();
        var future = _clock.GetUtcNow().AddDays(1);
        await AddSlotAsync(instructor, future);
        await Assert.ThrowsAsync<InstructorHasFutureClassesException>(() =>
            Archive.HandleAsync(new ArchiveStudioInstructorCommand(_tenant, instructor.Id), CancellationToken.None));

        _clock.Advance(TimeSpan.FromDays(2));

        await Archive.HandleAsync(new ArchiveStudioInstructorCommand(_tenant, instructor.Id), CancellationToken.None);

        Assert.True(instructor.IsArchived);
    }

    [Fact]
    public async Task HandleAsync_ForAnotherTenant_ThrowsNotFound()
    {
        var instructor = await AddInstructorAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Archive.HandleAsync(new ArchiveStudioInstructorCommand(TenantId.New(), instructor.Id), CancellationToken.None));

        Assert.Equal("scheduling.instructor_not_found", ex.Message);
    }

    [Fact]
    public async Task Update_RejectsADuplicateUnlinkedName()
    {
        await AddInstructorAsync();
        var other = StudioInstructor.Create(_tenant, "Олена");
        await _instructors.AddAsync(other, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new UpdateStudioInstructorHandler(_instructors, _clock).HandleAsync(
                new UpdateStudioInstructorCommand(_tenant, other.Id, "дар'я", null), CancellationToken.None));

        Assert.Equal("scheduling.instructor_duplicate_placeholder_name", ex.Message);
    }

    [Fact]
    public async Task Anonymise_AfterArchive_ReplacesTheName()
    {
        var instructor = await AddInstructorAsync();
        await Archive.HandleAsync(new ArchiveStudioInstructorCommand(_tenant, instructor.Id), CancellationToken.None);

        await new AnonymiseStudioInstructorHandler(_instructors, _clock).HandleAsync(
            new AnonymiseStudioInstructorCommand(_tenant, instructor.Id), CancellationToken.None);

        Assert.Equal(StudioInstructor.AnonymisedDisplayName, instructor.DisplayName);
    }

    private sealed class MutableClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public void Advance(TimeSpan by) => _now += by;

        public override DateTimeOffset GetUtcNow() => _now;
    }
}
