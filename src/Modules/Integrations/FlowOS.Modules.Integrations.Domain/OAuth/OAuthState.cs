// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Domain.OAuth;

public sealed record OAuthState(string Value, DateTimeOffset ExpiresAt)
{
    public static OAuthState Generate(TimeSpan ttl)
        => new(Guid.NewGuid().ToString("N"), DateTimeOffset.UtcNow.Add(ttl));

    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt;
}
