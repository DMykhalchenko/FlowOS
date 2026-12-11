// SPDX-License-Identifier: Apache-2.0
using System.Net.Mail;
using FlowOS.BuildingBlocks.Application.Privacy;
using FlowOS.Modules.Notifications.Application;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Notifications.Infrastructure.Email;

// #8027 / owner decision 2026-10-18 — in front of the real sender. With the policy off it changes nothing. With it on, a letter to an allowed
// domain or an allowed mailbox goes out; every other letter is NOT sent: it is logged (recipient and subject, never the body) and settles in the
// sink. The call then reports SUCCESS, not failure: "this must not leave" is not "this could not be sent", so the dispatcher does not retry it or
// mark it failed, and signing up a real person on a stand does not break — the letter just does not leave.
//
// FAIL-CLOSED. The point of this guard is that a stand never reaches a real person through the relay it shares with production, so anything that
// is not EXACTLY ONE address this policy parsed and allowed is held back: an unparsable value, an empty one, several recipients in one field
// ("a@x, b@y"). And what goes out is the address THIS class verified, not the original string — the real sender never re-parses a value this
// policy only judged, because two parsers can disagree (SmtpEmailSender.BuildMailMessage's own comment, #4142, is about exactly that).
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
        if (!_policy.Enabled)
            return await _inner.SendAsync(message, cancellationToken).ConfigureAwait(false);

        if (TryAllow(message.To, _policy, out var verified))
            return await _inner.SendAsync(message with { To = verified }, cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            "E-mail NOT sent: the recipient policy of this stand holds it back. Recipient {Recipient}; subject {Subject}; it settles in the sink.",
            EmailMask.Mask(message.To), message.Subject);
        try
        {
            await _sink.DeliverAsync(message, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "The sink did not take a held-back letter; it is not sent either way, so nothing is retried.");
        }

        return true;
    }

    /// True, with the address THIS method parsed and checked, only when the value is exactly one well-formed address on an allowed domain or an allowed
    /// mailbox. False for everything else — including a value that is not an address at all.
    internal static bool TryAllow(string? to, EmailRecipientPolicyOptions policy, out string verified)
    {
        verified = string.Empty;
        if (string.IsNullOrWhiteSpace(to) || to.IndexOfAny([',', ';']) >= 0 || !MailAddress.TryCreate(to, out var address))
            return false;

        var allowed =
            policy.AllowedDomains.Any(d => string.Equals(d.Trim().TrimStart('@'), address.Host, StringComparison.OrdinalIgnoreCase))
            || policy.AllowedAddresses
                .Concat((policy.AllowedAddressesCsv ?? string.Empty).Split(Separators, StringSplitOptions.RemoveEmptyEntries))
                .Any(m => string.Equals(m.Trim(), address.Address, StringComparison.OrdinalIgnoreCase));
        if (!allowed)
            return false;

        verified = address.Address;
        return true;
    }
}
