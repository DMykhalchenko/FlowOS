// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.Modules.Platform.Application.PlatformAdmin.Connections;
using FlowOS.Modules.Platform.Infrastructure.Billing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Platform.Infrastructure.PlatformAdmin.Connections;

// DEC-321 (#7585 layer 4; owner 2026-12-11) — monobank is checked with the PLATFORM billing key: api/merchant/pubkey answers only to a
// valid X-Token and changes nothing. A live call each time, unlike MonobankBillingPublicKeyCache, which fetches once per rotation and is
// registered only when monobank is the selected acquirer. The token goes in the header only; a log line names the HTTP status, never it.
internal sealed class MonobankConnectionProbe : IProviderConnectionProbe
{
    public const string HttpClientName = "platform-integrations-monobank-check";

    private readonly IHttpClientFactory _clients;
    private readonly PlatformBillingOptions _options;
    private readonly ILogger<MonobankConnectionProbe> _logger;

    public MonobankConnectionProbe(IHttpClientFactory clients, IOptions<PlatformBillingOptions> options, ILogger<MonobankConnectionProbe> logger)
    {
        _clients = clients;
        _options = options.Value;
        _logger = logger;
    }

    public ConnectionCheckTarget Target => ConnectionCheckTarget.Monobank;

    public async Task<ConnectionCheckResult> ProbeAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_options.MonobankToken))
            return ConnectionCheckResult.NotConfigured;

        using var request = new HttpRequestMessage(HttpMethod.Get, "api/merchant/pubkey");
        request.Headers.Add("X-Token", _options.MonobankToken);
        try
        {
            using var response = await _clients.CreateClient(HttpClientName).SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
                return new ConnectionCheckResult(ConnectionCheckOutcome.Ok);

            _logger.LogWarning("monobank refused the connection check: HTTP {StatusCode}.", (int)response.StatusCode);
            return new ConnectionCheckResult(response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                ? ConnectionCheckOutcome.Refused
                : ConnectionCheckOutcome.Failing);
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            _logger.LogWarning("monobank connection check got no answer: {Failure}.", ex.GetType().Name);
            return new ConnectionCheckResult(ConnectionCheckOutcome.Unreachable);
        }
    }
}
