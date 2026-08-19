// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Domain.Aggregates;

// A person's digest cadence (#2862) — one per actor, tenant-agnostic (mirrors PlatformQuietHours). Keyed by
// ActorId: there is exactly one cadence per person. Off means "deliver individually" — the default for a
// person who never set one.
public sealed class PlatformDigestPreference : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public PlatformActorId ActorId { get; private set; }
    public DigestCadence Cadence { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();
    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core.
    private PlatformDigestPreference() { }

    private PlatformDigestPreference(PlatformActorId actorId, DigestCadence cadence)
    {
        ActorId = actorId;
        Cadence = cadence;
    }

    public static PlatformDigestPreference Create(PlatformActorId actorId, DigestCadence cadence)
    {
        var preference = new PlatformDigestPreference(actorId, cadence);
        preference.AddDomainEvent(new PlatformDigestPreferenceUpdated(actorId, cadence));
        return preference;
    }

    public void Set(DigestCadence cadence)
    {
        Cadence = cadence;
        AddDomainEvent(new PlatformDigestPreferenceUpdated(ActorId, cadence));
    }

    private void AddDomainEvent(object domainEvent) => _domainEvents.Add(domainEvent);
}
