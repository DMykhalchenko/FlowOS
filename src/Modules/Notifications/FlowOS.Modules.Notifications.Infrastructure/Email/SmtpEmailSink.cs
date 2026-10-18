// SPDX-License-Identifier: Apache-2.0
using System.Net.Mail;
using FlowOS.Modules.Notifications.Application;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Notifications.Infrastructure.Email;

// #8027 — the sink is a plain SMTP catch-all on the stand's own network: no credentials, no TLS, nothing outside. The letter keeps
// its real recipient so the inbox of the sink shows who it was for.
public sealed class SmtpEmailSink : IEmailSink
{
    private readonly EmailOptions _options;
    private readonly ILogger<SmtpEmailSink> _logger;

    public SmtpEmailSink(IOptions<EmailOptions> options, ILogger<SmtpEmailSink> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public async Task DeliverAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var policy = _options.RecipientPolicy;
        if (string.IsNullOrWhiteSpace(policy.SinkHost))
        {
            _logger.LogWarning("The recipient policy holds a letter back but no sink host is configured: it is logged and goes nowhere else.");
            return;
        }

        try
        {
            if (!MailAddress.TryCreate(message.To, out var to))
            {
                _logger.LogWarning("The sink could not take a letter: its recipient is not an address.");
                return;
            }

            using var client = new SmtpClient(policy.SinkHost, policy.SinkPort) { EnableSsl = false };
            using var mail = SmtpEmailSender.BuildMailMessage(
                message, to, new MailAddress(_options.FromAddress, SmtpEmailSender.DisplayNameFor(message, _options)));
            await client.SendMailAsync(mail, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "The sink did not take a held-back letter; it is not sent either way, so nothing is retried.");
        }
    }
}
