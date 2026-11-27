// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Feedback;

/// <summary>
/// The endpoint that captured a report writes its text into the sender's support thread and then records which thread (#11550, D52-X41): the operator's thread
/// needs it to show the report's type, screen and TraceId and to pass the report on to a space. It is the system's own step, not an operator act, so it carries no operator and no audit.
/// </summary>
public sealed record AttachFeedbackSupportThreadCommand(int Number, Guid ThreadId);

public sealed class AttachFeedbackSupportThreadHandler
{
    private readonly IFeedbackSubmissionRepository _repository;

    public AttachFeedbackSupportThreadHandler(IFeedbackSubmissionRepository repository) => _repository = repository;

    public async Task HandleAsync(AttachFeedbackSupportThreadCommand command, CancellationToken cancellationToken)
    {
        var submission = await _repository.FindByNumberAsync(command.Number, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("feedback.not_found");

        submission.AttachSupportThread(command.ThreadId);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
