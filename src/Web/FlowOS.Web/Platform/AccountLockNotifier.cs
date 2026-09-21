// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Web.Telegram;

namespace FlowOS.Web.Platform;

// #5976 / DEC-141 §4 — tells the PERSON their account was locked or unlocked.
//
// Channel: the account's CONFIRMED email, else its active platform Telegram chat, else nobody — and «nobody»
// is reported, not swallowed, because the operator was promised in the sheet that they would be told. An
// UNCONFIRMED address is not a channel: it is a claim, and a Violation message carries the operator's words,
// so sending it to an address nobody proved would hand those words to a stranger.
//
// The words come from AccountLockMessageComposer, which the confirmation sheet also uses for its preview.
//
// Contract (IAccountLockNotifier): never throws. A failed delivery is an outcome, because the change it
// reports is already committed.
internal sealed class AccountLockNotifier(
    IAccountControlStore accounts,
    IEmailSender email,
    IPlatformTelegramBindingRepository bindings,
    IPlatformTelegramBotSender telegram,
    AccountLockMessageComposer messages,
    ILogger<AccountLockNotifier> logger) : IAccountLockNotifier
{
    public Task<AccountNotificationOutcome> NotifyLockedAsync(
        Guid accountId, AccountLockKind kind, string? reason, CancellationToken cancellationToken) =>
        SendAsync(accountId, messages.Locked(kind, reason), cancellationToken);

    public Task<AccountNotificationOutcome> NotifyUnlockedAsync(Guid accountId, CancellationToken cancellationToken) =>
        SendAsync(accountId, messages.Unlocked(), cancellationToken);

    private async Task<AccountNotificationOutcome> SendAsync(
        Guid accountId, (string Subject, string Body) message, CancellationToken cancellationToken)
    {
        var (subject, body) = message;
        try
        {
            var user = await accounts.FindAsync(accountId, cancellationToken).ConfigureAwait(false);
            if (user is null)
                return AccountNotificationOutcome.Failed;

            if (user.EmailConfirmed && !string.IsNullOrWhiteSpace(user.Email) && email.IsConfigured)
            {
                var sent = await email.SendAsync(new EmailMessage(user.Email, subject, body), cancellationToken).ConfigureAwait(false);
                if (sent)
                    return AccountNotificationOutcome.Sent;
                logger.LogError("Account-lock notice for {AccountId} could not be emailed (transient failure).", accountId);
            }

            var active = await bindings.ListActiveByActorAsync(PlatformActorId.From(accountId), cancellationToken).ConfigureAwait(false);
            if (active.Count > 0 && active[0].TelegramChatId is { } chatId && telegram.IsConfigured)
            {
                return await telegram.SendAsync(chatId, $"{subject}\n\n{body}", cancellationToken).ConfigureAwait(false)
                    ? AccountNotificationOutcome.Sent
                    : AccountNotificationOutcome.Failed;
            }

            // Nothing was tried when no channel exists; something was tried and missed when the email path
            // ran and returned false with no Telegram to fall to. Only the first is «no channel».
            return user.EmailConfirmed && !string.IsNullOrWhiteSpace(user.Email)
                ? AccountNotificationOutcome.Failed
                : AccountNotificationOutcome.NoChannel;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Account-lock notice for {AccountId} failed.", accountId);
            return AccountNotificationOutcome.Failed;
        }
    }
}
