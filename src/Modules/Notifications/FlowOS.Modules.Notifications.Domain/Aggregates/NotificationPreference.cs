// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Notifications.Domain.Aggregates;

public sealed class NotificationPreference : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public NotificationPreferenceId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public string RecipientId { get; private set; } = string.Empty;
    public string NotificationType { get; private set; } = string.Empty;
    public NotificationChannel Channel { get; private set; }
    public bool IsEnabled { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();


    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core.
    private NotificationPreference() { }

    private NotificationPreference(
        NotificationPreferenceId id,
        TenantId tenantId,
        string recipientId,
        string notificationType,
        NotificationChannel channel,
        bool isEnabled)
    {
        Id = id;
        TenantId = tenantId;
        RecipientId = recipientId;
        NotificationType = notificationType;
        Channel = channel;
        IsEnabled = isEnabled;
    }

    public static NotificationPreference Create(
        TenantId tenantId,
        string recipientId,
        string notificationType,
        NotificationChannel channel,
        bool isEnabled,
        bool isMandatory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recipientId);
        ArgumentException.ThrowIfNullOrWhiteSpace(notificationType);

        if (isMandatory && !isEnabled)
            throw new InvalidOperationException("notification.preference_update_denied");

        var preference = new NotificationPreference(
            NotificationPreferenceId.New(), tenantId, recipientId, notificationType, channel, isEnabled);

        preference.AddDomainEvent(new NotificationPreferenceUpdated(
            tenantId, preference.Id, recipientId, notificationType, channel, isEnabled));

        return preference;
    }

    public void SetPreference(bool isEnabled, bool isMandatory)
    {
        if (isMandatory && !isEnabled)
            throw new InvalidOperationException("notification.preference_update_denied");

        IsEnabled = isEnabled;
        AddDomainEvent(new NotificationPreferenceUpdated(
            TenantId, Id, RecipientId, NotificationType, Channel, isEnabled));
    }

    private void AddDomainEvent(object domainEvent) => _domainEvents.Add(domainEvent);
}
