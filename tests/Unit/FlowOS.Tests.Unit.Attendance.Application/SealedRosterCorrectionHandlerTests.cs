using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Application;

// DEC-390 (#9161) — the corrections of a sealed roster through the application layer: read in the caller's own tenant, the
// person told only for a correction of a CLOSED class, a visit drawn only for someone newly present, and a class with no studio
// reached with a null tenant.
public sealed class SealedRosterCorrectionHandlerTests
{
    private static readonly IPresenceProof Assembled = new AlwaysAssembled();
    private static readonly DateTimeOffset ClassEnd = new(2026, 7, 20, 19, 0, 0, TimeSpan.Zero);
    private static readonly TimeProvider InsideWindow = new FixedClock(ClassEnd.AddHours(1));

    private static TrustSubjectRef ASubject() => TrustSubjectRef.From(PlatformActorId.New());

    private readonly FakeActOccurrenceRepository _repository = new();
    private readonly RecordingConsumptionPort _consumption = new();
    private readonly RecordingCorrectionNotificationPort _notification = new();
    private readonly TrustSubjectRef _teacher = ASubject();

    private async Task<ActOccurrence> SealedClassAsync(TenantId? tenant, Action<ActOccurrence>? before = null)
    {
        var occurrence = ActOccurrence.Open(tenant, SlotId.New(), ASubject(), ClassEnd, conductor: _teacher);
        occurrence.RecordTeacherPresent(_teacher, _teacher);
        before?.Invoke(occurrence);
        occurrence.Seal(_teacher, Assembled);
        occurrence.ClearDomainEvents();
        await _repository.AddAsync(occurrence, default);
        return occurrence;
    }

    [Fact]
    public async Task RemovingAWalkIn_TellsThePerson_ThatTheirMarkWasWithdrawn()
    {
        var tenant = TenantId.New();
        var walkIn = ASubject();
        var occurrence = await SealedClassAsync(tenant, o => o.RecordStudentPresent(walkIn, _teacher, CommitKind.WalkIn));

        await new RemoveWalkInAfterSealHandler(_repository, _notification, InsideWindow)
            .HandleAsync(new RemoveWalkInAfterSealCommand(tenant, occurrence.Id, walkIn, _teacher, ActingAsStudioOwner: false), default);

        Assert.DoesNotContain(occurrence.Parts, p => p.Subject == walkIn);
        var told = Assert.Single(_notification.Sent);
        Assert.Equal((tenant, occurrence.Id.Value, walkIn.Opaque, RosterCorrectionKind.Removed), (told.Tenant, told.OccurrenceId, told.ActorId, told.Kind));
    }

    [Fact]
    public async Task ARefusedCorrection_TellsNobody()
    {
        var tenant = TenantId.New();
        var walkIn = ASubject();
        var occurrence = await SealedClassAsync(tenant, o => o.RecordStudentPresent(walkIn, _teacher, CommitKind.WalkIn));

        await Assert.ThrowsAsync<InvalidOperationException>(() => new RemoveWalkInAfterSealHandler(_repository, _notification, InsideWindow)
            .HandleAsync(new RemoveWalkInAfterSealCommand(tenant, occurrence.Id, walkIn, ASubject(), ActingAsStudioOwner: false), default));

        Assert.Empty(_notification.Sent);
        Assert.Contains(occurrence.Parts, p => p.Subject == walkIn);
    }

    [Fact]
    public async Task AnotherStudiosCaller_ReachesNothing_AndLearnsOnlyNotFound()
    {
        var walkIn = ASubject();
        var occurrence = await SealedClassAsync(TenantId.New(), o => o.RecordStudentPresent(walkIn, _teacher, CommitKind.WalkIn));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new RemoveWalkInAfterSealHandler(_repository, _notification, InsideWindow)
            .HandleAsync(new RemoveWalkInAfterSealCommand(TenantId.New(), occurrence.Id, walkIn, _teacher, ActingAsStudioOwner: true), default));

