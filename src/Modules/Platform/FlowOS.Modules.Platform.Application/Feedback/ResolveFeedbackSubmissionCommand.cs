// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Feedback;

namespace FlowOS.Modules.Platform.Application.Feedback;

/// <summary>
/// An operator closes a message — New or InProgress — recording who did it and when (#5981). ResolvedBy is
/// the operator's own <see cref="OperatorContext.Actor"/>, never a caller-supplied string (#6022).
/// </summary>
public sealed record ResolveFeedbackSubmissionCommand(FeedbackSubmissionId SubmissionId, OperatorContext Operator, string Reason);

public sealed class ResolveFeedbackSubmissionHandler
{
    private readonly IFeedbackSubmissionRepository _repository;
    private readonly OperatorAuditTrail _audit;

    public ResolveFeedbackSubmissionHandler(IFeedbackSubmissionRepository repository, OperatorAuditTrail audit)
    {
        _repository = repository;
        _audit = audit;
    }

    public async Task HandleAsync(ResolveFeedbackSubmissionCommand command, CancellationToken cancellationToken)
    {
        // DEC-306: the reason is asked for before anything changes (or is sent to the person).
        var reason = OperatorAuditReason.Require(command.Reason);

        var submission = await _repository.FindByIdAsync(command.SubmissionId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("feedback.not_found");

        submission.Resolve(command.Operator.Actor, DateTimeOffset.UtcNow);

        _audit.StageChange(
            command.Operator,
            OperatorAuditActions.FeedbackResolve,
            OperatorAuditSubjectKind.FeedbackSubmission,
            command.SubmissionId.Value,
            subjectStudioId: null,
            reason: reason);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
