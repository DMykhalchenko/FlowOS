// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications.Letter;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Account;

// #3640 — password reset used to be wired to a NO-OP mailer that logged the link and returned success.
//
// That is worse than an unconfigured channel, and it is worth being precise about why, because the two look
// identical from the outside. An unconfigured SMTP host is a deployment gap that fixing the config repairs;
// this was a gap NO configuration could repair, because nothing on the path ever asked for a transport. A
// studio client who forgot their password could not recover their account by any means available to them,
// and the page told them a link was on its way.
//
// It goes through IEmailSender — the channel that already exists and is already exercised by the
// notification dispatcher — rather than a second transport of its own. Sent inline, not queued: the person
// is standing in front of the form waiting for it, and a reset link that arrives after the retry backoff is
// a link they have already given up on.
internal sealed class PasswordResetMailer(
    IEmailSender sender,
    IStringLocalizer<PublicResource> localizer,
    IEmailLetterComposer letters,
    ILogger<PasswordResetMailer> logger) : IPasswordResetMailer
{
    public async Task<bool> SendAsync(string email, string token, string baseUrl, CancellationToken cancellationToken)
    {
        var link = $"{baseUrl.TrimEnd('/')}/account/reset-password" +
            $"?email={Uri.EscapeDataString(email)}&token={Uri.EscapeDataString(token)}";

        if (!sender.IsConfigured)
        {
            // Loud, and at Error rather than Warning. The old mailer logged the same link at Warning and
            // returned success, so a deployment with no SMTP host looked exactly like a working one on every
            // surface an operator checks. An operator reading this line is the only remaining way a locked-out
            // client gets back in, so it has to say what is broken, not merely print a link.
            logger.LogError(
                "Password reset for {Email} was NOT emailed: no SMTP host is configured (Email:Host). " +
                "Until it is, this link is the only way this person can regain access: {Link}", email, link);
            return false;
        }

        var subject = localizer["Email.PasswordReset.Subject"].Value;
        var body = localizer["Email.PasswordReset.Body", link].Value;

        // #4124 — the КЛЮЧ letter. The link is passed separately, not left to be found in the prose: it
        // becomes the button, and the shell drops the raw-URL line from the HTML half only. The plain-text
        // alternative keeps it inline, which is what a client rendering no HTML needs.
        //
        // The CTA's words come from PublicResource because that is where this letter's copy lives; the
        // composer's own localizer reads SharedResource and cannot see them.
        // The origin is passed through rather than left to configuration. This mailer already holds one —
        // resolved by AccountEndpoints, which falls back to the request's own scheme and host — and it is
        // strictly better than what the composer can find alone: it exists even where neither config key is
        // set, and it cannot disagree with the origin `link` above was built from.
        var html = letters.Compose(
            EmailLetterMoodMap.PasswordResetKey, subject, body,
            absoluteLink: link,
            callToActionText: localizer["Email.PasswordReset.Cta"].Value,
            origin: baseUrl);

        var message = new EmailMessage(email, subject, body, html);

        try
        {
            var sent = await sender.SendAsync(message, cancellationToken).ConfigureAwait(false);
            if (!sent)
                logger.LogError("Password reset for {Email} could not be sent (transport reported a transient failure).", email);

            return sent;
        }
        catch (InvalidOperationException ex)
        {
            // The sender throws for a PERMANENT refusal — the address is not an address, or the server
            // rejected the mailbox outright. There is nothing to retry and nothing the person can do from
            // the form, so record which of the two it was instead of letting it surface as a 500.
            logger.LogError(ex, "Password reset for {Email} was refused permanently ({Reason}).", email, ex.Message);
            return false;
        }
    }
}
