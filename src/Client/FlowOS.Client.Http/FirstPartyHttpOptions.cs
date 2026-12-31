// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.ClientHttp;

public sealed class FirstPartyHttpOptions
{
    public const string SectionName = "FirstPartyClient";

    public Uri BaseAddress { get; set; } = new("https://flowos.in.ua");

    public string ClientId { get; set; } = "flowos-shell-android";

    // The registered https app link the host redirects the code to (ADR-0032); matched exactly by the server, so it is the same string in the shell's intent filter and in FirstPartyAuth:Clients.
    public Uri RedirectUri { get; set; } = new("https://flowos.in.ua/app-link/callback");

    // Retries of a request that cannot change anything (GET) on 429 and 502/503/504; the wait is the server's Retry-After, at most MaxRetryWait.
    public int MaxRetries { get; set; } = 2;

    public TimeSpan MaxRetryWait { get; set; } = TimeSpan.FromSeconds(10);

    // How long one request may take, its answer read whole.
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);
}
