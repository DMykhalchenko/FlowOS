// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using FlowOS.Modules.Notifications.Application;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Notifications.Infrastructure.Email;

public sealed class EmailOptions
{
    public const string SectionName = "Email";

    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public bool UseSsl { get; set; } = true;
    public string? User { get; set; }
    public string? Password { get; set; }
    public string FromAddress { get; set; } = "no-reply@flowos.ua";
    public string FromName { get; set; } = "FlowOS";

    /// The mailbox an answer lands in, for the letters whose only action is to answer (#4142). There is no
    /// default and there must not be one: `FromAddress` is `no-reply@`, so a fabricated Reply-To would be
    /// the same broken promise one header lower. Unset ⇒ no header, and the copy that asks for a reply is
    /// not used either.
    public string? ReplyToAddress { get; set; }

    /// #8027 — who this stand may write to. Off by default (production sends to everybody); staging switches it on.
    public EmailRecipientPolicyOptions RecipientPolicy { get; set; } = new();
}

// #1967 — SMTP, because it is the one transport every provider speaks.
//
// Choosing a vendor SDK (SendGrid, Postmark, SES) would have meant choosing a vendor, which is the owner's
// call and not a prerequisite for the channel existing. SMTP works with all of them and with a local sink, so
// this can be — and was — verified end to end without a single production credential.
public sealed class SmtpEmailSender : IEmailSender
{
    private readonly EmailOptions _options;
    private readonly ILogger<SmtpEmailSender> _logger;

    public SmtpEmailSender(IOptions<EmailOptions> options, ILogger<SmtpEmailSender> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_options.Host);

    public async Task<bool> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        if (!IsConfigured)
            return false;

        // A malformed address is PERMANENT: retrying it is a loop with no end. Everything else — an
        // unreachable host, a busy mailbox — is transient and the dispatcher will come back to it.
        MailAddress to;
        try
        {
            to = new MailAddress(message.To);
        }
        catch (FormatException ex)
        {
            throw new InvalidOperationException("notification.email_address_invalid", ex);
        }

        using var client = new SmtpClient(_options.Host, _options.Port)
        {
            EnableSsl = _options.UseSsl,
            Credentials = string.IsNullOrWhiteSpace(_options.User)
                ? null
                : new NetworkCredential(_options.User, _options.Password),
        };

        using var mail = BuildMailMessage(message, to, new MailAddress(_options.FromAddress, DisplayNameFor(message, _options)));

        try
        {
            await client.SendMailAsync(mail, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (SmtpException ex)
        {
            // Transient by default: the dispatcher retries, and gives up after its own max-retry count. The
            // one case we do NOT retry is a mailbox the server refuses outright.
            if (ex.StatusCode is SmtpStatusCode.MailboxNameNotAllowed or SmtpStatusCode.MailboxUnavailable)
                throw new InvalidOperationException("notification.email_mailbox_rejected", ex);

            _logger.LogWarning(ex, "SMTP send failed (transient); the dispatcher will retry.");
            return false;
        }
    }

    // Split out from SendAsync because everything ABOVE the wire is testable and the send itself is not:
    // asserting the alternative-part layout otherwise costs a live SMTP server.
    //
    // The two bodies go on as AlternateViews rather than Body + IsBodyHtml, which can express only one of
    // them. ORDER IS THE CONTRACT, not a formatting choice: RFC 2046 §5.1.4 has the client pick the LAST
    // part it can render, so plain text goes first and HTML second. Reversed, every HTML-capable client
    // shows the plain-text fallback and the shell is never seen.
    // D42-K-E2 — the display name of a message sent in someone's name, else the platform's configured one. Control and bidirectional-control characters are
    // removed (a name is user-entered data headed for a header, and MailAddress is the last line of defence, not the first); a name that is empty after
    // that falls back.
    internal static string DisplayNameFor(EmailMessage message, EmailOptions options) =>
        EmailSenderName.Clean(message.FromName) ?? options.FromName;

    internal static MailMessage BuildMailMessage(EmailMessage message, MailAddress to, MailAddress from)
    {
        // Parsed BEFORE the message is allocated: a throw after `new MailMessage` leaks it, because the
        // caller's `using` has nothing to bind yet. A malformed value is a permanent failure named after
        // itself rather than a silently dropped header — the header is what makes an ASKED-FOR reply
        // reachable, so dropping it quietly would ship the exact promise-without-a-mailbox it closes.
        // Callers inside this repo never reach the throw: `EmailLetterReplyTo` declines an unparseable
        // configured address and falls the copy back with it, because losing a refusal letter permanently
        // is worse than sending it without the affordance.
        //
        // ONE address, decided here rather than inherited: `MailAddress.TryCreate` answers differently for
        // `a@b.c, d@e.f` on different runtimes (rejected on one host, accepted on another — it cost a red
        // CI on #4142), so a list is refused explicitly and the verdict is the same everywhere.
        var replyTo = default(MailAddress?);
        if (!string.IsNullOrWhiteSpace(message.ReplyTo)
            && (message.ReplyTo.Contains(',', StringComparison.Ordinal)
                || message.ReplyTo.Contains(';', StringComparison.Ordinal)
                || !MailAddress.TryCreate(message.ReplyTo, out replyTo)))
        {
            throw new InvalidOperationException("notification.email_reply_to_invalid");
        }

        var mail = new MailMessage { From = from, Subject = message.Subject };
        mail.To.Add(to);

        // On the envelope, not in either branch below: a single-part message returns early, so a Reply-To
        // added past that point would ship on HTML mail and be silently absent from plain text.
        if (replyTo is not null)
            mail.ReplyToList.Add(replyTo);

        if (string.IsNullOrWhiteSpace(message.HtmlBody))
        {
            // No alternatives to choose between — a single-part text/plain message, as before.
            mail.Body = message.Body;
            mail.IsBodyHtml = false;
            return mail;
        }

        // The plain part is a REQUIREMENT of the HTML one, not a courtesy: a text-only client, a screen
        // reader, and a spam filter scoring the message all read this part, and an empty one ships without
        // an error anywhere. EmailMessage says so in prose; without this line nothing enforces it.
        if (string.IsNullOrWhiteSpace(message.Body))
            throw new InvalidOperationException("notification.email_plaintext_required");

        mail.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(message.Body, null, MediaTypeNames.Text.Plain));
        mail.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(message.HtmlBody, null, MediaTypeNames.Text.Html));
        return mail;
    }
}
