// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.Modules.Platform.Domain.Feedback;

namespace FlowOS.Modules.Platform.Application.Feedback;

public sealed record SubmitFeedbackCommand(
    string? Name,
    string? Email,
    string? Message,
    AttributionInfo? Attribution);

public sealed class SubmitFeedbackHandler
{
    private readonly IFeedbackSubmissionRepository _repository;

    public SubmitFeedbackHandler(IFeedbackSubmissionRepository repository) => _repository = repository;

    public async Task HandleAsync(SubmitFeedbackCommand command, CancellationToken cancellationToken)
    {
        // No dedupe: unlike ConversionLead, feedback has no natural key (email is optional and not
        // unique-worthy) — two genuine messages are two rows, not a collision.
        var submission = FeedbackSubmission.Capture(
            command.Name, command.Email, command.Message, command.Attribution, DateTimeOffset.UtcNow);

        await _repository.AddAsync(submission, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
