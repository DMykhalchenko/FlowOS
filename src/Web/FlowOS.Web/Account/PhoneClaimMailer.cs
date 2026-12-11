// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications.Letter;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Account;

// DEC-365 (#7378) — the letter that lets the owner of an email-keyed account decide about a number somebody proved. Shaped like the password-reset
// letter, for the same reasons: sent inline (the person is waiting on the other screen), through the one IEmailSender, and loud when no transport is
// configured — a deployment without SMTP must not look like a working one, because the person at the door has been told a letter is on its way.
internal sealed class PhoneClaimMailer(
    IEmailSender sender,
    IStringLocalizer<PublicResource> localizer,
    IEmailLetterComposer letters,
    ILogger<PhoneClaimMailer> logger) : IPhoneClaimMailer
{
    public async Task<bool> SendAsync(
        string email, string maskedPhone, string yesLink, string noLink, string baseUrl, CancellationToken cancellationToken)
    {
        if (!sender.IsConfigured)
        {
            logger.LogError(
                "A phone claim letter for {Email} was NOT sent: no SMTP host is configured (Email:Host). The links are not logged: they carry the claim token (#12621).",
                EmailMask.Mask(email));
            return false;
        }

        var subject = localizer["Email.PhoneClaim.Subject"].Value;
        var body = localizer["Email.PhoneClaim.Body", maskedPhone, yesLink, noLink].Value;

        // КЛЮЧ: the first link is the button; the second stays a line of the prose (the shell carries one button) and is made a real anchor below, because
        // a raw URL in an HTML part is only a link in the clients that choose to make it one.
        var html = letters.Compose(
            EmailLetterMoodMap.PhoneClaimKey, subject, body,
            absoluteLink: yesLink,
            callToActionText: localizer["Email.PhoneClaim.Cta"].Value,
            origin: baseUrl);

        if (html is not null)
        {
            var escaped = System.Net.WebUtility.HtmlEncode(noLink);
            html = html.Replace(escaped, $"<a href=\"{escaped}\">{escaped}</a>", StringComparison.Ordinal);
        }

        try
        {
            var sent = await sender.SendAsync(new EmailMessage(email, subject, body, html), cancellationToken).ConfigureAwait(false);
            if (!sent)
                logger.LogError("A phone claim letter for {Email} could not be sent (transport reported a transient failure).", EmailMask.Mask(email));

            return sent;
        }
        catch (InvalidOperationException ex)
        {
            logger.LogError(ex, "A phone claim letter for {Email} was refused permanently ({Reason}).", EmailMask.Mask(email), ex.Message);
            return false;
        }
    }
}
