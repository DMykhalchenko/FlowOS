// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Domain.Audit;

namespace FlowOS.Modules.Platform.Application.Audit;

/// <summary>
/// The single door by which anything is written to the operator audit trail (ADR-0022). Three shapes, one
/// per way an entry can owe its existence to something else:
/// <list type="bullet">
/// <item><see cref="StageChange"/> — a change made in the Platform module's OWN unit of work. The entry is
/// staged and the caller's <c>SaveChangesAsync</c> commits it with the change, so a failed change writes no
/// entry and a committed change never lacks one.</item>
/// <item><see cref="RecordChangeFromEventAsync"/> — a change made in ANOTHER module (legal publish,
/// practitioner suspend), delivered through the outbox: the event committed with the change, this writes the
/// entry, idempotently, because delivery is at-least-once.</item>
/// <item><see cref="RecordSearchAsync"/> / <see cref="RecordOpenAsync"/> — a read. Awaited BEFORE the data is
/// returned, so a failed insert fails the read closed instead of returning data unaudited.</item>
/// </list>
/// </summary>
public sealed class OperatorAuditTrail
{
    private readonly IOperatorAuditRepository _repository;

    public OperatorAuditTrail(IOperatorAuditRepository repository) => _repository = repository;

    public void StageChange(
        OperatorContext @operator,
        string action,
        OperatorAuditSubjectKind subjectKind,
        Guid subjectId,
        Guid? subjectStudioId,
        string reason,
        IReadOnlyList<OperatorAuditFieldChange>? changes = null)
        => _repository.Add(OperatorAuditEntry.RecordChange(
            @operator.Actor, action, subjectKind, subjectId, subjectStudioId, reason,
            @operator.CorrelationId, DateTimeOffset.UtcNow, changes: changes));

    /// <summary><see cref="StageChange"/> for a change to a subscription: the subject is the studio or
    /// practitioner that owns it, and a Studio subject is also the studio the entry references.</summary>
    public void StageSubscriptionChange(
        OperatorContext @operator, string action, SubscriptionSubject subject, string reason)
        => StageChange(
            @operator, action, OperatorAuditSubjectKind.Subscription, subject.Id,
            subject.Kind == SubscriptionSubjectKind.Studio ? subject.Id : null, reason);

    public async Task RecordChangeFromEventAsync(
        OperatorContext @operator,
        string action,
        OperatorAuditSubjectKind subjectKind,
        Guid subjectId,
        Guid? subjectStudioId,
        string? reason,
        Guid sourceEventId,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken)
    {
        if (await _repository.ExistsForSourceEventAsync(sourceEventId, cancellationToken).ConfigureAwait(false))
            return;

        _repository.Add(OperatorAuditEntry.RecordChange(
            @operator.Actor, action, subjectKind, subjectId, subjectStudioId,
            string.IsNullOrWhiteSpace(reason) ? OperatorAuditReason.NotCarriedByTheEvent : reason,
            @operator.CorrelationId, occurredAt, sourceEventId));
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task RecordSearchAsync(
        OperatorContext @operator, string action, string searchTerm, CancellationToken cancellationToken)
    {
        _repository.Add(OperatorAuditEntry.RecordSearch(
            @operator.Actor, action, searchTerm, @operator.CorrelationId, DateTimeOffset.UtcNow));
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task RecordOpenAsync(
        OperatorContext @operator,
        string action,
        OperatorAuditSubjectKind subjectKind,
        Guid subjectId,
        Guid? subjectStudioId,
        CancellationToken cancellationToken)
    {
        _repository.Add(OperatorAuditEntry.RecordOpen(
            @operator.Actor, action, subjectKind, subjectId, subjectStudioId,
            @operator.CorrelationId, DateTimeOffset.UtcNow));
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
