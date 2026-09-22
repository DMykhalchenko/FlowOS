// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Feedback;

namespace FlowOS.Modules.Platform.Application.Feedback;

/// <summary>
/// An operator takes a New message into work (#5981).
/// </summary>
public sealed record StartFeedbackSubmissionCommand(FeedbackSubmissionId SubmissionId, OperatorContext Operator);

public sealed class StartFeedbackSubmissionHandler
{
    private readonly IFeedbackSubmissionRepository _repository;
    private readonly OperatorAuditTrail _audit;

    public StartFeedbackSubmissionHandler(IFeedbackSubmissionRepository repository, OperatorAuditTrail audit)
    {
        _repository = repository;
        _audit = audit;
    }

    public async Task HandleAsync(StartFeedbackSubmissionCommand command, CancellationToken cancellationToken)
    {
        var submission = await _repository.FindByIdAsync(command.SubmissionId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("feedback.not_found");

        submission.Start();

        _audit.StageChange(
            command.Operator,
            OperatorAuditActions.FeedbackStart,
            OperatorAuditSubjectKind.FeedbackSubmission,
            command.SubmissionId.Value,
            subjectStudioId: null,
            reason: null);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
