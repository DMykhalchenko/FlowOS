// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Feedback;

namespace FlowOS.Modules.Platform.Application.Feedback;

// #6977 — SubmittedBy is the opt-in reach-back id (DEC-160), resolved by the endpoint from the signed-in
// caller's platform_actor_id claim ONLY when they ticked "notify me". Null for every anonymous submission
// and every authenticated one that did not opt in, which is most — so the field is absent by default and the
// submission stays actor-less exactly as before.
public sealed record SubmitFeedbackCommand(
    string? Name,
    string? Email,
    string? Message,
    AttributionInfo? Attribution,
    PlatformActorId? SubmittedBy = null,
    FeedbackKind Kind = FeedbackKind.Unspecified,
    string? Screen = null,
    string? AppVersion = null,
    string? TraceId = null,
    FeedbackReplyChannel ReplyChannel = FeedbackReplyChannel.Unspecified,
    Guid? ContextSpaceId = null,
    bool AllowHandOver = false);

public sealed class SubmitFeedbackHandler
{
    private readonly IFeedbackSubmissionRepository _repository;

    public SubmitFeedbackHandler(IFeedbackSubmissionRepository repository) => _repository = repository;

    // Answers the number the sender is told on the sent screen; the database assigns it on the insert.
    public async Task<int> HandleAsync(SubmitFeedbackCommand command, CancellationToken cancellationToken)
    {
        // No dedupe: unlike ConversionLead, feedback has no natural key (email is optional and not
        // unique-worthy) — two genuine messages are two rows, not a collision.
        var submission = FeedbackSubmission.Capture(
            command.Name, command.Email, command.Message, command.Attribution, DateTimeOffset.UtcNow,
            command.SubmittedBy, command.Kind, command.Screen, command.AppVersion, command.TraceId, command.ReplyChannel,
            command.ContextSpaceId, command.AllowHandOver);

        await _repository.AddAsync(submission, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return submission.Number;
    }
}
