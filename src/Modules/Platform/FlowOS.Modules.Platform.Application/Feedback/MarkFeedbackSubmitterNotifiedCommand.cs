// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Feedback;

namespace FlowOS.Modules.Platform.Application.Feedback;

/// <summary>
/// #6977 — clears <see cref="FeedbackSubmission.SubmittedBy"/> after the submitter has been told the terminal
/// (resolved-without-issue) outcome. This is the application end of DEC-160's delivery-confirmed clear: the
/// submitter notification handler calls it only once the in-app notification has been accepted, so the
/// reach-back id is removed exactly when it is no longer needed and never before.
/// </summary>
/// <remarks>
/// NOT an operator command and not a field-poke: it drives the aggregate's own <c>MarkSubmitterNotified()</c>
/// method. Idempotent — a redelivered outbox row runs it a second time against an already-null field, which
/// is a harmless no-op, so this doubles as the retry guard against a second notification.
/// </remarks>
public sealed record MarkFeedbackSubmitterNotifiedCommand(FeedbackSubmissionId SubmissionId);

public sealed class MarkFeedbackSubmitterNotifiedHandler
{
    private readonly IFeedbackSubmissionRepository _repository;

    public MarkFeedbackSubmitterNotifiedHandler(IFeedbackSubmissionRepository repository) =>
        _repository = repository;

    public async Task HandleAsync(MarkFeedbackSubmitterNotifiedCommand command, CancellationToken cancellationToken)
    {
        var submission = await _repository.FindByIdAsync(command.SubmissionId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("feedback.not_found");

        submission.MarkSubmitterNotified();

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
