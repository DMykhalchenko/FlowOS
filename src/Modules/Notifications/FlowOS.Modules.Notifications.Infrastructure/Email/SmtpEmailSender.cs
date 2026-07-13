using System.Net;
using System.Net.Mail;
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

        using var mail = new MailMessage
        {
            From = new MailAddress(_options.FromAddress, _options.FromName),
            Subject = message.Subject,
            Body = message.Body,
            IsBodyHtml = false,
        };
        mail.To.Add(to);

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
}
