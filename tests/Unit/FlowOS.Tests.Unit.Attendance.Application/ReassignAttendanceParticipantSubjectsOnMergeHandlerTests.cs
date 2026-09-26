// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Application;

// #6092, DEC-137 §4/§6 — the account-merge re-point step.
public sealed class ReassignAttendanceParticipantSubjectsOnMergeHandlerTests
{
    private static readonly Guid SurvivorAccountId = Guid.NewGuid();
    private static readonly Guid RetiredAccountId = Guid.NewGuid();
    private static TrustSubjectRef Retired => TrustSubjectRef.From(PlatformActorId.From(RetiredAccountId));
    private static TrustSubjectRef Survivor => TrustSubjectRef.From(PlatformActorId.From(SurvivorAccountId));

    [Fact]
    public async Task Handle_MovesTheRetiredHostSubjectOnAnOpenOccurrence()
    {
        var repository = new FakeActOccurrenceRepository();
        var occurrence = ActOccurrence.Open(TenantId.New(), SlotId.New(), Retired, DateTimeOffset.UtcNow);
        await repository.AddAsync(occurrence, CancellationToken.None);
        var handler = new ReassignAttendanceParticipantSubjectsOnMergeHandler(repository);

        await handler.HandleAsync(
            new ReassignAttendanceParticipantSubjectsOnMergeCommand(SurvivorAccountId, RetiredAccountId),
            CancellationToken.None);

        Assert.Equal(Survivor, Assert.Single(occurrence.Parts, p => p.Role == ActRole.Host).Subject);
    }

    [Fact]
    public async Task Handle_WhenRetiredAccountHoldsNoOpenPart_IsANoOp()
    {
        var repository = new FakeActOccurrenceRepository();
        var handler = new ReassignAttendanceParticipantSubjectsOnMergeHandler(repository);

        await handler.HandleAsync(
            new ReassignAttendanceParticipantSubjectsOnMergeCommand(SurvivorAccountId, RetiredAccountId),
            CancellationToken.None);
    }

    [Fact]
    public async Task Handle_RunTwice_IsIdempotent()
    {
        var repository = new FakeActOccurrenceRepository();
        var occurrence = ActOccurrence.Open(TenantId.New(), SlotId.New(), Retired, DateTimeOffset.UtcNow);
        await repository.AddAsync(occurrence, CancellationToken.None);
        var handler = new ReassignAttendanceParticipantSubjectsOnMergeHandler(repository);
        var command = new ReassignAttendanceParticipantSubjectsOnMergeCommand(SurvivorAccountId, RetiredAccountId);

        await handler.HandleAsync(command, CancellationToken.None);
        await handler.HandleAsync(command, CancellationToken.None);

        Assert.Equal(Survivor, Assert.Single(occurrence.Parts, p => p.Role == ActRole.Host).Subject);
    }

    [Fact]
    public async Task Handle_DoesNotTouchASealedOccurrence()
    {
        var repository = new FakeActOccurrenceRepository();
        var occurrence = ActOccurrence.Open(TenantId.New(), SlotId.New(), Retired, DateTimeOffset.UtcNow);
        occurrence.SealOnTimeout(new AlwaysAssembledStub());
        await repository.AddAsync(occurrence, CancellationToken.None);
        var handler = new ReassignAttendanceParticipantSubjectsOnMergeHandler(repository);

        await handler.HandleAsync(
            new ReassignAttendanceParticipantSubjectsOnMergeCommand(SurvivorAccountId, RetiredAccountId),
            CancellationToken.None);

        Assert.Equal(Retired, Assert.Single(occurrence.Parts, p => p.Role == ActRole.Host).Subject);
    }

    [Fact]
    public async Task Handle_WhenSurvivorAlreadyHoldsAPartOnTheSameOccurrence_SkipsThatOccurrenceRatherThanThrowing()
    {
        var repository = new FakeActOccurrenceRepository();
        var occurrence = ActOccurrence.Open(TenantId.New(), SlotId.New(), Retired, DateTimeOffset.UtcNow);
        occurrence.RecordStudentPresent(Survivor, recordedBy: Retired, CommitKind.Booked);
        await repository.AddAsync(occurrence, CancellationToken.None);
        var handler = new ReassignAttendanceParticipantSubjectsOnMergeHandler(repository);

        await handler.HandleAsync(
            new ReassignAttendanceParticipantSubjectsOnMergeCommand(SurvivorAccountId, RetiredAccountId),
            CancellationToken.None);

        Assert.Equal(Retired, Assert.Single(occurrence.Parts, p => p.Role == ActRole.Host).Subject);
        Assert.Equal(Survivor, Assert.Single(occurrence.Parts, p => p.Role == ActRole.Student).Subject);
    }

    private sealed class AlwaysAssembledStub : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }
}
