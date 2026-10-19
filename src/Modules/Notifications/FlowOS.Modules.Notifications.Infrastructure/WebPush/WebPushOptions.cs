// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Infrastructure.WebPush;

// The VAPID identity of this server, read from configuration (the EmailOptions pattern). Absent keys mean the channel is not configured and
// the dispatcher leaves its queue pending rather than failing it. Generate a pair once with WebPush.VapidHelper.GenerateVapidKeys().
public sealed class WebPushOptions
{
    public const string SectionName = "WebPush";

    // A `mailto:` or an `https://` URL identifying this application to the push service (the VAPID "subject").
    public string? Subject { get; set; }

    // The VAPID key pair, base64url. The public key is also what the browser subscribes with (handed to the service worker, #7455).
    public string? PublicKey { get; set; }
    public string? PrivateKey { get; set; }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Subject) && !string.IsNullOrWhiteSpace(PublicKey) && !string.IsNullOrWhiteSpace(PrivateKey);
}
