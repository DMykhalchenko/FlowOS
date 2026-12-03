using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Application;

// #12076 — a class cancelled after it began (only from an alarm) has an act that did not happen: it is abandoned, not left open for the timeout seal.
public sealed class AbandonOccurrenceHandlerTests
{
    private const string Reason = "alarm";
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset End = new(2099, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private static async Task<(FakeActOccurrenceRepository Repo, ActOccurrence Occurrence)> OpenAsync()
    {
        var repo = new FakeActOccurrenceRepository();
        var occurrence = ActOccurrence.Open(Tenant, SlotId.New(), TrustSubjectRef.From(PlatformActorId.New()), End);
        occurrence.ClearDomainEvents();
        await repo.AddAsync(occurrence, CancellationToken.None);
        return (repo, occurrence);
    }

    [Fact]
    public async Task ACancelledClass_AbandonsItsOpenOccurrence_AndLeavesTheTimeoutQueue()
    {
        var (repo, occurrence) = await OpenAsync();

        await new AbandonOccurrenceHandler(repo).HandleAsync(
            new AbandonOccurrenceCommand(Tenant, occurrence.SlotId, Reason, occurrence.OpenedAt.AddMinutes(30)), CancellationToken.None);

        Assert.Equal(OccurrenceStatus.Abandoned, occurrence.Status);
        var abandoned = Assert.Single(occurrence.DomainEvents.OfType<OccurrenceAbandoned>());
        Assert.Equal(Reason, abandoned.ReasonCode);
        Assert.Empty(await repo.FindOpenPastGraceAsync(End.AddDays(30), CancellationToken.None));
    }

    [Fact]
    public async Task ARedeliveredCancel_RaisesNothingTwice()
    {
        var (repo, occurrence) = await OpenAsync();
        var handler = new AbandonOccurrenceHandler(repo);
        var command = new AbandonOccurrenceCommand(Tenant, occurrence.SlotId, Reason, occurrence.OpenedAt.AddMinutes(30));

        await handler.HandleAsync(command, CancellationToken.None);
        await handler.HandleAsync(command, CancellationToken.None);

        Assert.Single(occurrence.DomainEvents.OfType<OccurrenceAbandoned>());
    }

    [Fact]
    public async Task AnOccurrenceOpenedAfterTheCancel_IsNotAbandoned()
    {
        var (repo, occurrence) = await OpenAsync();

        await new AbandonOccurrenceHandler(repo).HandleAsync(
            new AbandonOccurrenceCommand(Tenant, occurrence.SlotId, Reason, occurrence.OpenedAt.AddMinutes(-1)), CancellationToken.None);

        Assert.Equal(OccurrenceStatus.Open, occurrence.Status);
    }

    [Fact]
    public async Task AMovedOccurrence_StaysMoved()
    {
        var (repo, occurrence) = await OpenAsync();
        occurrence.MarkMoved(occurrence.OpenedAt.AddMinutes(10));

        await new AbandonOccurrenceHandler(repo).HandleAsync(
            new AbandonOccurrenceCommand(Tenant, occurrence.SlotId, Reason, occurrence.OpenedAt.AddMinutes(30)), CancellationToken.None);

        Assert.Equal(OccurrenceStatus.Moved, occurrence.Status);
    }

    [Fact]
    public async Task ACancelWithNoOccurrence_IsQuiet()
    {
        var repo = new FakeActOccurrenceRepository();

        await new AbandonOccurrenceHandler(repo).HandleAsync(new AbandonOccurrenceCommand(Tenant, SlotId.New(), Reason, End), CancellationToken.None);
    }

    // The domain itself: MarkMoved treats Abandoned as terminal, and Abandon now treats Moved the same way.
    [Fact]
    public void Abandon_OnAMovedOccurrence_ChangesNothing()
    {
        var occurrence = ActOccurrence.Open(Tenant, SlotId.New(), TrustSubjectRef.From(PlatformActorId.New()), End);
        occurrence.MarkMoved(occurrence.OpenedAt.AddMinutes(10));
        occurrence.ClearDomainEvents();

        occurrence.Abandon(Reason, occurrence.OpenedAt.AddMinutes(30));

        Assert.Equal(OccurrenceStatus.Moved, occurrence.Status);
        Assert.Empty(occurrence.DomainEvents);
    }
}
