// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Feedback;

namespace FlowOS.Modules.Platform.Application.Feedback;

/// <summary>
/// #6977 released leg — the opted-in submissions whose linked issue appears in a just-published release window,
/// so the released-notification handler can tell each submitter their reported change has shipped.
/// </summary>
/// <remarks>
/// <see cref="FlowOS.Modules.Platform.Domain.Releases.ReleaseNotePublished"/> carries the window's FlowOS issue
/// numbers, not submission ids, so the match is made here against <see cref="FeedbackSubmission.LinkedIssueNumber"/>.
/// The query returns only submissions that still hold a reach-back actor (<see cref="FeedbackSubmission.SubmittedBy"/>
/// not null) — the opt-in set — but the opt-in decision stays single-sourced in the notifier (DEC-160): the handler
/// re-resolves the actor from the aggregate per submission, so one cleared between this read and the drain is a
/// silent no-op rather than a notification sent to nobody.
/// <para>
/// There is deliberately NO <see cref="FeedbackSubmissionStatus"/> filter. "Released" is DERIVED from the linked
/// issue appearing in a published release window (#6969), not from an operator Resolve — Resolve-with-a-linked-issue
/// raises no event by design. Gating on Resolved would both contradict that canon and strand a submitter whose fix
/// shipped but whose message an operator never formally resolved. Released is the terminal note for a linked-issue
/// submission (resolved-without-issue cannot fire for it), so clearing the id after it is correct and loses no
/// later note.
/// </para>
/// </remarks>
public sealed record GetOptedInSubmittersForReleasedIssuesQuery(IReadOnlyCollection<int> IssueNumbers);

public sealed class GetOptedInSubmittersForReleasedIssuesQueryHandler
{
    private readonly IFeedbackSubmissionRepository _repository;

    public GetOptedInSubmittersForReleasedIssuesQueryHandler(IFeedbackSubmissionRepository repository) =>
        _repository = repository;

    public Task<IReadOnlyList<FeedbackSubmissionId>> HandleAsync(
        GetOptedInSubmittersForReleasedIssuesQuery query, CancellationToken cancellationToken)
        => _repository.GetOptedInByLinkedIssueNumbersAsync(query.IssueNumbers, cancellationToken);
}
