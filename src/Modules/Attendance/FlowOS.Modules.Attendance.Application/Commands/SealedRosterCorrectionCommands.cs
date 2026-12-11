// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

// DEC-390 (#9161) — the three corrections of a SEALED roster (see ActOccurrence.RemoveWalkInPartAfterSeal and its siblings).
// TenantId is nullable: a class with no studio (DEC-364) is corrected by its practitioner, with the same handlers.
// ActingAsStudioOwner is the composing layer's answer about Identity roles, which the aggregate cannot see.
public sealed record RemoveWalkInAfterSealCommand(
    TenantId? TenantId, ActOccurrenceId OccurrenceId, TrustSubjectRef Subject, TrustSubjectRef RemovedBy, bool ActingAsStudioOwner);

public sealed record AddWalkInAfterSealCommand(
    TenantId? TenantId, ActOccurrenceId OccurrenceId, TrustSubjectRef Student, TrustSubjectRef AddedBy, bool ActingAsStudioOwner, Guid? MembershipId = null);

public sealed record CorrectPresenceAfterSealCommand(
    TenantId? TenantId, ActOccurrenceId OccurrenceId, TrustSubjectRef Subject, PartFulfilment Resolution, TrustSubjectRef CorrectedBy, bool ActingAsStudioOwner);

// The eligibilities the correction raised, captured before the save drains them — composed into the ledger by the Web caller,
// exactly as SealActOccurrenceResult is (#4378): the ledger append is participant-initiated, never the outbox's.
public sealed record SealedRosterCorrectionResult(IReadOnlyList<TrustEdgeEligibilityRaised> RaisedEligibilities);

public sealed class RemoveWalkInAfterSealHandler
{
    private readonly IActOccurrenceRepository _repository;
    private readonly IRosterCorrectionNotificationPort _notification;
    private readonly TimeProvider _clock;

