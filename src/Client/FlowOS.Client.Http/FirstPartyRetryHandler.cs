// SPDX-License-Identifier: Apache-2.0
using System.Net;
using Microsoft.Extensions.Options;

namespace FlowOS.Client.Http;

// Retries only what cannot change anything: a GET refused with 429 or answered 502/503/504. A POST or DELETE is never repeated here, because a second booking or cancellation is a different act.
public sealed class FirstPartyRetryHandler(IOptions<FirstPartyHttpOptions> options, TimeProvider clock) : DelegatingHandler
{
    private readonly FirstPartyHttpOptions _options = options.Value;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var attempt = 0;
        while (true)
        {
            var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (request.Method != HttpMethod.Get || !IsRetryable(response.StatusCode) || attempt >= _options.MaxRetries)
                return response;

            var wait = WaitOf(response, attempt);
            response.Dispose();
            attempt++;
            await DelayAsync(wait, cancellationToken).ConfigureAwait(false);
        }
    }

    private static bool IsRetryable(HttpStatusCode status) =>
        status is HttpStatusCode.TooManyRequests or HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;

    private TimeSpan WaitOf(HttpResponseMessage response, int attempt)
    {
        var asked = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(Math.Pow(2, attempt));
        return asked > _options.MaxRetryWait ? _options.MaxRetryWait : asked;
    }

    private async Task DelayAsync(TimeSpan wait, CancellationToken cancellationToken)
    {
        if (wait > TimeSpan.Zero)
            await Task.Delay(wait, clock, cancellationToken).ConfigureAwait(false);
    }
}