        Assert.Equal("act.occurrence_not_found", ex.Message);
        Assert.Contains(occurrence.Parts, p => p.Subject == walkIn);
    }

    [Fact]
    public async Task AddingAPerson_TellsThem_AndHandsThemToVisitConsumption()
    {
        var tenant = TenantId.New();
        var occurrence = await SealedClassAsync(tenant);
        var missed = ASubject();

        await new AddWalkInAfterSealHandler(_repository, Assembled, _consumption, _notification, InsideWindow)
            .HandleAsync(new AddWalkInAfterSealCommand(tenant, occurrence.Id, missed, _teacher, ActingAsStudioOwner: false), default);

        Assert.Contains(occurrence.Parts, p => p.Subject == missed && p.Fulfilment == PartFulfilment.Present);
        Assert.Equal(RosterCorrectionKind.Added, Assert.Single(_notification.Sent).Kind);
        Assert.Equal(missed.Opaque, Assert.Single(_consumption.Present).Subject.Opaque);
    }

    [Fact]
    public async Task APersonWithoutAnAccount_IsAddedButHasNoAddressToTell()
    {
        var tenant = TenantId.New();
        var occurrence = await SealedClassAsync(tenant);
        var surrogate = TrustSubjectRef.From(tenant, new ClientId(Guid.NewGuid()));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new AddWalkInAfterSealHandler(_repository, Assembled, _consumption, _notification, InsideWindow)
            .HandleAsync(new AddWalkInAfterSealCommand(tenant, occurrence.Id, surrogate, _teacher, ActingAsStudioOwner: false), default));

        // The aggregate asks for a platform subject, so a phone-only person is added by first becoming an account (the confirmed-code path).
        Assert.Equal("act.walk_in_requires_platform_subject", ex.Message);
        Assert.Empty(_notification.Sent);
    }

    [Fact]
    // #12666 — the late visit is offered to the draw with no tenant, so the teacher's own abonement pays for it (DEC-417).
    public async Task AClassWithNoStudio_IsCorrectedWithANullTenant_AndOffersTheVisitWithNoTenant()
    {
        var occurrence = await SealedClassAsync(tenant: null);
        var missed = ASubject();

        await new AddWalkInAfterSealHandler(_repository, Assembled, _consumption, _notification, InsideWindow)
            .HandleAsync(new AddWalkInAfterSealCommand(null, occurrence.Id, missed, _teacher, ActingAsStudioOwner: false), default);

        Assert.Contains(occurrence.Parts, p => p.Subject == missed);
        Assert.Equal(1, _consumption.Calls);
        Assert.Null(_consumption.Tenant);
        Assert.Equal(missed, Assert.Single(_consumption.Present).Subject);
        Assert.Null(Assert.Single(_notification.Sent).Tenant);
    }

    // #14057 — a late mark draws the visit too, so its refused draw is recorded at a class with no studio as well.
    [Fact]
    public async Task AClassWithNoStudio_CorrectedAfterItClosed_RecordsTheFailedDraw()
    {
        var occurrence = await SealedClassAsync(tenant: null);
        _consumption.Failures.Add(new FailedVisitDraw(Guid.NewGuid(), Guid.NewGuid(), "membership.expired", ClassEnd, TeachersAbonement: true));

        await new AddWalkInAfterSealHandler(_repository, Assembled, _consumption, _notification, InsideWindow)
            .HandleAsync(new AddWalkInAfterSealCommand(null, occurrence.Id, ASubject(), _teacher, ActingAsStudioOwner: false), default);

        Assert.True(Assert.Single(occurrence.DomainEvents.OfType<VisitDrawFailed>()).TeachersAbonement);
    }

    [Fact]
    public async Task FlippingAnAbsentBookerToPresent_DrawsTheirVisit_AndTellsThem()
    {
        var tenant = TenantId.New();
        var booker = ASubject();
        var occurrence = await SealedClassAsync(tenant, o =>
        {
            o.ExpectPart(ActRole.Student, booker);
            o.HostResolvePresence(booker, PartFulfilment.NotFulfilled, _teacher, ClassEnd);
        });

        await new CorrectPresenceAfterSealHandler(_repository, Assembled, _consumption, _notification, InsideWindow)
            .HandleAsync(new CorrectPresenceAfterSealCommand(tenant, occurrence.Id, booker, PartFulfilment.Present, _teacher, ActingAsStudioOwner: false), default);

        Assert.Equal(booker.Opaque, Assert.Single(_consumption.Present).Subject.Opaque);
        Assert.Equal(RosterCorrectionKind.Added, Assert.Single(_notification.Sent).Kind);
    }

    [Fact]
    public async Task ASameMarkCorrection_ChangesNothing_DrawsNothing_AndTellsNobody()
    {
        var tenant = TenantId.New();
        var absent = ASubject();
        var occurrence = await SealedClassAsync(tenant, o =>
        {
            o.ExpectPart(ActRole.Student, absent);
            o.HostResolvePresence(absent, PartFulfilment.NotFulfilled, _teacher, ClassEnd);
        });

        await new CorrectPresenceAfterSealHandler(_repository, Assembled, _consumption, _notification, InsideWindow)
            .HandleAsync(new CorrectPresenceAfterSealCommand(tenant, occurrence.Id, absent, PartFulfilment.NotFulfilled, _teacher, ActingAsStudioOwner: false), default);

        Assert.Equal(0, _consumption.Calls);
        Assert.Empty(_notification.Sent);
    }

    [Fact]
    public async Task TheStudioOwner_MayCorrect_WhoIsNotTheConductor()
    {
        var tenant = TenantId.New();
        var walkIn = ASubject();
        var occurrence = await SealedClassAsync(tenant, o => o.RecordStudentPresent(walkIn, _teacher, CommitKind.WalkIn));

        await new RemoveWalkInAfterSealHandler(_repository, _notification, InsideWindow)
            .HandleAsync(new RemoveWalkInAfterSealCommand(tenant, occurrence.Id, walkIn, ASubject(), ActingAsStudioOwner: true), default);

        Assert.DoesNotContain(occurrence.Parts, p => p.Subject == walkIn);
    }

    private sealed class AlwaysAssembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence occurrence) => new PresenceProofResult.Assembled();
    }
}

internal sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

internal sealed class RecordingCorrectionNotificationPort : IRosterCorrectionNotificationPort
{
    public List<(TenantId? Tenant, Guid OccurrenceId, Guid ActorId, RosterCorrectionKind Kind)> Sent { get; } = [];

    public Task NotifyAsync(TenantId? tenantId, Guid occurrenceId, Guid actorId, RosterCorrectionKind kind, CancellationToken cancellationToken)
    {
        Sent.Add((tenantId, occurrenceId, actorId, kind));
        return Task.CompletedTask;
    }
}
