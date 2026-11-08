// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Feedback;

/// What the space is told: the text, the number and where it was found — never who wrote it (DEC-322: the space gets no contact).
public sealed record FeedbackHandOverNotice(Guid SpaceId, Guid SubmissionId, int Number, string Text, string? Screen, string? TraceId);

/// The port the Web layer implements over the notifications (the Platform module does not reference them): tells the hosts of the space and
/// returns how many it reached. Zero is a result, not an error — a space with no host account has nobody to tell, and the operator must
/// hear that rather than believe it was handed over.
public interface IFeedbackSpaceHandOver
{
    Task<int> DeliverAsync(FeedbackHandOverNotice notice, CancellationToken cancellationToken);
}
