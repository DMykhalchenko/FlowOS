// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Application;

// The WebPush transport, the IEmailSender of its channel (#7454). The encryption to the device's keys and the VAPID signing live in the
// concrete sender; the dispatcher only hands it a target and a payload and reads the outcome.
public interface IWebPushSender
{
    // Sends one encrypted payload to one device. The outcome tells the dispatcher what to do, and it is the whole reason this is not a bare
    // Task: a push service answers 404/410 when the subscription is gone, and that is neither a retry nor a plain failure — the row must be
    // DELETED. See WebPushOutcome.
    Task<WebPushOutcome> SendAsync(WebPushTarget target, WebPushPayload payload, CancellationToken cancellationToken);

    // False when no VAPID keys are configured. The dispatcher then leaves the queue pending rather than failing it — "we cannot send yet" is
    // not "this could not be sent" (the IEmailSender.IsConfigured contract).
    bool IsConfigured { get; }
}

// What the push service said, mapped to what the dispatcher must do.
public enum WebPushOutcome
{
    // Delivered (2xx). Mark the notification Sent.
    Sent = 0,

    // A transient failure (the service was unreachable, 429/5xx). Leave it to retry.
    Retry = 1,

    // 404 or 410 — the subscription no longer exists. Mark the notification failed-without-retry AND remove the subscription row.
    Gone = 2,
}

// One device's transport identity, as the Push API gave the browser.
public sealed record WebPushTarget(string Endpoint, string P256dh, string Auth);

// The minimum a push carries (DEC-264 D22-P4): a title, a line of what happened, a link to the screen, and a tag so a newer notification about
// the same thing REPLACES the old one. No names of other people.
public sealed record WebPushPayload(string Title, string Body, string Url, string Tag);
