// SPDX-License-Identifier: Apache-2.0
using System.Net.Mail;
using FlowOS.Modules.Notifications.Application;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Notifications.Infrastructure.Email;

// #8027 / owner decision 2026-10-18 — in front of the real sender. With the policy off it changes nothing. With it on, a letter to an
// allowed domain or an allowed mailbox goes out; every other letter is NOT sent: it is logged (recipient and subject, never the body) and
// settles in the sink. The call then reports SUCCESS, not failure: "this must not leave" is not "this could not be sent", so the dispatcher does
// not retry it or mark it failed, and signing up a real person on a stand does not break — the letter just does not leave.
public sealed class RecipientPolicyEmailSender : IEmailSender
{
    private static readonly char[] Separators = [',', ';', ' ', '\r', '\n', '\t'];

    private readonly IEmailSender _inner;
    private readonly EmailRecipientPolicyOptions _policy;
    private readonly IEmailSink _sink;
    private readonly ILogger<RecipientPolicyEmailSender> _logger;

    public RecipientPolicyEmailSender(
        IEmailSender inner, IOptions<EmailOptions> options, IEmailSink sink, ILogger<RecipientPolicyEmailSender> logger)
    {
        _inner = inner;
        _policy = options.Value.RecipientPolicy;
        _sink = sink;
        _logger = logger;
    }

    public bool IsConfigured => _inner.IsConfigured;

    public async Task<bool> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        if (!_policy.Enabled || IsAllowed(message.To, _policy))
            return await _inner.SendAsync(message, cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            "E-mail NOT sent: the recipient policy of this stand holds it back. Recipient {Recipient}; subject {Subject}; it settles in the sink.",
            message.To, message.Subject);
        await _sink.DeliverAsync(message, cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// True when the policy lets the letter through. A value that is not an address passes on to the real sender, which refuses it as the
    /// permanent failure it is: this policy decides WHO, not whether the address is well-formed.
    internal static bool IsAllowed(string to, EmailRecipientPolicyOptions policy)
    {
        if (!MailAddress.TryCreate(to, out var address))
            return true;

        var domain = address.Host;
        if (policy.AllowedDomains.Any(d => string.Equals(d.Trim().TrimStart('@'), domain, StringComparison.OrdinalIgnoreCase)))
            return true;

        var mailboxes = policy.AllowedAddresses
            .Concat((policy.AllowedAddressesCsv ?? string.Empty).Split(Separators, StringSplitOptions.RemoveEmptyEntries));
        return mailboxes.Any(m => string.Equals(m.Trim(), address.Address, StringComparison.OrdinalIgnoreCase));
    }
}
