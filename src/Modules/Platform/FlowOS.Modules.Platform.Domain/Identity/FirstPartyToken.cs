// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Domain.Identity;

// ADR-0032 §3-4: one row per issued token, looked up by hash on every request so that revoking a session fails the very next call. Platform-owned:
// the token belongs to a person, never to a tenant.
public sealed class FirstPartyToken : IPlatformOwned
{
    public Guid Id { get; private set; }
    public PlatformActorId ActorId { get; private set; }
    public Guid SessionId { get; private set; }
    public FirstPartyTokenKind Kind { get; private set; }
    public string Hash { get; private set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? RotatedAt { get; private set; }

    private FirstPartyToken() { }

    internal static (FirstPartyToken Token, string Value) Issue(
        PlatformActorId actorId, Guid sessionId, FirstPartyTokenKind kind, DateTimeOffset now)
    {
        var access = kind == FirstPartyTokenKind.Access;
        var secret = FirstPartySecret.New(access ? FirstPartySecret.AccessPrefix : FirstPartySecret.RefreshPrefix);
        var token = new FirstPartyToken
        {
            Id = Guid.NewGuid(),
            ActorId = actorId,
            SessionId = sessionId,
            Kind = kind,
            Hash = secret.Hash,
            ExpiresAt = now + (access ? DeviceSession.AccessLifetime : DeviceSession.RefreshLifetime),
        };
        return (token, secret.Value);
    }

    public bool IsUsableAt(DateTimeOffset now) => RotatedAt is null && now < ExpiresAt;

    internal void MarkRotated(DateTimeOffset now) => RotatedAt = now;
}
