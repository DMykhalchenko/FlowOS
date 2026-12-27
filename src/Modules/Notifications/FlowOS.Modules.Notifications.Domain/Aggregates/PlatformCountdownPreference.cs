// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.Taxonomy;

namespace FlowOS.Modules.Notifications.Domain.Aggregates;

// A person's countdown threshold (#7371, DEC-234) — one per actor, tenant-agnostic like PlatformQuietHours. A display setting only:
// it does not move when an action appears or a reminder is sent.
public sealed class PlatformCountdownPreference : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public PlatformActorId ActorId { get; private set; }
    public CountdownThreshold Threshold { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();
    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core.
    private PlatformCountdownPreference() { }

    private PlatformCountdownPreference(PlatformActorId actorId, CountdownThreshold threshold)
    {
        ActorId = actorId;
        Threshold = threshold;
    }

    public static PlatformCountdownPreference Create(PlatformActorId actorId, CountdownThreshold threshold)
    {
        var preference = new PlatformCountdownPreference(actorId, Validated(threshold));
        preference._domainEvents.Add(new PlatformCountdownPreferenceUpdated(actorId, threshold));
        return preference;
    }

    public void Set(CountdownThreshold threshold)
    {
        if (Validated(threshold) == Threshold)
            return;
        Threshold = threshold;
        _domainEvents.Add(new PlatformCountdownPreferenceUpdated(ActorId, threshold));
    }

    private static CountdownThreshold Validated(CountdownThreshold threshold) =>
        Enum.IsDefined(threshold) ? threshold : throw new InvalidOperationException("notification.countdown_unknown_threshold");
}
