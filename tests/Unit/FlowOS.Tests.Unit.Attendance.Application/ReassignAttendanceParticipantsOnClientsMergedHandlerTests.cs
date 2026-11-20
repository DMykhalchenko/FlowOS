// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Application;

// #7486 / DEC-277 item 5 — the host's merge of two clients moves the parts the retired client holds on a still-open occurrence
// onto the survivor; it says so with its own event, never an actor id that is really a client id.
public sealed class ReassignAttendanceParticipantsOnClientsMergedHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset At = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly TrustSubjectRef Host = TrustSubjectRef.From(PlatformActorId.From(Guid.NewGuid()));
    private readonly ClientId _survivorClient = new(Guid.NewGuid());
    private readonly ClientId _retiredClient = new(Guid.NewGuid());
    private TrustSubjectRef Retired => TrustSubjectRef.From(Tenant, _retiredClient);
    private TrustSubjectRef Survivor => TrustSubjectRef.From(Tenant, _survivorClient);
    private ReassignAttendanceParticipantsOnClientsMergedCommand Command() => new(Tenant, _survivorClient, _retiredClient);

    private ActOccurrence OpenWithStudent(TrustSubjectRef student)
    {
        var occurrence = ActOccurrence.Open(Tenant, SlotId.New(), Host, At);
        occurrence.RecordStudentPresent(student, recordedBy: Host, CommitKind.Booked);
        return occurrence;
    }

    [Fact]
    public async Task TheRetiredClientsPart_MovesToTheSurvivor_WithTheClientMergeEvent()
    {
        var repository = new FakeActOccurrenceRepository();
        var occurrence = OpenWithStudent(Retired);
        await repository.AddAsync(occurrence, CancellationToken.None);

        var moved = await new ReassignAttendanceParticipantsOnClientsMergedHandler(repository).HandleAsync(Command(), CancellationToken.None);

        Assert.Equal(1, moved);
        Assert.Equal(Survivor, Assert.Single(occurrence.Parts, p => p.Role == ActRole.Student).Subject);
        var raised = Assert.Single(occurrence.DomainEvents.OfType<ParticipantSubjectReassignedOnClientMerge>());
        Assert.Equal(_retiredClient, raised.RetiredClientId);
        Assert.Empty(occurrence.DomainEvents.OfType<ParticipantSubjectReassignedOnMerge>());
    }

    [Fact]
    public async Task WhenTheSurvivorAlreadyHoldsAPart_ThatOccurrenceIsSkipped_NotThrown()
    {
        var repository = new FakeActOccurrenceRepository();
        var occurrence = OpenWithStudent(Retired);
        occurrence.RecordStudentPresent(Survivor, recordedBy: Host, CommitKind.Booked);
        await repository.AddAsync(occurrence, CancellationToken.None);

        var moved = await new ReassignAttendanceParticipantsOnClientsMergedHandler(repository).HandleAsync(Command(), CancellationToken.None);

        Assert.Equal(0, moved);
        Assert.Contains(occurrence.Parts, p => p.Subject == Retired);
    }

    [Fact]
    public async Task ARerun_FindsNothingLeft()
    {
        var repository = new FakeActOccurrenceRepository();
        await repository.AddAsync(OpenWithStudent(Retired), CancellationToken.None);
        var handler = new ReassignAttendanceParticipantsOnClientsMergedHandler(repository);

        await handler.HandleAsync(Command(), CancellationToken.None);
        var again = await handler.HandleAsync(Command(), CancellationToken.None);

        Assert.Equal(0, again);
    }

    [Fact]
    public async Task ASealedOccurrence_IsAPublishedRecord_AndStaysAsItWas()
    {
        var repository = new FakeActOccurrenceRepository();
        var occurrence = OpenWithStudent(Retired);
        occurrence.SealOnTimeout(new AlwaysAssembled());
        await repository.AddAsync(occurrence, CancellationToken.None);

        var moved = await new ReassignAttendanceParticipantsOnClientsMergedHandler(repository).HandleAsync(Command(), CancellationToken.None);

        Assert.Equal(0, moved);
        Assert.Contains(occurrence.Parts, p => p.Subject == Retired);
    }

    private sealed class AlwaysAssembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }
}
