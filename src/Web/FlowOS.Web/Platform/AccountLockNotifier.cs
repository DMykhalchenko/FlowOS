// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Web.Localization;
using FlowOS.Web.Pricing;
using FlowOS.Web.Telegram;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Platform;

// #5976 / DEC-141 §4 — tells the PERSON their account was locked or unlocked.
//
// Channel: the account's CONFIRMED email, else its active platform Telegram chat, else nobody — and «nobody»
// is reported, not swallowed, because the operator was promised in the sheet that they would be told. An
// UNCONFIRMED address is not a channel: it is a claim, and a Violation message carries the operator's words,
// so sending it to an address nobody proved would hand those words to a stranger.
//
// The letter is Ukrainian whatever the operator's own culture is: the person's language is not known here,
// and the operator's is the wrong guess in a way that matters — a lock message in a language the person
// cannot read is a lock nobody understood.
//
// Contract (IAccountLockNotifier): never throws. A failed delivery is an outcome, because the change it
// reports is already committed.
internal sealed class AccountLockNotifier(
    IAccountControlStore accounts,
    IEmailSender email,
    IPlatformTelegramBindingRepository bindings,
    IPlatformTelegramBotSender telegram,
    IStringLocalizer<PublicResource> localizer,
    IOptions<PricingCatalogueOptions> catalogue,
    IConfiguration configuration,
    ILogger<AccountLockNotifier> logger) : IAccountLockNotifier
{
    private static readonly CultureInfo Ukrainian = CultureInfo.GetCultureInfo("uk");

    public Task<AccountNotificationOutcome> NotifyLockedAsync(
        Guid accountId, AccountLockKind kind, string? reason, CancellationToken cancellationToken) =>
        SendAsync(accountId, cancellationToken, contact =>
        {
            // A null reason is the Compromise contract, not a gap: the neutral text carries no detail.
            var body = reason is null
                ? localizer["Notify.Lock.Neutral.Body", contact].Value
                : localizer["Notify.Lock.Violation.Body", reason, contact].Value;
            return (localizer["Notify.Lock.Subject"].Value, body);
        });

    public Task<AccountNotificationOutcome> NotifyUnlockedAsync(Guid accountId, CancellationToken cancellationToken) =>
        SendAsync(accountId, cancellationToken, _ =>
            (localizer["Notify.Unlock.Subject"].Value, localizer["Notify.Unlock.Body"].Value));

    private async Task<AccountNotificationOutcome> SendAsync(
        Guid accountId, CancellationToken cancellationToken, Func<string, (string Subject, string Body)> compose)
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = Ukrainian;

            var user = await accounts.FindAsync(accountId, cancellationToken).ConfigureAwait(false);
            if (user is null)
                return AccountNotificationOutcome.Failed;

            var (subject, body) = compose(SupportContact());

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
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    // DEC-141 §9: the email /contacts publishes; where none is configured, a pointer to that page — which is
    // anonymous, so a locked person can open it — and, with no origin configured either, the page by name.
    private string SupportContact()
    {
        var address = catalogue.Value.Merchant.Email;
        if (!string.IsNullOrWhiteSpace(address))
            return localizer["Notify.Contact", address].Value;

        var origin = configuration["Account:BaseUrl"] ?? configuration["Seo:BaseUrl"];
        return string.IsNullOrWhiteSpace(origin)
            ? localizer["Notify.Contact.Bare"].Value
            : localizer["Notify.Contact", $"{origin.TrimEnd('/')}/contacts"].Value;
    }
}
