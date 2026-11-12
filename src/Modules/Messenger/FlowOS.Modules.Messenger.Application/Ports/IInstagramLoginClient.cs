// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Messenger.Application.Ports;

// Meta v2 L1 (#10243) — Instagram API with Instagram Login (graph.instagram.com), for a teacher's own professional account. A separate
// app id and secret from the Facebook one (the Instagram product of the same Meta app). The adapter is the only place that knows a URL.
public sealed record InstagramProfile(string UserId, string Username, string? AccountType);

public interface IInstagramLoginClient
{
    /// <summary>The code→token exchange; the short-lived token is returned to the caller and never stored (L1 keeps no token).</summary>
    Task<string> ExchangeCodeAsync(string code, string redirectUri, CancellationToken cancellationToken);

    /// <summary>GET /me — the account the token belongs to: its Instagram user id, @username and account type.</summary>
    Task<InstagramProfile> GetProfileAsync(string accessToken, CancellationToken cancellationToken);
}
