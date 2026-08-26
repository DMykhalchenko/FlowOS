// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Commands;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// TRC-TBD-SCHEDULING-AVAILABILITY (#4479).
public sealed class UpdateAvailabilityBlocksHandlerTests
{
    private static readonly DateTimeOffset WindowStart = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset WindowEnd = WindowStart.AddDays(7);

    [Fact]
    public async Task HandleAsync_WhenNoAvailabilityExistsYet_CreatesOneAndRecordsTheRanges()
    {
        var repository = new FakePractitionerAvailabilityRepository();
        var handler = new UpdateAvailabilityBlocksHandler(repository);
        var actorId = new PlatformActorId(Guid.NewGuid());

        var command = new UpdateAvailabilityBlocksCommand(
            actorId, WindowStart, WindowEnd, [new AvailabilityBlockInput(WindowStart, WindowStart.AddHours(1))]);

        await handler.HandleAsync(command, CancellationToken.None);

        var stored = await repository.GetByActorAsync(actorId, CancellationToken.None);
        Assert.NotNull(stored);
        Assert.Single(stored!.Ranges);
    }

    [Fact]
    public async Task HandleAsync_WhenAvailabilityAlreadyExists_ReplacesRangesInTheWindow()
    {
        var repository = new FakePractitionerAvailabilityRepository();
        var handler = new UpdateAvailabilityBlocksHandler(repository);
        var actorId = new PlatformActorId(Guid.NewGuid());

        await handler.HandleAsync(
            new UpdateAvailabilityBlocksCommand(actorId, WindowStart, WindowEnd, [new AvailabilityBlockInput(WindowStart, WindowStart.AddHours(1))]),
            CancellationToken.None);

        var secondRange = new AvailabilityBlockInput(WindowStart.AddDays(1), WindowStart.AddDays(1).AddHours(1));
        await handler.HandleAsync(
            new UpdateAvailabilityBlocksCommand(actorId, WindowStart, WindowEnd, [secondRange]),
            CancellationToken.None);

        var stored = await repository.GetByActorAsync(actorId, CancellationToken.None);
        Assert.NotNull(stored);
        var range = Assert.Single(stored!.Ranges);
        Assert.Equal(secondRange.StartUtc, range.StartUtc);
        Assert.Equal(secondRange.EndUtc, range.EndUtc);
    }

    // Epic #4431 acceptance criterion 4 — cross-studio tenant isolation. This slice adds no read surface
    // (#4480 wires the query), so the provable property here is narrower and structural: one actor's
    // recorded ranges are never returned for a different actor's lookup.
    [Fact]
    public async Task HandleAsync_NeverMakesOneActorsRangesVisibleUnderAnotherActorsLookup()
    {
        var repository = new FakePractitionerAvailabilityRepository();
        var handler = new UpdateAvailabilityBlocksHandler(repository);
        var actorA = new PlatformActorId(Guid.NewGuid());
        var actorB = new PlatformActorId(Guid.NewGuid());

        await handler.HandleAsync(
            new UpdateAvailabilityBlocksCommand(actorA, WindowStart, WindowEnd, [new AvailabilityBlockInput(WindowStart, WindowStart.AddHours(1))]),
            CancellationToken.None);

        var forB = await repository.GetByActorAsync(actorB, CancellationToken.None);

        Assert.Null(forB);
    }
}
