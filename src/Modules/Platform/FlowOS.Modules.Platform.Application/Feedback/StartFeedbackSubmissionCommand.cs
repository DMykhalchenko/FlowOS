// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Feedback;

namespace FlowOS.Modules.Platform.Application.Feedback;

/// <summary>
/// An operator takes a New message into work (#5981).
/// </summary>
public sealed record StartFeedbackSubmissionCommand(FeedbackSubmissionId SubmissionId);

public sealed class StartFeedbackSubmissionHandler
{
    private readonly IFeedbackSubmissionRepository _repository;

    public StartFeedbackSubmissionHandler(IFeedbackSubmissionRepository repository) => _repository = repository;

    public async Task HandleAsync(StartFeedbackSubmissionCommand command, CancellationToken cancellationToken)
    {
        var submission = await _repository.FindByIdAsync(command.SubmissionId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("feedback.not_found");

        submission.Start();

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
