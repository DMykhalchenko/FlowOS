// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

// #3155 — the closing form's «I was there», after the class sealed. Subject is the acting participant's
// own actor (the Web layer wraps their PlatformActorId). The presence proof is re-evaluated inside the
// aggregate, so this handler carries it exactly as the seal handler does.
public sealed record SelfAttestAfterSealCommand(TenantId TenantId, ActOccurrenceId OccurrenceId, TrustSubjectRef Subject);

// #4378 — mirrors SealActOccurrenceResult: the TrustEdgeEligibilityRaised events this self-attest woke,
// captured before SaveChangesAsync clears them.
public sealed record SelfAttestAfterSealResult(IReadOnlyList<TrustEdgeEligibilityRaised> RaisedEligibilities);

public sealed class SelfAttestAfterSealHandler
{
    private readonly IActOccurrenceRepository _repository;
    private readonly IPresenceProof _presenceProof;

    public SelfAttestAfterSealHandler(IActOccurrenceRepository repository, IPresenceProof presenceProof)
    {
        _repository = repository;
        _presenceProof = presenceProof;
    }

    public async Task<SelfAttestAfterSealResult> HandleAsync(SelfAttestAfterSealCommand command, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindAsync(command.OccurrenceId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("act.occurrence_not_found");

        occurrence.SelfAttestAfterSeal(command.Subject, _presenceProof, DateTimeOffset.UtcNow);
        var raisedEligibilities = occurrence.DomainEvents.OfType<TrustEdgeEligibilityRaised>().ToList();
        // #4385 — this is the participant's own self-attest; its Web-layer caller composes
        // raisedEligibilities into the ledger synchronously right after (see SealActOccurrenceHandler's
        // matching comment).
        occurrence.MarkLedgerEdgesComposed(raisedEligibilities);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new SelfAttestAfterSealResult(raisedEligibilities);
    }
}

// #3155 — a confirmed booker who was never laid as a part joins the sealed record. The composing (Web)
// layer verifies the confirmed booking BEFORE issuing this; the aggregate stands up their Present part.
public sealed record JoinBySelfAttestCommand(TenantId TenantId, ActOccurrenceId OccurrenceId, TrustSubjectRef Subject);

// #4378 — mirrors SealActOccurrenceResult.
public sealed record JoinBySelfAttestResult(IReadOnlyList<TrustEdgeEligibilityRaised> RaisedEligibilities);

public sealed class JoinBySelfAttestHandler
{
    private readonly IActOccurrenceRepository _repository;
    private readonly IPresenceProof _presenceProof;

    public JoinBySelfAttestHandler(IActOccurrenceRepository repository, IPresenceProof presenceProof)
    {
        _repository = repository;
        _presenceProof = presenceProof;
    }

    public async Task<JoinBySelfAttestResult> HandleAsync(JoinBySelfAttestCommand command, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindAsync(command.OccurrenceId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("act.occurrence_not_found");

        occurrence.JoinBySelfAttest(command.Subject, _presenceProof, DateTimeOffset.UtcNow);
        var raisedEligibilities = occurrence.DomainEvents.OfType<TrustEdgeEligibilityRaised>().ToList();
        // #4385 — same reasoning as SelfAttestAfterSealHandler above: this is a participant-initiated
        // join, always composed into the ledger synchronously by its Web-layer caller.
        occurrence.MarkLedgerEdgesComposed(raisedEligibilities);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new JoinBySelfAttestResult(raisedEligibilities);
    }
}

// #4068 (follow-up to #3256) — the closing form's third presence-unsettled case: «I was there», waking a
// dormant host-marked-walk-in trust edge after seal. Subject is the acting participant's own actor, exactly
// as the two commands above. #6366 — waking also releases the walk-in's ledger edges the seal withheld, so
// this carries the presence proof and returns them like the two handlers above.
public sealed record CorroborateWalkInAfterSealCommand(TenantId TenantId, ActOccurrenceId OccurrenceId, TrustSubjectRef Subject);

public sealed record CorroborateWalkInAfterSealResult(IReadOnlyList<TrustEdgeEligibilityRaised> RaisedEligibilities);

public sealed class CorroborateWalkInAfterSealHandler
{
    private readonly IActOccurrenceRepository _repository;
    private readonly IPresenceProof _presenceProof;

    public CorroborateWalkInAfterSealHandler(IActOccurrenceRepository repository, IPresenceProof presenceProof)
    {
        _repository = repository;
        _presenceProof = presenceProof;
    }

    public async Task<CorroborateWalkInAfterSealResult> HandleAsync(CorroborateWalkInAfterSealCommand command, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindAsync(command.OccurrenceId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("act.occurrence_not_found");

        occurrence.CorroborateWalkInAfterSeal(command.Subject, _presenceProof, DateTimeOffset.UtcNow);
        var raisedEligibilities = occurrence.DomainEvents.OfType<TrustEdgeEligibilityRaised>().ToList();
        // #4385 — participant-initiated, composed into the ledger synchronously by its Web-layer caller.
        occurrence.MarkLedgerEdgesComposed(raisedEligibilities);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new CorroborateWalkInAfterSealResult(raisedEligibilities);
    }
}
