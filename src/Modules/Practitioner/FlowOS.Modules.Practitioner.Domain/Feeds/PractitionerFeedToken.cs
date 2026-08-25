// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Events;

namespace FlowOS.Modules.Practitioner.Domain.Feeds;

// Platform-scoped (IPlatformOwned, no TenantId) per integration-ownership-blueprint.md: the practitioner's
// public calendar feed follows them across every studio, mirroring PractitionerIntegration's placement in
// PractitionerDbContext rather than a separate PlatformDbContext (see that aggregate's own header comment).
// One record per (ActorId, Kind) — enforced by PractitionerFeedTokenConfiguration's unique index.
public sealed class PractitionerFeedToken : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public PractitionerFeedTokenId Id { get; private set; }
    public PlatformActorId ActorId { get; private set; }
    public FeedKind Kind { get; private set; }
    public FeedTokenValue TokenValue { get; private set; }
    public DateTimeOffset IssuedAt { get; private set; }
    public DateTimeOffset? RotatedAt { get; private set; }
    public DateTimeOffset? DisabledAt { get; private set; }

    public bool IsActive => DisabledAt is null;

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core for materialization.
    private PractitionerFeedToken() { }

    private PractitionerFeedToken(PractitionerFeedTokenId id, PlatformActorId actorId, FeedKind kind, FeedTokenValue tokenValue, DateTimeOffset now)
    {
        Id = id;
        ActorId = actorId;
        Kind = kind;
        TokenValue = tokenValue;
        IssuedAt = now;
    }

    // First-enable path: no existing row for (actorId, kind). A caller that finds an existing DISABLED
    // row must call Reactivate on it instead — Issue always allocates a new identity.
    public static PractitionerFeedToken Issue(PlatformActorId actorId, FeedKind kind, FeedTokenValue tokenValue, DateTimeOffset now)
    {
        var token = new PractitionerFeedToken(PractitionerFeedTokenId.New(), actorId, kind, tokenValue, now);
        token.AddDomainEvent(new PractitionerFeedTokenIssued(actorId, token.Id, kind, now));
        return token;
    }

    // Re-enable path: reuses the disabled row's identity rather than accumulating a dead row per
    // actor+kind every time a practitioner disables and re-enables the feed.
    public void Reactivate(FeedTokenValue tokenValue, DateTimeOffset now)
    {
        if (IsActive)
            throw new InvalidOperationException("practitioner_feed_token.already_active");

        TokenValue = tokenValue;
        DisabledAt = null;
        RotatedAt = now;

        AddDomainEvent(new PractitionerFeedTokenIssued(ActorId, Id, Kind, now));
    }

    // Overwrites TokenValue in place — the prior raw string stops resolving the instant this commits,
    // because the feed-fetch lookup matches on the current column value. No separate revoke step exists.
    public void Rotate(FeedTokenValue tokenValue, DateTimeOffset now)
    {
        if (!IsActive)
            throw new InvalidOperationException("practitioner_feed_token.cannot_rotate_disabled");

        TokenValue = tokenValue;
        RotatedAt = now;

        AddDomainEvent(new PractitionerFeedTokenRotated(ActorId, Id, Kind, now));
    }

    // Idempotent: disabling an already-disabled token is a no-op, not an error — the command that must
    // 404 is the feed FETCH, not a repeated Disable call.
    public void Disable(DateTimeOffset now)
    {
        if (!IsActive)
            return;

        DisabledAt = now;

        AddDomainEvent(new PractitionerFeedTokenDisabled(ActorId, Id, Kind, now));
    }

    private void AddDomainEvent(object domainEvent) => _domainEvents.Add(domainEvent);
}
