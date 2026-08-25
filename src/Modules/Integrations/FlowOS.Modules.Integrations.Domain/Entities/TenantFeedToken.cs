// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Events;
using FlowOS.Modules.Integrations.Domain.ValueObjects;

namespace FlowOS.Modules.Integrations.Domain.Entities;

// Tenant-scoped counterpart to PractitionerFeedToken (Practitioner module, IPlatformOwned) per
// integration-ownership-blueprint.md: the studio's public calendar feed belongs to the studio's
// operational context, not to any individual practitioner. Distinct from TenantIntegration
// (INV-INT-001..006) — no OAuth state machine, no credentials, no external provider.
public sealed class TenantFeedToken : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public TenantFeedTokenId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public FeedKind Kind { get; private set; }
    public FeedTokenValue TokenValue { get; private set; }
    public DateTimeOffset IssuedAt { get; private set; }
    public DateTimeOffset? RotatedAt { get; private set; }
    public DateTimeOffset? DisabledAt { get; private set; }

    public bool IsActive => DisabledAt is null;

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    private TenantFeedToken() { } // for EF Core materialisation

    private TenantFeedToken(TenantFeedTokenId id, TenantId tenantId, FeedKind kind, FeedTokenValue tokenValue, DateTimeOffset now)
    {
        Id = id;
        TenantId = tenantId;
        Kind = kind;
        TokenValue = tokenValue;
        IssuedAt = now;
    }

    // First-enable path: no existing row for (tenantId, kind). A caller that finds an existing DISABLED
    // row must call Reactivate on it instead — Issue always allocates a new identity.
    public static TenantFeedToken Issue(TenantId tenantId, FeedKind kind, FeedTokenValue tokenValue, DateTimeOffset now)
    {
        var token = new TenantFeedToken(TenantFeedTokenId.New(), tenantId, kind, tokenValue, now);
        token.AddDomainEvent(new TenantFeedTokenIssued(tenantId, token.Id, kind, now));
        return token;
    }

    // Re-enable path: reuses the disabled row's identity rather than accumulating a dead row per
    // tenant+kind every time a studio admin disables and re-enables the feed.
    public void Reactivate(FeedTokenValue tokenValue, DateTimeOffset now)
    {
        if (IsActive)
            throw new InvalidOperationException("tenant_feed_token.already_active");

        TokenValue = tokenValue;
        DisabledAt = null;
        RotatedAt = now;

        AddDomainEvent(new TenantFeedTokenIssued(TenantId, Id, Kind, now));
    }

    // Overwrites TokenValue in place — the prior raw string stops resolving the instant this commits,
    // because the feed-fetch lookup matches on the current column value. No separate revoke step exists.
    public void Rotate(FeedTokenValue tokenValue, DateTimeOffset now)
    {
        if (!IsActive)
            throw new InvalidOperationException("tenant_feed_token.cannot_rotate_disabled");

        TokenValue = tokenValue;
        RotatedAt = now;

        AddDomainEvent(new TenantFeedTokenRotated(TenantId, Id, Kind, now));
    }

    // Idempotent: disabling an already-disabled token is a no-op, not an error — the command that must
    // 404 is the feed FETCH, not a repeated Disable call.
    public void Disable(DateTimeOffset now)
    {
        if (!IsActive)
            return;

        DisabledAt = now;

        AddDomainEvent(new TenantFeedTokenDisabled(TenantId, Id, Kind, now));
    }

    private void AddDomainEvent(object domainEvent) => _domainEvents.Add(domainEvent);
}
