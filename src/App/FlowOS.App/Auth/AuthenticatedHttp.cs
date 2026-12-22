// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.App.Auth;

// The one HttpClient that carries the person's tokens (retries outside, the token inside: FirstPartyHttpPipeline). Held in a type of its own so that no plain HttpClient is ever
// resolved from the container by mistake.
internal sealed class AuthenticatedHttp(HttpClient client)
{
    public HttpClient Client { get; } = client;
}