    public RemoveWalkInAfterSealHandler(IActOccurrenceRepository repository, IRosterCorrectionNotificationPort notification, TimeProvider? clock = null)
    {
        _repository = repository;
        _notification = notification;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task HandleAsync(RemoveWalkInAfterSealCommand command, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindAsync(command.OccurrenceId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("act.occurrence_not_found");

        occurrence.RemoveWalkInPartAfterSeal(command.Subject, command.RemovedBy, command.ActingAsStudioOwner, _clock.GetUtcNow());
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await SealedRosterCorrection.NotifyAsync(_notification, command.TenantId, occurrence.Id, command.Subject, RosterCorrectionKind.Removed, cancellationToken).ConfigureAwait(false);
    }
}

public sealed class AddWalkInAfterSealHandler
{
    private readonly IActOccurrenceRepository _repository;
    private readonly IPresenceProof _presenceProof;
    private readonly ISealedVisitConsumptionPort _visitConsumption;
    private readonly IRosterCorrectionNotificationPort _notification;
    private readonly TimeProvider _clock;

    public AddWalkInAfterSealHandler(
        IActOccurrenceRepository repository,
        IPresenceProof presenceProof,
        ISealedVisitConsumptionPort visitConsumption,
        IRosterCorrectionNotificationPort notification,
        TimeProvider? clock = null)
    {
        _repository = repository;
        _presenceProof = presenceProof;
        _visitConsumption = visitConsumption;
        _notification = notification;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<SealedRosterCorrectionResult> HandleAsync(AddWalkInAfterSealCommand command, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindAsync(command.OccurrenceId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("act.occurrence_not_found");

        var hadPresentPart = occurrence.Parts.Any(p => p.Subject == command.Student && p.Fulfilment == PartFulfilment.Present);
        occurrence.AddWalkInAfterSeal(command.Student, command.AddedBy, command.ActingAsStudioOwner, _presenceProof, _clock.GetUtcNow(), command.MembershipId);
        var raised = occurrence.DomainEvents.OfType<TrustEdgeEligibilityRaised>().ToList();
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        if (!hadPresentPart)
        {
            await SealedRosterCorrection.DrawVisitAsync(_repository, _visitConsumption, occurrence, command.TenantId, command.Student, cancellationToken).ConfigureAwait(false);
            await SealedRosterCorrection.NotifyAsync(_notification, command.TenantId, occurrence.Id, command.Student, RosterCorrectionKind.Added, cancellationToken).ConfigureAwait(false);
        }

        return new SealedRosterCorrectionResult(raised);
    }
}

public sealed class CorrectPresenceAfterSealHandler
{
    private readonly IActOccurrenceRepository _repository;
    private readonly IPresenceProof _presenceProof;
    private readonly ISealedVisitConsumptionPort _visitConsumption;
    private readonly IRosterCorrectionNotificationPort _notification;
    private readonly TimeProvider _clock;

    public CorrectPresenceAfterSealHandler(
        IActOccurrenceRepository repository,
        IPresenceProof presenceProof,
        ISealedVisitConsumptionPort visitConsumption,
        IRosterCorrectionNotificationPort notification,
        TimeProvider? clock = null)
    {
        _repository = repository;
        _presenceProof = presenceProof;
        _visitConsumption = visitConsumption;
        _notification = notification;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<SealedRosterCorrectionResult> HandleAsync(CorrectPresenceAfterSealCommand command, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindAsync(command.OccurrenceId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("act.occurrence_not_found");

        occurrence.HostResolvePresenceAfterSeal(
            command.Subject, command.Resolution, command.CorrectedBy, command.ActingAsStudioOwner, _presenceProof, _clock.GetUtcNow());
        var corrected = occurrence.DomainEvents.OfType<OccurrencePresenceCorrected>().FirstOrDefault();
        var raised = occurrence.DomainEvents.OfType<TrustEdgeEligibilityRaised>().ToList();
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // No event means the mark already was what was asked: nothing changed, so nobody is drawn or told.
        if (corrected is null)
            return new SealedRosterCorrectionResult(raised);

        if (command.Resolution == PartFulfilment.Present)
            await SealedRosterCorrection.DrawVisitAsync(_repository, _visitConsumption, occurrence, command.TenantId, command.Subject, cancellationToken).ConfigureAwait(false);

        var kind = command.Resolution == PartFulfilment.Present ? RosterCorrectionKind.Added : RosterCorrectionKind.Removed;
        await SealedRosterCorrection.NotifyAsync(_notification, command.TenantId, occurrence.Id, command.Subject, kind, cancellationToken).ConfigureAwait(false);
        return new SealedRosterCorrectionResult(raised);
    }
}

internal static class SealedRosterCorrection
{
    // The visit the seal did not draw because the person was not Present then. Best-effort-once like every draw (see
    // ISealedVisitConsumptionPort): a failure is recorded on the occurrence for the studio, never undone with the correction.
    public static async Task DrawVisitAsync(
        IActOccurrenceRepository repository,
        ISealedVisitConsumptionPort visitConsumption,
        ActOccurrence occurrence,
        TenantId? tenantId,
        TrustSubjectRef student,
        CancellationToken cancellationToken)
    {
        var presences = SealedPresences.Of(occurrence).Where(p => p.Subject == student).ToList();
        if (presences.Count == 0)
            return;

        var failedDraws = await visitConsumption
            .ConsumeAsync(tenantId, occurrence.SlotId.Value, occurrence.ExpectedEndAt, presences, cancellationToken)
            .ConfigureAwait(false);

        // A class with no studio records nothing (DEC-364): the draw there is the teacher's own abonement (#12666), whose failures are logged.
        if (tenantId is { } studio)
            await FailedVisitDraws.RecordAsync(repository, occurrence, studio, failedDraws, cancellationToken).ConfigureAwait(false);
    }

    // Only a person with an account has a letter to receive: a phone-only walk-in has no actor to address.
    public static async Task NotifyAsync(
        IRosterCorrectionNotificationPort notification, TenantId? tenantId, ActOccurrenceId occurrenceId, TrustSubjectRef subject,
        RosterCorrectionKind kind, CancellationToken cancellationToken)
    {
        if (!subject.IsPlatformRooted)
            return;

        await notification.NotifyAsync(tenantId, occurrenceId.Value, subject.Opaque, kind, cancellationToken).ConfigureAwait(false);
    }
}
