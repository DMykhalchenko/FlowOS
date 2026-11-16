// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Feedback;

namespace FlowOS.Modules.Platform.Application.Feedback;

/// <summary>
/// An operator links an open message to the FlowOS issue it became, or clears the link with a null number
/// (#6969, docs/process/project-management/feedback-triage.md).
/// </summary>
public sealed record LinkFeedbackSubmissionIssueCommand(
    FeedbackSubmissionId SubmissionId, int? IssueNumber, OperatorContext Operator, string Reason);

public sealed class LinkFeedbackSubmissionIssueHandler
{
    private readonly IFeedbackSubmissionRepository _repository;
    private readonly OperatorAuditTrail _audit;

    public LinkFeedbackSubmissionIssueHandler(IFeedbackSubmissionRepository repository, OperatorAuditTrail audit)
    {
        _repository = repository;
        _audit = audit;
    }

    public async Task HandleAsync(LinkFeedbackSubmissionIssueCommand command, CancellationToken cancellationToken)
    {
        // DEC-306: the reason is asked for before anything changes (or is sent to the person).
        var reason = OperatorAuditReason.Require(command.Reason);

        var submission = await _repository.FindByIdAsync(command.SubmissionId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("feedback.not_found");

        submission.LinkIssue(command.IssueNumber);

        _audit.StageChange(
            command.Operator,
            OperatorAuditActions.FeedbackLinkIssue,
            OperatorAuditSubjectKind.FeedbackSubmission,
            command.SubmissionId.Value,
            subjectStudioId: null,
            reason: reason);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
