// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.Options;

namespace FlowOS.ClientHttp;

// The one way the host builds its HttpClient: retries outside, the token inside, so a repeated GET carries whatever token the first attempt left in the store. The timeout is the
// innermost: each request has its own, the renewal of the token included, and the waits between retries are not counted. The inner handler is the platform's own (the shell passes its native one); this assembly never names it.
public static class FirstPartyHttpPipeline
{
    public static HttpClient Create(IFirstPartyTokenStore store, FirstPartyHttpOptions options, TimeProvider clock, HttpMessageHandler inner)
    {
        var settings = Options.Create(options);
        var token = new FirstPartyTokenHandler(store, settings, clock) { InnerHandler = new FirstPartyTimeoutHandler(settings) { InnerHandler = inner } };
        var retry = new FirstPartyRetryHandler(settings, clock) { InnerHandler = token };
        return new HttpClient(retry) { BaseAddress = options.BaseAddress, Timeout = Timeout.InfiniteTimeSpan };
    }
}
