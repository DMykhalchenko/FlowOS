// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Identity;

// #5147 — the transport for DEC-117's SMS reserve channel. Mirrors IEmailSender's shape deliberately:
// a provider-agnostic port so the domain/application layers never see the vendor SDK, and the same
// SendAsync/IsConfigured split — except unlike email (queued, retried by a background dispatcher), an
// OTP send is synchronous and immediate: there is no queue to retry from, so a caller that gets false
// back must surface the failure to the person now, not leave it pending.
public interface ISmsSender
{
    /// Sends one message. Returns false for a failure the caller should treat as "could not send right
    /// now" (the provider was unreachable, the request was throttled by the provider itself); throws for
    /// a permanent one (the number is not a number the provider will ever accept).
    Task<bool> SendAsync(SmsMessage message, CancellationToken cancellationToken);

    /// False when no provider credential is configured. Unlike the email dispatcher, nothing here queues
    /// on false — the caller (SendPhoneVerificationCodeHandler) throws, because an OTP door with no
    /// working provider must fail loudly rather than silently accept a code nobody will ever receive.
    bool IsConfigured { get; }
}

/// <c>To</c> is the canonical <c>AccountPhoneKey</c> value ('+' followed by digits) — the provider client
/// is responsible for whatever format its own API requires, not the caller.
public sealed record SmsMessage(string To, string Text);
