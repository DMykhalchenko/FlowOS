// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Client.Http;

// What the shell holds after sign-in (ADR-0032): the one-hour access token and the rotating refresh token. The refresh token never leaves the store except to /connect/token.
public sealed record FirstPartyTokens(string AccessToken, string RefreshToken, DateTimeOffset AccessExpiresAtUtc)
{
    public override string ToString() => "FirstPartyTokens(***)";
}
