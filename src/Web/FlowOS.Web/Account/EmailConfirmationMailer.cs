using FlowOS.Modules.Notifications.Application;
using FlowOS.Web.Localization;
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
                "The account is created and usable regardless (registration is not gated on confirmation), " +
                "but the address stays unverified until this is fixed: {Link}", email, link);
            return false;
        }

        var message = new EmailMessage(
            email,
            localizer["Email.ConfirmEmail.Subject"],
            localizer["Email.ConfirmEmail.Body", link]);

        try
        {
            var sent = await sender.SendAsync(message, cancellationToken).ConfigureAwait(false);
            if (!sent)
                logger.LogError("Confirmation email for {Email} could not be sent (transport reported a transient failure).", email);

            return sent;
        }
        catch (InvalidOperationException ex)
        {
            // Permanent refusal (bad/rejected address) — nothing to retry, and registration must not fail
            // because of it: the account is real and the person is already signed in.
            logger.LogError(ex, "Confirmation email for {Email} was refused permanently ({Reason}).", email, ex.Message);
            return false;
        }
    }
}
