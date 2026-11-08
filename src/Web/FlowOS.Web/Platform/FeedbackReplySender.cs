// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Platform.Application.Feedback;
using FlowOS.Modules.Platform.Domain.Feedback;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Web.Localization;
using FlowOS.Web.Telegram;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Platform;

// #7586 layer 3 — the operator's answer to a message, delivered through the channel the sender chose (DEC-328 K-F1).
//
// Email goes to the address the MESSAGE carries, never to one looked up from an account: an anonymous sender has no account, and a
// signed-in one gave this address with the message. Telegram goes to the platform bot's active chat of the actor the message holds —
// the reach-back id the form keeps for exactly this, so a sender who is not bound has no Telegram channel and the answer is refused
// as «nowhere to send», never sent to someone else.
//
// Always Ukrainian, as AccountLockMessageComposer: the sender's language is not known here and the operator's is the wrong guess.
// Never throws (IFeedbackReplyDelivery): a failed delivery is an outcome the handler turns into an error the operator sees.
internal sealed class FeedbackReplySender(
    IEmailSender email,
    IPlatformTelegramBindingRepository bindings,
    IPlatformTelegramBotSender telegram,
    IStringLocalizer<PublicResource> localizer,
    ILogger<FeedbackReplySender> logger) : IFeedbackReplyDelivery
{
    private static readonly CultureInfo Ukrainian = CultureInfo.GetCultureInfo("uk");

    public async Task<FeedbackReplyOutcome> DeliverAsync(FeedbackReplyDelivery delivery, CancellationToken cancellationToken)
    {
        try
        {
            var (subject, body) = Compose(delivery);
            return delivery.Channel switch
            {
                FeedbackReplyChannel.Email => await SendEmailAsync(delivery, subject, body, cancellationToken).ConfigureAwait(false),
                FeedbackReplyChannel.Telegram => await SendTelegramAsync(delivery, subject, body, cancellationToken).ConfigureAwait(false),
                _ => FeedbackReplyOutcome.NoChannel,
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Reply to feedback {Number} failed.", delivery.Number);
            return FeedbackReplyOutcome.Failed;
        }
    }

    private async Task<FeedbackReplyOutcome> SendEmailAsync(
        FeedbackReplyDelivery delivery, string subject, string body, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(delivery.Email))
            return FeedbackReplyOutcome.NoChannel;
        if (!email.IsConfigured)
            return FeedbackReplyOutcome.Failed;

        return await email.SendAsync(new EmailMessage(delivery.Email, subject, body), cancellationToken).ConfigureAwait(false)
            ? FeedbackReplyOutcome.Sent
            : FeedbackReplyOutcome.Failed;
    }

    private async Task<FeedbackReplyOutcome> SendTelegramAsync(
        FeedbackReplyDelivery delivery, string subject, string body, CancellationToken cancellationToken)
    {
        if (delivery.Actor is not { } actor)
            return FeedbackReplyOutcome.NoChannel;

        var active = await bindings.ListActiveByActorAsync(actor, cancellationToken).ConfigureAwait(false);
        if (active.Count == 0 || active[0].TelegramChatId is not { } chatId)
            return FeedbackReplyOutcome.NoChannel;
        if (!telegram.IsConfigured)
            return FeedbackReplyOutcome.Failed;

        return await telegram.SendAsync(chatId, $"{subject}\n\n{body}", cancellationToken).ConfigureAwait(false)
            ? FeedbackReplyOutcome.Sent
            : FeedbackReplyOutcome.Failed;
    }

    // CurrentUICulture is async-local: set for this call and restored, never left changed for the caller's next render.
    private (string Subject, string Body) Compose(FeedbackReplyDelivery delivery)
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = Ukrainian;
            return (
                localizer["Feedback.Reply.Subject", delivery.Number].Value,
                localizer["Feedback.Reply.Body", delivery.Text, delivery.Number].Value);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
