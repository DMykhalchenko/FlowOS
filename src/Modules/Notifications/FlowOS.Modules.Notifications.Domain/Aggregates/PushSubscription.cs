// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Domain.Aggregates;

// A PERSON'S WEB-PUSH SUBSCRIPTION FOR ONE DEVICE (#7454, DEC-264 D22-P1).
//
// It belongs to the person, in every studio and in none, so it is IPlatformOwned and carries a PlatformActorId, never a TenantId
// (PlatformScopeInvariantTests). The transport identity is the triple the Push API hands the browser: the service <see cref="Endpoint"/>
// (one device = one endpoint, so it is unique) and the two keys <see cref="P256dh"/> / <see cref="Auth"/> that encrypt the payload to it.
//
// The push service is the authority on whether the endpoint still exists: a 404 or 410 from it means the subscription is gone for good, and
// the row is DELETED (the dispatcher removes it).
//
// The endpoint is a URL the server later POSTs to, so it must be an https URL of a public host (PushEndpointPolicy, #8653). There is no revoked state kept here — a dead endpoint is not a record worth keeping.
public sealed class PushSubscription : IPlatformOwned, IHasDomainEvents
{
    // The in-memory test provider ignores HasMaxLength, so the width lives here too (the PlatformTelegramBinding pattern). A push endpoint
    // is a URL and can be long; the keys are fixed-size base64url.
    public const int EndpointMaxLength = 2048;
    public const int KeyMaxLength = 256;
    public const int DeviceMaxLength = 256;

    private readonly List<object> _domainEvents = [];

    public PushSubscriptionId Id { get; private set; }
    public PlatformActorId ActorId { get; private set; }
    public string Endpoint { get; private set; } = string.Empty;
    public string P256dh { get; private set; } = string.Empty;
    public string Auth { get; private set; } = string.Empty;

    // A human label for the device, when the browser offered one — shown in «Профіль → Сповіщення» so a person can tell their devices apart.
    public string? Device { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset LastSeenAtUtc { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core.
    private PushSubscription() { }

    public static PushSubscription Register(
        PlatformActorId actorId, string endpoint, string p256dh, string auth, string? device, DateTimeOffset now)
    {
        if (actorId.Value == Guid.Empty)
            throw new InvalidOperationException("push_subscription.actor_required");

        var subscription = new PushSubscription
        {
            Id = PushSubscriptionId.New(),
            ActorId = actorId,
            CreatedAtUtc = now,
        };
        subscription.SetTransport(endpoint, p256dh, auth, device, now);
        subscription._domainEvents.Add(new PushSubscriptionRegistered(subscription.Id, actorId, now));
        return subscription;
    }

    // The same device subscribed again — the browser rotates the keys, so the endpoint stays and the keys and the label are refreshed. Keeps
    // one row per device (the endpoint is unique) instead of a second subscription for the same browser.
    public void Refresh(string p256dh, string auth, string? device, DateTimeOffset now)
        => SetTransport(Endpoint, p256dh, auth, device, now);

    private void SetTransport(string endpoint, string p256dh, string auth, string? device, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(endpoint);
        ArgumentException.ThrowIfNullOrWhiteSpace(p256dh);
        ArgumentException.ThrowIfNullOrWhiteSpace(auth);

        if (endpoint.Length > EndpointMaxLength || p256dh.Length > KeyMaxLength || auth.Length > KeyMaxLength || device?.Length > DeviceMaxLength)
            throw new InvalidOperationException("push_subscription.field_too_long");

        if (!PushEndpointPolicy.IsAcceptableEndpoint(endpoint))
            throw new InvalidOperationException("push_subscription.endpoint_invalid");

        Endpoint = endpoint;
        P256dh = p256dh;
        Auth = auth;
        Device = string.IsNullOrWhiteSpace(device) ? null : device;
        LastSeenAtUtc = now;
    }
}
