// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Feedback;

namespace FlowOS.Modules.Platform.Application.Feedback;

/// What happened to one reply. NoChannel is «there was nowhere to send it» (no address, no bound Telegram), which an operator can act on
/// differently from Failed («we tried and it did not go»).
public enum FeedbackReplyOutcome
{
    Sent,
    NoChannel,
    Failed,
}

/// Everything a delivery needs and nothing it should not hold: the contact comes from the message itself, never from a lookup the
/// operator could steer. <paramref name="Actor"/> is the signed-in sender's reach-back id, kept on the message for exactly this.
public sealed record FeedbackReplyDelivery(
    FeedbackReplyChannel Channel, string? Email, PlatformActorId? Actor, int Number, string Text);

/// The port the Web layer implements over the e-mail sender and the platform Telegram bot (the shape of IAccountLockNotifier): the
/// Platform module does not reference Notifications or Telegram. Never throws — a failed delivery is an outcome the handler turns into
/// an error the operator sees.
public interface IFeedbackReplyDelivery
{
    Task<FeedbackReplyOutcome> DeliverAsync(FeedbackReplyDelivery delivery, CancellationToken cancellationToken);
}
