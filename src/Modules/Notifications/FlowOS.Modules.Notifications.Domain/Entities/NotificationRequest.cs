using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Notifications.Domain.Entities;

public sealed class NotificationRequest : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];
    private readonly HashSet<string> _processedAttemptKeys = new(StringComparer.OrdinalIgnoreCase);

    public NotificationId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public NotificationChannel Channel { get; private set; }
    public string TemplateKey { get; private set; } = string.Empty;
    public string RecipientRef { get; private set; } = string.Empty;
    public string CorrelationKey { get; private set; } = string.Empty;
    public NotificationDeliveryStatus Status { get; private set; }
    public DateTimeOffset RequestedAtUtc { get; private set; }
    public DateTimeOffset? DeliveredAtUtc { get; private set; }
    public DateTimeOffset? FailedAtUtc { get; private set; }
    public string? FailureCode { get; private set; }
    public string? ProviderMessageId { get; private set; }
    public int RetryCount { get; private set; }
    public bool IsRead { get; private set; }
    public DateTimeOffset? ReadAtUtc { get; private set; }

    // #2861 — quiet hours. When set, a channel dispatch is held until this instant; null delivers as soon as
    // due. Timing only — the record is created regardless (the in-app centre shows it immediately), so this
    // never affects the in-app surface, only when Email/Telegram go out.
    public DateTimeOffset? DeferUntilUtc { get; private set; }

    // #2862 — digest batching. A digest-eligible notification is held (DeferUntilUtc = next cadence boundary)
    // AND flagged so the normal per-item dispatch workers skip it and the digest worker batches it into one
    // message. Never changes the in-app record — the item still shows individually there.
    public bool IsDigest { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();


    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core for materialization.
    private NotificationRequest() { }

    private NotificationRequest(
        NotificationId id,
        TenantId tenantId,
        NotificationChannel channel,
        string templateKey,
        string recipientRef,
        string correlationKey,
        DateTimeOffset requestedAtUtc,
        DateTimeOffset? deferUntilUtc,
        bool isDigest)
    {
        Id = id;
        TenantId = tenantId;
        Channel = channel;
        TemplateKey = templateKey;
        RecipientRef = recipientRef;
        CorrelationKey = correlationKey;
        RequestedAtUtc = requestedAtUtc;
        DeferUntilUtc = deferUntilUtc;
        IsDigest = isDigest;
        Status = NotificationDeliveryStatus.Requested;
    }

    public static NotificationRequest Create(
        TenantId tenantId,
        NotificationChannel channel,
        string templateKey,
        string recipientRef,
        string correlationKey,
        bool channelConfigured,
        bool duplicateRequest,
        DateTimeOffset? deferUntilUtc = null,
        bool isDigest = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(templateKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(recipientRef);
        ArgumentException.ThrowIfNullOrWhiteSpace(correlationKey);

        if (!channelConfigured)
            throw new InvalidOperationException("notification.channel_not_configured");

        if (duplicateRequest)
            throw new InvalidOperationException("notification.duplicate_request");

        var requestedAtUtc = DateTimeOffset.UtcNow;
        var notification = new NotificationRequest(
            NotificationId.New(), tenantId, channel, templateKey, recipientRef, correlationKey, requestedAtUtc, deferUntilUtc, isDigest);

        notification.AddDomainEvent(new NotificationRequested(
            tenantId, notification.Id, channel, templateKey, recipientRef, requestedAtUtc, correlationKey));

        return notification;
    }

    public bool MarkSent(string attemptKey, string providerMessageId, DateTimeOffset deliveredAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(attemptKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerMessageId);

        if (!_processedAttemptKeys.Add(attemptKey)) return false;
        if (Status == NotificationDeliveryStatus.Sent) return false;

        Status = NotificationDeliveryStatus.Sent;
        DeliveredAtUtc = deliveredAtUtc;
        FailedAtUtc = null;
        FailureCode = null;
        ProviderMessageId = providerMessageId;

        AddDomainEvent(new NotificationSent(TenantId, Id, Channel, deliveredAtUtc, providerMessageId, attemptKey));
        return true;
    }

    public bool MarkFailed(string attemptKey, string failureCode, DateTimeOffset failedAtUtc, bool willRetry)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(attemptKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(failureCode);

        if (!_processedAttemptKeys.Add(attemptKey)) return false;
        if (Status == NotificationDeliveryStatus.Sent) return false;

        Status = NotificationDeliveryStatus.Failed;
        FailedAtUtc = failedAtUtc;
        FailureCode = failureCode;
        RetryCount += 1;

        AddDomainEvent(new NotificationFailed(TenantId, Id, Channel, failureCode, failedAtUtc, attemptKey, RetryCount, willRetry));
        return true;
    }

    public void MarkRead(DateTimeOffset readAtUtc)
    {
        if (IsRead) return;
        IsRead = true;
        ReadAtUtc = readAtUtc;
    }

    private void AddDomainEvent(object domainEvent) => _domainEvents.Add(domainEvent);
}
