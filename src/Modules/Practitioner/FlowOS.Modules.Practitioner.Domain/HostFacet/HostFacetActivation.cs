// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Practitioner.Domain.HostFacet;

// RES-005: host facet is ownership-agnostic — activated without a studio (IPlatformOwned, no TenantId).
// RES-010: mutual confirmation — ≥2 distinct people confirm presence; trust is not inflated.
// Activation is event-scoped, not permanent: the host opens it, participants confirm it, then it is closed.
public sealed class HostFacetActivation : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    // EF Core accesses confirmations via this backing field.
    // Stored as uuid[] (PostgreSQL native array) in the infrastructure layer.
    // Guid is used directly to keep the domain free of EF artefacts.
    private List<Guid> _confirmerIds = [];

    public HostFacetActivationId Id { get; private set; }

    // IPlatformOwned — the host is the platform owner of this activation.
    public PlatformActorId ActorId => HostActorId;
    public PlatformActorId HostActorId { get; private set; }

    public DateTimeOffset ActivatedAt { get; private set; }
    public GeoCoordinates? Location { get; private set; }
    public HostFacetStatus Status { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();


    public void ClearDomainEvents() => _domainEvents.Clear();

    // RES-010: ≥2 distinct people (by construction — HashSet semantics on insertion).
    public bool IsPresenceConfirmed => _confirmerIds.Count >= 2;

    // Required by EF Core for materialization.
    private HostFacetActivation() { }

    // RES-005: ownership-agnostic open — no TenantId, no studio required.
    public static HostFacetActivation Open(PlatformActorId hostActorId, GeoCoordinates? location)
    {
        var activation = new HostFacetActivation
        {
            Id = HostFacetActivationId.New(),
            HostActorId = hostActorId,
            ActivatedAt = DateTimeOffset.UtcNow,
            Location = location,
            Status = HostFacetStatus.Active
        };
        activation._domainEvents.Add(
            new HostFacetActivated(activation.Id, hostActorId, location, activation.ActivatedAt));
        return activation;
    }

    // RES-010: any participant (including the host) records confirmation.
    // Idempotent per confirmer — the same actor confirming twice counts as one.
    // The host self-confirms + 1 other = 2 distinct = PresenceConfirmed.
    public void RecordConfirmation(PlatformActorId confirmerActorId)
    {
        if (Status == HostFacetStatus.Closed)
            throw new InvalidOperationException("act.occurrence_already_sealed");

        if (_confirmerIds.Contains(confirmerActorId.Value))
            return;

        _confirmerIds.Add(confirmerActorId.Value);

        if (IsPresenceConfirmed && Status == HostFacetStatus.Active)
        {
            Status = HostFacetStatus.PresenceConfirmed;
            _domainEvents.Add(new HostFacetPresenceConfirmed(Id, HostActorId, DateTimeOffset.UtcNow));
        }
    }

    // Closes the activation (terminal). Idempotent.
    public void Close()
    {
        if (Status != HostFacetStatus.Closed)
            Status = HostFacetStatus.Closed;
    }
}
