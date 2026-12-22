// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Domain.Identity;

// ADR-0032 §4-5 — what a person's native shell holds: one session per device, owning the tokens issued to it. Platform-owned (IPlatformOwned):
// a person has no tenant (DEC-011), and the shell is FlowOS's own client, not an installed third-party app, so ApiToken's tenant and installation
// do not fit.
//
// What ends it is the account's SECURITY STAMP, the one mechanism that already ends a web session: the stamp at the moment of the grant is kept here,
// and a refresh or an access check against a different stamp revokes the session. A password change, «sign out everywhere», an operator lock and the
// release of an account all rotate the stamp, so none of them needs a rule of its own here.
public sealed class DeviceSession : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public static readonly TimeSpan AccessLifetime = TimeSpan.FromHours(1);
    public static readonly TimeSpan RefreshLifetime = TimeSpan.FromDays(30);

    public const int MaxLabelLength = 128;
    public const int MaxClientIdLength = 64;

    public Guid Id { get; private set; }
    public PlatformActorId ActorId { get; private set; }
    public string ClientId { get; private set; } = string.Empty;
    public string DeviceHash { get; private set; } = string.Empty;
    public string Label { get; private set; } = string.Empty;
    public string SecurityStamp { get; private set; } = string.Empty;
    public DateTimeOffset GrantedAt { get; private set; }
    public DateTimeOffset LastUsedAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public DeviceSessionRevokeReason? RevokeReason { get; private set; }

    public bool IsRevoked => RevokedAt is not null;

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();
    public void ClearDomainEvents() => _domainEvents.Clear();

    private DeviceSession() { }

    // deviceId: the random id the shell makes once and keeps in secure storage; only its hash is stored, as for a known device.
    public static (DeviceSession Session, FirstPartyTokenPair Tokens) Grant(
        PlatformActorId actorId, string clientId, string deviceId, string label, string securityStamp, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clientId);
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(securityStamp);

        var session = new DeviceSession
        {
            Id = Guid.NewGuid(),
            ActorId = actorId,
            ClientId = clientId.Length > MaxClientIdLength ? clientId[..MaxClientIdLength] : clientId,
            DeviceHash = FirstPartySecret.HashOf(deviceId),
            Label = Clamp(label),
            SecurityStamp = securityStamp,
            GrantedAt = now,
            LastUsedAt = now,
        };
        return (session, session.IssuePair(now));
    }

    // The refresh grant: the presented token is spent and a new pair issued. A refresh token that was already spent is taken as stolen and the
    // whole session ends (ADR-0028 §2, the family rule). The caller persists the session and, when a pair comes back, the two new rows.
    public (FirstPartyTokenCheck Check, FirstPartyTokenPair? Tokens) Refresh(
        FirstPartyToken presented, string currentSecurityStamp, DateTimeOffset now)
    {
        if (presented.Kind != FirstPartyTokenKind.Refresh)
            throw new ArgumentException("A refresh token was expected.", nameof(presented));

        var common = CheckCommon(presented, currentSecurityStamp, now);
        if (common is not FirstPartyTokenCheck.Valid)
            return (common, null);

        if (presented.RotatedAt is not null)
        {
            Revoke(DeviceSessionRevokeReason.RefreshReused, now);
            return (FirstPartyTokenCheck.Reused, null);
        }

        if (now >= presented.ExpiresAt)
            return (FirstPartyTokenCheck.Expired, null);

        presented.MarkRotated(now);
        LastUsedAt = now;
        return (FirstPartyTokenCheck.Valid, IssuePair(now));
    }

    // Every request: the access token must be live, and so must the session and its stamp.
    public FirstPartyTokenCheck CheckAccess(FirstPartyToken presented, string currentSecurityStamp, DateTimeOffset now)
    {
        if (presented.Kind != FirstPartyTokenKind.Access)
            throw new ArgumentException("An access token was expected.", nameof(presented));

        var common = CheckCommon(presented, currentSecurityStamp, now);
        if (common is not FirstPartyTokenCheck.Valid)
            return common;

        if (!presented.IsUsableAt(now))
            return FirstPartyTokenCheck.Expired;

        LastUsedAt = now;
        return FirstPartyTokenCheck.Valid;
    }

    // Sign-out in the shell, the person ending one device from «My devices», or the server ending it. Idempotent: a second call keeps the first reason.
    public void Revoke(DeviceSessionRevokeReason reason, DateTimeOffset now)
    {
        if (IsRevoked)
            return;

        RevokedAt = now;
        RevokeReason = reason;
        _domainEvents.Add(new DeviceSessionRevoked(ActorId, Id, reason, now));
    }

    private FirstPartyTokenCheck CheckCommon(FirstPartyToken presented, string currentSecurityStamp, DateTimeOffset now)
    {
        if (presented.SessionId != Id || presented.ActorId != ActorId)
            throw new ArgumentException("The token belongs to another session.", nameof(presented));

        if (IsRevoked)
            return FirstPartyTokenCheck.Revoked;

        if (!string.Equals(SecurityStamp, currentSecurityStamp, StringComparison.Ordinal))
        {
            Revoke(DeviceSessionRevokeReason.SecurityStampChanged, now);
            return FirstPartyTokenCheck.StampChanged;
        }

        return FirstPartyTokenCheck.Valid;
    }

    private FirstPartyTokenPair IssuePair(DateTimeOffset now)
    {
        var (access, accessValue) = FirstPartyToken.Issue(ActorId, Id, FirstPartyTokenKind.Access, now);
        var (refresh, refreshValue) = FirstPartyToken.Issue(ActorId, Id, FirstPartyTokenKind.Refresh, now);
        return new FirstPartyTokenPair(access, accessValue, refresh, refreshValue);
    }

    private static string Clamp(string label)
    {
        var trimmed = label?.Trim() ?? string.Empty;
        return trimmed.Length > MaxLabelLength ? trimmed[..MaxLabelLength] : trimmed;
    }
}
