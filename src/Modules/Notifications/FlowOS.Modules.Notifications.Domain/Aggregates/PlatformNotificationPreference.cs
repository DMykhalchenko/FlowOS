// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Domain.Aggregates;

// A PREFERENCE ABOUT A NOTIFICATION ADDRESSED TO A PERSON (#2678).
//
// `NotificationPreference` is keyed (TenantId, RecipientRef, Type, Channel), and for a notification a
// studio sends to its own client that is exactly right: the studio is known, and the relationship being
// configured IS with that studio.
//
// It cannot express a preference about a notification addressed to a person AS A PERSON.
// `collaboration.invited` is written under the tenant of the studio doing the INVITING — a studio the
// practitioner has not met and could not name in advance — so there was no tenant to save the preference
// under, and a teacher could not turn that notification off. Not "not built yet": not expressible.
//
// So the preference takes its scope from WHO the notification names — the two keyspaces #2671 already
// established:
//
//   · `actor:<guid>` — the person themselves. Platform-scoped: this aggregate. It belongs to them, in
//     every studio and in none, exactly as the notification does.
//   · `client:<guid>` — one studio's relationship with a customer. Stays tenant-scoped
//     (`NotificationPreference`), because that relationship really is with one studio.
//
// `IPlatformOwned` forbids a TenantId here, and that prohibition is the point: a nullable TenantId would
// re-admit the same confusion in a form the type system stops arguing about (PlatformScopeInvariantTests).
public sealed class PlatformNotificationPreference : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public NotificationPreferenceId Id { get; private set; }
    public PlatformActorId ActorId { get; private set; }
    public string NotificationType { get; private set; } = string.Empty;
    public NotificationChannel Channel { get; private set; }
    public bool IsEnabled { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core.
    private PlatformNotificationPreference() { }

    private PlatformNotificationPreference(
        NotificationPreferenceId id,
        PlatformActorId actorId,
        string notificationType,
        NotificationChannel channel,
        bool isEnabled)
    {
        Id = id;
        ActorId = actorId;
        NotificationType = notificationType;
        Channel = channel;
        IsEnabled = isEnabled;
    }

    public static PlatformNotificationPreference Create(
        PlatformActorId actorId,
        string notificationType,
        NotificationChannel channel,
        bool isEnabled,
        bool isMandatory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(notificationType);

        if (isMandatory && !isEnabled)
            throw new InvalidOperationException("notification.preference_update_denied");

        var preference = new PlatformNotificationPreference(
            NotificationPreferenceId.New(), actorId, notificationType, channel, isEnabled);

        preference.AddDomainEvent(new PlatformNotificationPreferenceUpdated(
            actorId, preference.Id, notificationType, channel, isEnabled));

        return preference;
    }

    public void SetPreference(bool isEnabled, bool isMandatory)
    {
        if (isMandatory && !isEnabled)
            throw new InvalidOperationException("notification.preference_update_denied");

        IsEnabled = isEnabled;
        AddDomainEvent(new PlatformNotificationPreferenceUpdated(
            ActorId, Id, NotificationType, Channel, isEnabled));
    }

    private void AddDomainEvent(object domainEvent) => _domainEvents.Add(domainEvent);
}
