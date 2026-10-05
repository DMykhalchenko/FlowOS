// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Feedback;

namespace FlowOS.Modules.Platform.Application.Feedback;

/// <summary>
/// #6977 / DEC-160 — resolves the opt-in submitter's reach-back actor for a submission, read from the aggregate
/// at notification-handle time rather than carried in the domain event.
/// </summary>
/// <remarks>
/// Data minimisation (DEC-160): the reach-back id must live in exactly ONE place — the aggregate column that
/// <see cref="FeedbackSubmission.MarkSubmitterNotified"/> clears — and never be copied into an outbox event
/// payload, which is never purged (ADR-0015 calls the outbox the event log), so a clear could not reach a copy
/// there. The submitter notification handlers therefore carry only the submission id on their events and ask for
/// the actor here. Returns <c>null</c> for an anonymous or did-not-opt-in submission, and for one already
/// notified-and-cleared — which is also how an at-least-once redelivery self-suppresses: the aggregate state,
/// not the event, is the source of truth for "is there still someone to tell".
/// </remarks>
public sealed record GetFeedbackSubmitterActorQuery(FeedbackSubmissionId SubmissionId);

public sealed class GetFeedbackSubmitterActorQueryHandler
{
    private readonly IFeedbackSubmissionRepository _repository;

    public GetFeedbackSubmitterActorQueryHandler(IFeedbackSubmissionRepository repository) =>
        _repository = repository;

    public async Task<PlatformActorId?> HandleAsync(
        GetFeedbackSubmitterActorQuery query, CancellationToken cancellationToken)
    {
        var submission = await _repository.FindByIdAsync(query.SubmissionId, cancellationToken).ConfigureAwait(false);
        return submission?.SubmittedBy;
    }
}
