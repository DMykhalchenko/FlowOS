// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Integrations.Domain.Zoom;

// A person's own Zoom account (DEC-364, zoom-integration.md §3.1): platform-scoped, never tenant-owned, so a
// teacher without a studio connects it the same way and it follows them across every space. One row per
// person, enforced by a unique index. The tokens are ciphertext produced by the Application layer; the
// aggregate never sees them in the clear and never puts them on an event.
public sealed class ZoomConnection : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public ZoomConnectionId Id { get; private set; }
    public PlatformActorId ActorId { get; private set; }
    public ZoomConnectionStatus Status { get; private set; }

    // Zoom's own id of the person's account; informational, the API is always called with "me".
    public string ZoomUserId { get; private set; } = string.Empty;

    public ZoomPlan Plan { get; private set; }

    public string? AccessTokenRef { get; private set; }
    public string? RefreshTokenRef { get; private set; }
    public DateTimeOffset? AccessTokenExpiresAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    public bool IsConnected => Status == ZoomConnectionStatus.Connected;

    // Required by EF Core for materialization.
    private ZoomConnection() { }

    private ZoomConnection(ZoomConnectionId id, PlatformActorId actorId, DateTimeOffset now)
    {
        Id = id;
        ActorId = actorId;
        Status = ZoomConnectionStatus.Disconnected;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public static ZoomConnection Create(PlatformActorId actorId, DateTimeOffset now)
        => new(ZoomConnectionId.New(), actorId, now);

    // Connecting again after a disconnect or a revocation replaces everything; connecting while connected
    // is a reconnect and does the same (the person re-authorised on purpose).
    public void Connect(string zoomUserId, ZoomPlan plan, string accessTokenRef, string refreshTokenRef, DateTimeOffset accessTokenExpiresAt, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(zoomUserId))
            throw new InvalidOperationException("zoom.connection.user_required");
        if (string.IsNullOrWhiteSpace(accessTokenRef) || string.IsNullOrWhiteSpace(refreshTokenRef))
            throw new InvalidOperationException("zoom.connection.credential_required");

        ZoomUserId = zoomUserId;
        Plan = plan;
        AccessTokenRef = accessTokenRef;
        RefreshTokenRef = refreshTokenRef;
        AccessTokenExpiresAt = accessTokenExpiresAt;
        Status = ZoomConnectionStatus.Connected;
        UpdatedAt = now;
        _domainEvents.Add(new ZoomConnected(ActorId, Id, plan, now));
    }

    // Zoom rotates the refresh token on every refresh, so both are replaced together.
    public void RotateCredential(string accessTokenRef, string refreshTokenRef, DateTimeOffset accessTokenExpiresAt, DateTimeOffset now)
    {
        if (!IsConnected)
            throw new InvalidOperationException("zoom.connection.not_connected");
        if (string.IsNullOrWhiteSpace(accessTokenRef) || string.IsNullOrWhiteSpace(refreshTokenRef))
            throw new InvalidOperationException("zoom.connection.credential_required");

        AccessTokenRef = accessTokenRef;
        RefreshTokenRef = refreshTokenRef;
        AccessTokenExpiresAt = accessTokenExpiresAt;
        UpdatedAt = now;
    }

    // The person may move from Basic to Licensed (or back) in Zoom; the plan is read again before it is relied on.
    public void UpdatePlan(ZoomPlan plan, DateTimeOffset now)
    {
        if (!IsConnected)
            throw new InvalidOperationException("zoom.connection.not_connected");

        Plan = plan;
        UpdatedAt = now;
    }

    // The person disconnects: the tokens are deleted, not kept "just in case". Idempotent.
    public void Disconnect(DateTimeOffset now)
    {
        if (Status == ZoomConnectionStatus.Disconnected)
            return;

        ClearTokens();
        Status = ZoomConnectionStatus.Disconnected;
        UpdatedAt = now;
        _domainEvents.Add(new ZoomDisconnected(ActorId, Id, now));
    }

    // Zoom refused our token and the refresh: the tokens are useless, so they go too.
    public void Revoke(DateTimeOffset now)
    {
        if (Status != ZoomConnectionStatus.Connected)
            return;

        ClearTokens();
        Status = ZoomConnectionStatus.Revoked;
        UpdatedAt = now;
        _domainEvents.Add(new ZoomConnectionRevoked(ActorId, Id, now));
    }

    private void ClearTokens()
    {
        AccessTokenRef = null;
        RefreshTokenRef = null;
        AccessTokenExpiresAt = null;
        ZoomUserId = string.Empty;
    }
}
