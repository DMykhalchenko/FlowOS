// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications.Letter;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Account;

// #3665 — a password-based registration created FlowOSUser with EmailConfirmed = false and nothing ever
// set it. The receiver (/account/confirm-email → HandleVerifyEmail) worked correctly; no sender ever
// generated a token or called it. Same shape as #3640's PasswordResetMailer gap: an unreachable surface,
// not a misconfigured one. Mirrors PasswordResetMailer's shape exactly — same IEmailSender channel, sent
// inline (not queued) because the person is on the confirmation-pending page waiting for it.
internal sealed class EmailConfirmationMailer(
    IEmailSender sender,
    IStringLocalizer<PublicResource> localizer,
    IEmailLetterComposer letters,
    ILogger<EmailConfirmationMailer> logger) : IEmailConfirmationMailer
{
    public async Task<bool> SendAsync(string email, string userId, string token, string baseUrl, CancellationToken cancellationToken)
    {
        var link = $"{baseUrl.TrimEnd('/')}/account/confirm-email" +
            $"?userId={Uri.EscapeDataString(userId)}&token={Uri.EscapeDataString(token)}";

        if (!sender.IsConfigured)
        {
            // Loud, at Error — same reasoning as PasswordResetMailer: an unconfigured SMTP host must not
            // look identical to a working one on every surface an operator checks.
            logger.LogError(
                "Confirmation email for {Email} was NOT sent: no SMTP host is configured (Email:Host). " +
                "The account is created and usable regardless (account CREATION is not gated on " +
                "confirmation), but #4787 refuses booking/enrollment while the address stays unverified — " +
                "fix this before the operator hears about it that way. The link is not logged: it carries a token (#12621).",
                EmailMask.Mask(email));
            return false;
        }

        var subject = localizer["Email.ConfirmEmail.Subject"].Value;
        var body = localizer["Email.ConfirmEmail.Body", link].Value;

        // #4124 — the КЛЮЧ letter, same shape as PasswordResetMailer's: the link is passed explicitly so it
        // becomes the button rather than a raw URL in the prose, and the plain-text alternative keeps it.
        // Origin passed through for the same reason as PasswordResetMailer's: the caller already resolved
        // an absolute one, and it cannot disagree with the origin `link` was built from.
        var html = letters.Compose(
            EmailLetterMoodMap.ConfirmEmailKey, subject, body,
            absoluteLink: link,
            callToActionText: localizer["Email.ConfirmEmail.Cta"].Value,
            origin: baseUrl);

        var message = new EmailMessage(email, subject, body, html);

        try
        {
            var sent = await sender.SendAsync(message, cancellationToken).ConfigureAwait(false);
            if (!sent)
                logger.LogError("Confirmation email for {Email} could not be sent (transport reported a transient failure).", EmailMask.Mask(email));

            return sent;
        }
        catch (InvalidOperationException ex)
        {
            // Permanent refusal (bad/rejected address) — nothing to retry, and registration must not fail
            // because of it: the account is real and the person is already signed in.
            logger.LogError(ex, "Confirmation email for {Email} was refused permanently ({Reason}).", EmailMask.Mask(email), ex.Message);
            return false;
        }
    }
}
