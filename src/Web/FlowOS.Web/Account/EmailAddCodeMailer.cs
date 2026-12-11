// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Account;

// DEC-432 ruling B (#12166) — sent inline, through the one IEmailSender, like the password-reset and phone-claim letters: the person is waiting
// on the code step. A plain-text letter: it carries a code to type, not a link to press, so the branded shell's one button has nothing to hold.
// Unlike those letters it never logs the code when no transport is configured — the code alone proves the address, so a log line would hand
// it to whoever reads the logs.
internal sealed class EmailAddCodeMailer(
    IEmailSender sender,
    IStringLocalizer<PublicResource> localizer,
    ILogger<EmailAddCodeMailer> logger) : IEmailAddCodeMailer
{
    public async Task<bool> SendAsync(string email, string code, CancellationToken cancellationToken)
    {
        if (!sender.IsConfigured)
        {
            logger.LogError("An e-mail add code for {Email} was NOT sent: no SMTP host is configured (Email:Host).", EmailMask.Mask(email));
            return false;
        }

        var subject = localizer["Email.EmailAddCode.Subject"].Value;
        var body = localizer["Email.EmailAddCode.Body", code].Value;

        try
        {
            var sent = await sender.SendAsync(new EmailMessage(email, subject, body, null), cancellationToken).ConfigureAwait(false);
            if (!sent)
                logger.LogError("An e-mail add code for {Email} could not be sent (transport reported a transient failure).", EmailMask.Mask(email));

            return sent;
        }
        catch (InvalidOperationException ex)
        {
            logger.LogError(ex, "An e-mail add code for {Email} was refused permanently ({Reason}).", EmailMask.Mask(email), ex.Message);
            return false;
        }
    }
}
