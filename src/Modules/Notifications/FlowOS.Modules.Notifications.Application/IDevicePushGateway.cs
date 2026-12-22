// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application;

// net11 3.7 (#11872): the transport of a native-shell push, the IWebPushSender of its channel. FCM and APNs need credentials the owner creates (В5/В6),
// so the host registers NullDevicePushGateway until a real one exists; nothing here knows a provider's wire format.
public interface IDevicePushGateway
{
    Task<DevicePushOutcome> SendAsync(DevicePushTarget target, DevicePushPayload payload, CancellationToken cancellationToken);

    // False when no credentials are configured: the sender then sends nothing and keeps the tokens ("we cannot send yet" is not "this could not be sent").
    bool IsConfigured { get; }
}

public enum DevicePushOutcome
{
    Sent = 0,
    Retry = 1,

    // The provider says the token is dead (uninstalled app, rotated token): the row is removed.
    TokenInvalid = 2,
}

public sealed record DevicePushTarget(DevicePushTokenProvider Provider, string Token);

// The same minimum as a Web Push (DEC-264 D22-P4): a title, a line of what happened, a link to the screen, a tag that replaces an older push about the same thing.
public sealed record DevicePushPayload(string Title, string Body, string Url, string Tag);
