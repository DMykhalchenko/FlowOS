// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.Options;

namespace FlowOS.ClientHttp;

// Ends a request the server does not answer in time, as a failed connection (#13949). HttpClient's own timeout comes out as a cancellation, and a cancelled task is one the screens and
// Blazor ignore on purpose: the page stayed blank, with no «Повторити». A cancellation the caller asked for stays one. The body is read here too, so an answer that stops halfway is in time or fails.
public sealed class FirstPartyTimeoutHandler(IOptions<FirstPartyHttpOptions> options) : DelegatingHandler
{
    private readonly TimeSpan _timeout = options.Value.Timeout;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(_timeout);
        HttpResponseMessage? response = null;
        try
        {
            response = await base.SendAsync(request, limit.Token).ConfigureAwait(false);
            await response.Content.LoadIntoBufferAsync(limit.Token).ConfigureAwait(false);
            return response;
        }
        catch (OperationCanceledException e) when (!cancellationToken.IsCancellationRequested)
        {
            response?.Dispose();
            throw new HttpRequestException($"{request.RequestUri?.AbsolutePath} did not answer in {_timeout.TotalSeconds:0} s.", new TimeoutException(e.Message, e));
        }
        catch
        {
            response?.Dispose();
            throw;
        }
    }
}
