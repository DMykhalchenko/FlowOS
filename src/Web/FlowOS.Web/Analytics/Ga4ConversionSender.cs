// SPDX-License-Identifier: Apache-2.0
using System.Net.Http.Json;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Analytics;

/// <summary>
/// #11962 — sends one conversion to the GA4 Measurement Protocol; it runs on the shared <c>IDeferredWork</c> queue, never in the
/// request. Best effort: a refusal or a network
/// error is logged and the conversion is dropped (Measurement Protocol answers 2xx even to a malformed event, so there is nothing to
/// retry against). The API secret is in the query string and is never logged.
/// </summary>
internal sealed class Ga4ConversionSender(
    IHttpClientFactory httpClients,
    IOptions<Ga4Options> options,
    ILogger<Ga4ConversionSender> logger)
{
    internal const string HttpClientName = "ga4-measurement-protocol";

    internal async Task SendAsync(Ga4Conversion conversion, CancellationToken ct)
    {
        var o = options.Value;
        if (!o.IsConfigured)
            return;

        var url = $"{o.Endpoint}?measurement_id={Uri.EscapeDataString(o.MeasurementId)}&api_secret={Uri.EscapeDataString(o.ApiSecret)}";
        try
        {
            using var http = httpClients.CreateClient(HttpClientName);
            using var response = await http.PostAsJsonAsync(url, Payload(conversion), ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                logger.LogWarning("GA4 Measurement Protocol refused {Event} with {Status}", conversion.Name, (int)response.StatusCode);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The type only, not the exception: a transport error's message can quote the request URL, and the URL holds the secret.
            logger.LogWarning("GA4 Measurement Protocol could not be reached for {Event}: {Error}", conversion.Name, ex.GetType().Name);
        }
    }

    // The body GA4 expects: the visitor, the ad consent they gave (so Google uses the conversion for ads only when they agreed), and
    // one event whose session_id joins the session that brought them; engagement_time_msec makes it show in Realtime.
    internal static object Payload(Ga4Conversion conversion)
    {
        var parameters = new Dictionary<string, object> { ["engagement_time_msec"] = 1 };
        if (conversion.Visitor.SessionId is { } session)
            parameters["session_id"] = session;
        foreach (var (key, value) in conversion.Parameters)
            parameters[key] = value;

        var ad = conversion.Visitor.AdConsent ? "GRANTED" : "DENIED";
        return new
        {
            client_id = conversion.Visitor.ClientId,
            consent = new { ad_user_data = ad, ad_personalization = ad },
            events = new[] { new { name = conversion.Name, @params = parameters } },
        };
    }
}
