// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Microsoft.Extensions.Options;
using WebPush;

namespace FlowOS.Modules.Notifications.Infrastructure.WebPush;

// IWebPushSender over web-push-csharp (#7454): it does the ECDH + HKDF + AES128GCM payload encryption to the device's keys and the VAPID JWT
// signing. This class only turns a FlowOS target+payload into the library's call and maps the push service's answer to a WebPushOutcome.
public sealed class VapidWebPushSender : IWebPushSender
{
    private readonly WebPushClient _client;
    private readonly WebPushOptions _options;

    public VapidWebPushSender(WebPushClient client, IOptions<WebPushOptions> options)
    {
        _client = client;
        _options = options.Value;
    }

    public bool IsConfigured => _options.IsConfigured;

    public async Task<WebPushOutcome> SendAsync(WebPushTarget target, WebPushPayload payload, CancellationToken cancellationToken)
    {
        // A row stored before the registration check existed, or edited past it: it can never be sent to, so it is gone, not retried.
        if (!PushEndpointPolicy.IsAcceptableEndpoint(target.Endpoint))
            return WebPushOutcome.Gone;

        var subscription = new global::WebPush.PushSubscription(target.Endpoint, target.P256dh, target.Auth);
        var vapid = new VapidDetails(_options.Subject, _options.PublicKey, _options.PrivateKey);
        var json = System.Text.Json.JsonSerializer.Serialize(new
        {
            title = payload.Title,
            body = payload.Body,
            url = payload.Url,
            tag = payload.Tag,
        });

        try
        {
            await _client.SendNotificationAsync(subscription, json, vapid, cancellationToken).ConfigureAwait(false);
            return WebPushOutcome.Sent;
        }
        catch (WebPushException ex) when (ex.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
        {
            // 404 / 410 — the subscription is gone for good. The dispatcher removes the row.
            return WebPushOutcome.Gone;
        }
        catch (PushEndpointRefusedException)
        {
            // The host resolved to a non-public address at connection time (PushConnectionGuard): refused for good, like a bad endpoint.
            return WebPushOutcome.Gone;
        }
        catch (HttpRequestException ex) when (ex.InnerException is PushEndpointRefusedException)
        {
            return WebPushOutcome.Gone;
        }
        catch (WebPushException)
        {
            // Everything else (unreachable, 429, 5xx, a transient 4xx) is a retry; the dispatcher's attempt cap stops a genuine config error
            // from looping forever, and the failure is logged there.
            return WebPushOutcome.Retry;
        }
    }
}
