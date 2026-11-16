// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Feedback;

namespace FlowOS.Modules.Platform.Application.Feedback;

/// <summary>
/// An operator answers the sender of a message through the channel the sender chose (DEC-328 K-F1, D38-F2). The text is delivered, not
/// kept; the audit records that an operator replied, never what they wrote.
/// </summary>
public sealed record ReplyToFeedbackSubmissionCommand(FeedbackSubmissionId SubmissionId, string? Text, OperatorContext Operator, string Reason);

public sealed class ReplyToFeedbackSubmissionHandler
{
    private readonly IFeedbackSubmissionRepository _repository;
    private readonly IFeedbackReplyDelivery _delivery;
    private readonly OperatorAuditTrail _audit;
    private readonly TimeProvider _time;

    public ReplyToFeedbackSubmissionHandler(
        IFeedbackSubmissionRepository repository, IFeedbackReplyDelivery delivery, OperatorAuditTrail audit, TimeProvider time)
    {
        _repository = repository;
        _delivery = delivery;
        _audit = audit;
        _time = time;
    }

    public async Task HandleAsync(ReplyToFeedbackSubmissionCommand command, CancellationToken cancellationToken)
    {
        // DEC-306: the reason is asked for before anything changes (or is sent to the person).
        var reason = OperatorAuditReason.Require(command.Reason);

        var text = command.Text?.Trim() ?? string.Empty;
        if (text.Length == 0)
            throw new InvalidOperationException("feedback.reply_text_required");
        if (text.Length > FeedbackSubmission.MaxReplyLength)
            throw new InvalidOperationException("feedback.reply_text_too_long");

        var submission = await _repository.FindByIdAsync(command.SubmissionId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("feedback.not_found");

        // The aggregate refuses «Не треба» before anything is sent: a refusal after the send would have broken the promise already.
        var channel = submission.EffectiveReplyChannel;
        if (channel is FeedbackReplyChannel.None)
            throw new InvalidOperationException("feedback.reply_not_wanted");

        var outcome = await _delivery.DeliverAsync(
            new FeedbackReplyDelivery(channel, submission.Email?.Value, submission.SubmittedBy, submission.Number, text),
            cancellationToken).ConfigureAwait(false);

        switch (outcome)
        {
            case FeedbackReplyOutcome.NoChannel:
                throw new InvalidOperationException("feedback.reply_no_channel");
            case FeedbackReplyOutcome.Failed:
                throw new InvalidOperationException("feedback.reply_not_delivered");
        }

        submission.MarkReplied(_time.GetUtcNow());

        _audit.StageChange(
            command.Operator,
            OperatorAuditActions.FeedbackReply,
            OperatorAuditSubjectKind.FeedbackSubmission,
            command.SubmissionId.Value,
            subjectStudioId: null,
            reason: reason);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
