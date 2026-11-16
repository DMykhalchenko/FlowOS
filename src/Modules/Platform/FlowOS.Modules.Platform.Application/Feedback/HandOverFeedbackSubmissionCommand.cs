// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Feedback;

namespace FlowOS.Modules.Platform.Application.Feedback;

/// <summary>
/// An operator passes a message on to the space it is about (DEC-322, DEC-328 K-F2): the space's hosts get the text, the number and the
/// TraceId, no contact. Impossible without the sender's tick, and audited against the space.
/// </summary>
public sealed record HandOverFeedbackSubmissionCommand(FeedbackSubmissionId SubmissionId, OperatorContext Operator, string Reason);

public sealed class HandOverFeedbackSubmissionHandler
{
    private readonly IFeedbackSubmissionRepository _repository;
    private readonly IFeedbackSpaceHandOver _handOver;
    private readonly OperatorAuditTrail _audit;
    private readonly TimeProvider _time;

    public HandOverFeedbackSubmissionHandler(
        IFeedbackSubmissionRepository repository, IFeedbackSpaceHandOver handOver, OperatorAuditTrail audit, TimeProvider time)
    {
        _repository = repository;
        _handOver = handOver;
        _audit = audit;
        _time = time;
    }

    public async Task HandleAsync(HandOverFeedbackSubmissionCommand command, CancellationToken cancellationToken)
    {
        // DEC-306: the reason is asked for before anything changes (or is sent to the person).
        var reason = OperatorAuditReason.Require(command.Reason);

        var submission = await _repository.FindByIdAsync(command.SubmissionId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("feedback.not_found");

        // The aggregate decides before anything is sent: no tick, no space, or already passed on.
        var now = _time.GetUtcNow();
        submission.HandOver(now);
        var spaceId = submission.ContextSpaceId!.Value;

        var reached = await _handOver.DeliverAsync(
            new FeedbackHandOverNotice(spaceId, submission.Id.Value, submission.Number, submission.Message, submission.Screen, submission.TraceId),
            cancellationToken).ConfigureAwait(false);
        if (reached == 0)
            throw new InvalidOperationException("feedback.hand_over_no_recipient");

        _audit.StageChange(
            command.Operator,
            OperatorAuditActions.FeedbackHandOver,
            OperatorAuditSubjectKind.FeedbackSubmission,
            command.SubmissionId.Value,
            subjectStudioId: spaceId,
            reason: reason);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
