// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Headers;
using FlowOS.Modules.Integrations.Application.AirAlarm;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Integrations.Infrastructure.AirAlarm;

/// <summary>
/// The primary air-alarm adapter (owner 2026-11-14): <c>alerts.in.ua</c>, polling only, ONE platform call for every region.
/// The token travels in the <c>Authorization</c> header — never in the URL, which would land in logs — and is never logged.
/// <c>If-Modified-Since</c> carries the last <c>Last-Modified</c> it was given; a <c>304</c> is «nothing changed», not a failure.
/// A refusal, a limit (<c>429</c>), a missing token or a body it cannot read is a failed read and never an empty snapshot.
/// </summary>
public sealed class AlertsInUaSource(
    IHttpClientFactory httpClients,
    IOptions<AirAlarmOptions> options,
    TimeProvider clock,
    ILogger<AlertsInUaSource> logger) : IAlarmSignalSource
{
    public const string ProviderName = "alerts.in.ua";
    public const string HttpClientName = "alerts-in-ua";
    public const string Path = "/v2/iot/active_air_raid_alerts.json";

    private DateTimeOffset? _lastModified;
    private bool _missingTokenReported;

    public string Provider => ProviderName;

    public async Task<AlarmReadResult> ReadAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value.AlertsInUa;
        if (string.IsNullOrWhiteSpace(settings.Token))
        {
            if (!_missingTokenReported)
            {
                logger.LogWarning("The alerts.in.ua token is not configured; the air-alarm source reads nothing until it is.");
                _missingTokenReported = true;
            }

            return AlarmReadResult.Failed;
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(new Uri(settings.BaseAddress), Path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.Token);
        if (_lastModified is { } since)
            request.Headers.IfModifiedSince = since;

        try
        {
            using var client = httpClients.CreateClient(HttpClientName);
            using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);

            switch (response.StatusCode)
            {
                case HttpStatusCode.NotModified:
                    return AlarmReadResult.Unchanged;
                case HttpStatusCode.OK:
                    break;
                default:
                    logger.LogWarning("alerts.in.ua answered {StatusCode}; the air-alarm state is left as it was.", (int)response.StatusCode);
                    return AlarmReadResult.Failed;
            }

            var levels = AlertsInUaRegionString.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            if (levels is null)
            {
                logger.LogWarning("alerts.in.ua returned a body that is not a region string; the air-alarm state is left as it was.");
                return AlarmReadResult.Failed;
            }

            var observed = response.Content.Headers.LastModified ?? clock.GetUtcNow();
            _lastModified = response.Content.Headers.LastModified;
            return AlarmReadResult.Of(new AlarmSnapshot(ProviderName, observed, levels));
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning("alerts.in.ua could not be reached ({Reason}); the air-alarm state is left as it was.", ex.HttpRequestError);
            return AlarmReadResult.Failed;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("alerts.in.ua timed out; the air-alarm state is left as it was.");
            return AlarmReadResult.Failed;
        }
    }
}
