// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Domain.Events;
using FlowOS.Modules.Messenger.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Messenger.Domain.Entities;

// A studio's connected Facebook Page / Instagram professional account, for outbound
// Messenger notification delivery. Distinct from the Pattern-A StudioIntegration aggregate
// in meta-social-blueprint.md (lead-ad webhooks) — this one exists for message sending,
// even though both may eventually authorize against the same shared Meta App (DEC-064).
//
// Simplified from the blueprint's full OAuth lifecycle: no Connecting phase (the OAuth
// callback either succeeds with a usable token or it doesn't — synchronous), and no
// lead-ads-specific fields.
public sealed class MessengerPageConnection : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public Guid Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public MetaPageId PageId { get; private set; }
    public MessengerSurface Surface { get; private set; }

    /// <summary>Encrypted at rest. Never read outside the infrastructure layer, never in a domain event.</summary>
    public string PageAccessToken { get; private set; } = string.Empty;

    // #3858 — Instagram's ig.me deep link needs the account's USERNAME; MetaPageId only ever carries
    // the linked Page's numeric id, which ig.me does not accept (messenger-identity-binding.md's open
    // question #2). Null for Facebook, where the m.me link takes PageId directly and this is unused.
    public string? Username { get; private set; }

    // Meta v2 L0 (#10247) — the Page's display name, so a connection can say WHICH Page is connected. Null for a connection that predates it.
    public string? PageName { get; private set; }

    // Meta v2 L2 (#10243) — a connection made before Facebook Login for Business is a user-token grant.
    public MetaTokenGrant TokenGrant { get; private set; } = MetaTokenGrant.User;

    public MessengerPageConnectionStatus Status { get; private set; }
    public DateTimeOffset ConnectedAtUtc { get; private set; }
    public DateTimeOffset? LastHealthyAtUtc { get; private set; }
    public DateTimeOffset? DegradedSinceUtc { get; private set; }
    public string? DegradeReason { get; private set; }
    public DateTimeOffset? DisconnectedAtUtc { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core for materialization.
    private MessengerPageConnection() { }

    public static MessengerPageConnection Connect(
        TenantId tenantId,
        MetaPageId pageId,
        MessengerSurface surface,
        string pageAccessToken,
        DateTimeOffset now,
        string? username = null,
        string? pageName = null,
        MetaTokenGrant tokenGrant = MetaTokenGrant.User)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pageAccessToken);

        var connection = new MessengerPageConnection
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            PageId = pageId,
            Surface = surface,
            PageAccessToken = pageAccessToken,
            Username = username,
            PageName = pageName,
            TokenGrant = tokenGrant,
            Status = MessengerPageConnectionStatus.Connected,
            ConnectedAtUtc = now,
            LastHealthyAtUtc = now,
        };

        connection.AddEvent(new MessengerPageConnected(tenantId, pageId, surface, now));
        return connection;
    }

    // Re-authorizing an existing connection (mirrors TelegramBotConfig.Reconnect — deliberately
    // the same effect as Connect on the mutable fields, so the two cannot drift apart the way
    // Connect/Reconnect did in #3064: a field added to one must be handled in the other).
    public void Reconnect(
        string pageAccessToken, DateTimeOffset now, string? username = null, string? pageName = null, MetaTokenGrant tokenGrant = MetaTokenGrant.User)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pageAccessToken);

        PageAccessToken = pageAccessToken;
        Username = username;
        PageName = pageName;
        TokenGrant = tokenGrant;
        Status = MessengerPageConnectionStatus.Connected;
        ConnectedAtUtc = now;
        LastHealthyAtUtc = now;
        DegradedSinceUtc = null;
        DegradeReason = null;
        DisconnectedAtUtc = null;
        AddEvent(new MessengerPageConnected(TenantId, PageId, Surface, now));
    }

    public void MarkDegraded(string reason, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        if (Status == MessengerPageConnectionStatus.Disconnected)
            throw new InvalidOperationException("messenger.page_connection.already_disconnected");

        DegradeReason = reason;
        if (Status != MessengerPageConnectionStatus.Degraded)
            DegradedSinceUtc = now;

        Status = MessengerPageConnectionStatus.Degraded;
        AddEvent(new MessengerPageDegraded(TenantId, PageId, Surface, reason, now));
    }

    public void MarkHealthy(DateTimeOffset now)
    {
        if (Status == MessengerPageConnectionStatus.Disconnected)
            throw new InvalidOperationException("messenger.page_connection.already_disconnected");

        Status = MessengerPageConnectionStatus.Connected;
        LastHealthyAtUtc = now;
        DegradedSinceUtc = null;
        DegradeReason = null;
    }

    public void Disconnect(DateTimeOffset now)
    {
        if (Status == MessengerPageConnectionStatus.Disconnected)
            return;

        Status = MessengerPageConnectionStatus.Disconnected;
        PageAccessToken = string.Empty;
        DisconnectedAtUtc = now;
        AddEvent(new MessengerPageDisconnected(TenantId, PageId, Surface, now));
    }

    private void AddEvent(object @event) => _domainEvents.Add(@event);
}
