// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #4750 — the scoped exception to DEC #3335's no-delete stance: an unlinked, unreferenced
// placeholder row can be removed. Four such "Дар'я" rows exist on staging with no removal path.
public sealed class DeleteStudioInstructorHandlerTests
{
    private static readonly HallId Space = HallId.New();

    private readonly FakeStudioInstructorRepository _instructorRepository = new();
    private readonly FakeScheduleSlotRepository _slotRepository = new();
    private readonly FakeRecurringScheduleRepository _recurringRepository = new();
    private readonly TenantId _tenant = TenantId.New();

    private DeleteStudioInstructorHandler Handler
        => new(_instructorRepository, _slotRepository, _recurringRepository);

    [Fact]
    public async Task HandleAsync_WhenUnlinkedAndUnreferenced_RemovesTheRow()
    {
        var instructor = StudioInstructor.Create(_tenant, "Дар'я");
        await _instructorRepository.AddAsync(instructor, CancellationToken.None);

        await Handler.HandleAsync(new DeleteStudioInstructorCommand(_tenant, instructor.Id), CancellationToken.None);

        Assert.Empty(await _instructorRepository.GetByTenantAsync(_tenant, CancellationToken.None));
    }

    [Fact]
    public async Task HandleAsync_WhenLinked_ThrowsAndLeavesTheRow()
    {
        var instructor = StudioInstructor.Create(_tenant, "Дар'я");
        instructor.LinkActor(PlatformActorId.New());
        await _instructorRepository.AddAsync(instructor, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler.HandleAsync(new DeleteStudioInstructorCommand(_tenant, instructor.Id), CancellationToken.None));

        Assert.Equal("scheduling.instructor_delete_requires_unlinked", ex.Message);
        Assert.Single(await _instructorRepository.GetByTenantAsync(_tenant, CancellationToken.None));
    }

    [Fact]
    public async Task HandleAsync_WhenReferencedByAScheduleSlot_ThrowsAndLeavesTheRow()
    {
        var instructor = StudioInstructor.Create(_tenant, "Дар'я");
        await _instructorRepository.AddAsync(instructor, CancellationToken.None);
        var now = DateTimeOffset.UtcNow;
        await _slotRepository.AddAsync(
            ScheduleSlot.CreateHistoricalFixture(_tenant, "Morning Flow", new(now, now.AddHours(1)), 10, "Hatha", Space, instructor.Id),
            CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler.HandleAsync(new DeleteStudioInstructorCommand(_tenant, instructor.Id), CancellationToken.None));

        Assert.Equal("scheduling.instructor_delete_referenced", ex.Message);
        Assert.Single(await _instructorRepository.GetByTenantAsync(_tenant, CancellationToken.None));
    }

    [Fact]
    public async Task HandleAsync_WhenNotFound_ThrowsInstructorNotFound()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler.HandleAsync(new DeleteStudioInstructorCommand(_tenant, StudioInstructorId.New()), CancellationToken.None));

        Assert.Equal("scheduling.instructor_not_found", ex.Message);
    }
}
