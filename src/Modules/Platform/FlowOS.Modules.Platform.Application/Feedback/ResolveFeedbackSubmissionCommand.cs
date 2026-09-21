// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Feedback;

namespace FlowOS.Modules.Platform.Application.Feedback;

/// <summary>
/// An operator closes a message — New or InProgress — recording who did it and when (#5981).
/// </summary>
public sealed record ResolveFeedbackSubmissionCommand(FeedbackSubmissionId SubmissionId, string ResolvedBy);

public sealed class ResolveFeedbackSubmissionHandler
{
    private readonly IFeedbackSubmissionRepository _repository;

    public ResolveFeedbackSubmissionHandler(IFeedbackSubmissionRepository repository) => _repository = repository;

    public async Task HandleAsync(ResolveFeedbackSubmissionCommand command, CancellationToken cancellationToken)
    {
        var submission = await _repository.FindByIdAsync(command.SubmissionId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("feedback.not_found");

        submission.Resolve(command.ResolvedBy, DateTimeOffset.UtcNow);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
