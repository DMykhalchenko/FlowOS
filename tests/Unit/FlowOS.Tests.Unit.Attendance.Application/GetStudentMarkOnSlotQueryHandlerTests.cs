// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Application;

public sealed class GetStudentMarkOnSlotQueryHandlerTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset OpenedAt = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    private sealed class AlwaysAssembledStub : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }

    private static TrustSubjectRef APerson() => TrustSubjectRef.From(PlatformActorId.New());

    private static (FakeActOccurrenceRepository Repo, GetStudentMarkOnSlotQueryHandler Handler) Setup()
    {
        var repo = new FakeActOccurrenceRepository();
        return (repo, new GetStudentMarkOnSlotQueryHandler(repo));
    }

    private static async Task<ActOccurrence> OpenAsync(FakeActOccurrenceRepository repo, TrustSubjectRef host, TenantId? tenant = null)
    {
        var occ = ActOccurrence.Open(tenant ?? Studio, SlotId.New(), host, OpenedAt);
        await repo.AddAsync(occ, CancellationToken.None);
        return occ;
    }

    [Fact]
    public async Task AClassNobodyOpenedYet_IsNotYet()
    {
        var (_, handler) = Setup();

        var mark = await handler.HandleAsync(new GetStudentMarkOnSlotQuery(SlotId.New(), Studio, APerson()), CancellationToken.None);

        Assert.Equal(StudentMark.NotYet, mark);
    }

    [Fact]
    public async Task AStudentMarkedPresent_ReadsPresent_AndAnotherStudentsMarkIsNotHers()
    {
        var (repo, handler) = Setup();
        var host = APerson();
        var mine = APerson();
        var other = APerson();
        var occ = await OpenAsync(repo, host);
        occ.RecordStudentPresent(mine, host, CommitKind.Booked);
        occ.ExpectPart(ActRole.Student, other);

        Assert.Equal(StudentMark.Present, await handler.HandleAsync(new GetStudentMarkOnSlotQuery(occ.SlotId, Studio, mine), CancellationToken.None));
        Assert.Equal(StudentMark.NotYet, await handler.HandleAsync(new GetStudentMarkOnSlotQuery(occ.SlotId, Studio, other), CancellationToken.None));
    }

    [Fact]
    public async Task APartStillWaiting_OfAnOpenClass_IsNotYet()
    {
        var (repo, handler) = Setup();
        var host = APerson();
        var student = APerson();
        var occ = await OpenAsync(repo, host);
        occ.ExpectPart(ActRole.Student, student);

        Assert.Equal(StudentMark.NotYet, await handler.HandleAsync(new GetStudentMarkOnSlotQuery(occ.SlotId, Studio, student), CancellationToken.None));
    }

    [Fact]
    public async Task AStudentNotMarked_OfASealedClass_ReadsAbsent_WhetherHerPartWasNotFulfilledOrNeverExisted()
    {
        var (repo, handler) = Setup();
        var host = APerson();
        var teacher = APerson();
        var present = APerson();
        var skipped = APerson();
        var stranger = APerson();
        var occ = await OpenAsync(repo, host);
        occ.RecordTeacherPresent(teacher, host);
        occ.RecordStudentPresent(present, host, CommitKind.Booked);
        occ.ExpectPart(ActRole.Student, skipped);
        occ.ResolvePendingPartsAsNotFulfilled();
        occ.SealOnTimeout(new AlwaysAssembledStub());

        Assert.Equal(StudentMark.Present, await handler.HandleAsync(new GetStudentMarkOnSlotQuery(occ.SlotId, Studio, present), CancellationToken.None));
        Assert.Equal(StudentMark.Absent, await handler.HandleAsync(new GetStudentMarkOnSlotQuery(occ.SlotId, Studio, skipped), CancellationToken.None));
        Assert.Equal(StudentMark.Absent, await handler.HandleAsync(new GetStudentMarkOnSlotQuery(occ.SlotId, Studio, stranger), CancellationToken.None));
    }

    [Fact]
    public async Task TheClassOfAnotherStudio_IsNeverRead_ForThisTenant()
    {
        var (repo, handler) = Setup();
        var host = APerson();
        var student = APerson();
        var occ = await OpenAsync(repo, host);
        occ.RecordStudentPresent(student, host, CommitKind.Booked);

        var otherStudio = await handler.HandleAsync(new GetStudentMarkOnSlotQuery(occ.SlotId, TenantId.New(), student), CancellationToken.None);
        var noStudio = await handler.HandleAsync(new GetStudentMarkOnSlotQuery(occ.SlotId, null, student), CancellationToken.None);

        Assert.Equal(StudentMark.NotYet, otherStudio);
        Assert.Equal(StudentMark.NotYet, noStudio);
    }
}
