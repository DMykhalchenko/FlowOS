// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Client.Http;

public sealed class FirstPartyHttpOptions
{
    public const string SectionName = "FirstPartyClient";

    public Uri BaseAddress { get; set; } = new("https://flowos.in.ua");

    public string ClientId { get; set; } = "flowos-shell-android";

    // Retries of a request that cannot change anything (GET) on 429 and 502/503/504; the wait is the server's Retry-After, at most MaxRetryWait.
    public int MaxRetries { get; set; } = 2;

    public TimeSpan MaxRetryWait { get; set; } = TimeSpan.FromSeconds(10);
}
