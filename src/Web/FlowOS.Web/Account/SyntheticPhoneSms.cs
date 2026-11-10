// SPDX-License-Identifier: Apache-2.0
using System.Collections.Concurrent;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Web.Seeding;

namespace FlowOS.Web.Account;

/// <summary>
/// #10061 — the text the stand "sent" to each synthetic number, kept so a verification pass can read the
/// code a signed-out guest would have received by phone. Latest per number; lives only as long as the process.
/// </summary>
internal sealed class SyntheticSmsOutbox
{
    private readonly ConcurrentDictionary<string, string> _latest = new(StringComparer.Ordinal);

    public void Record(string phone, string text) => _latest[phone] = text;

    public string? Latest(string phone) => _latest.GetValueOrDefault(phone);
}

/// <summary>
/// #10061 — wraps the real SMS transport on a stand where VerificationStand is enabled. A synthetic
/// <c>+999…</c> number (SeedPhones.IsSynthetic — an unassigned E.164 code that is nobody's) is never sent to
/// the provider, which would refuse it: the text is kept in <see cref="SyntheticSmsOutbox"/> and the send
/// reports success. Every other number goes to the wrapped transport untouched, so a real person is never
/// reached by this and never has a code swallowed by it.
/// </summary>
internal sealed class SyntheticPhoneSmsSender(ISmsSender inner, SyntheticSmsOutbox outbox) : ISmsSender
{
    // True even with no provider key: with the stand on, the synthetic numbers need none. A real number
    // then fails loudly at the send below instead of at the handler's guard.
    public bool IsConfigured => true;

    public Task<bool> SendAsync(SmsMessage message, CancellationToken cancellationToken)
    {
        if (!SeedPhones.IsSynthetic(message.To))
            return inner.SendAsync(message, cancellationToken);

        outbox.Record(message.To, message.Text);
        return Task.FromResult(true);
    }
}

internal sealed class StandSmsChannelAvailability : ISmsChannelAvailability
{
    public bool IsConfigured => true;
}
