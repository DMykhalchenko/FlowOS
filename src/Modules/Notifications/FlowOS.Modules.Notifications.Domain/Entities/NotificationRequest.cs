using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Domain.Entities;

public sealed class NotificationRequest : ITenantOwned
{
    private readonly List<object> _domainEvents = [];
    private readonly HashSet<string> _processedAttemptKeys = new(StringComparer.OrdinalIgnoreCase);

    public NotificationId Id { get; }
    public TenantId TenantId { get; }
    public NotificationChannel Channel { get; }
    public string TemplateKey { get; }
    public string RecipientRef { get; }
    public string CorrelationKey { get; }
    public NotificationDeliveryStatus Status { get; private set; }
    public DateTimeOffset RequestedAtUtc { get; }
    public DateTimeOffset? DeliveredAtUtc { get; private set; }
    public DateTimeOffset? FailedAtUtc { get; private set; }
    public string? FailureCode { get; private set; }
    public string? ProviderMessageId { get; private set; }
    public int RetryCount { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    private NotificationRequest(
        NotificationId id,
        TenantId tenantId,
        NotificationChannel channel,
        string templateKey,
        string recipientRef,
        string correlationKey,
        DateTimeOffset requestedAtUtc)
    {
        Id = id;
        TenantId = tenantId;
        Channel = channel;
        TemplateKey = templateKey;
        RecipientRef = recipientRef;
        CorrelationKey = correlationKey;
        RequestedAtUtc = requestedAtUtc;
        Status = NotificationDeliveryStatus.Requested;
    }

    public static NotificationRequest Create(
        TenantId tenantId,
        NotificationChannel channel,
        string templateKey,
        string recipientRef,
        string correlationKey,
        bool channelConfigured,
        bool duplicateRequest)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(templateKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(recipientRef);
        ArgumentException.ThrowIfNullOrWhiteSpace(correlationKey);

        if (!channelConfigured)
        {
            throw new InvalidOperationException("notification.channel_not_configured");
        }

        if (duplicateRequest)
        {
            throw new InvalidOperationException("notification.duplicate_request");
        }

        var requestedAtUtc = DateTimeOffset.UtcNow;
        var notification = new NotificationRequest(
            NotificationId.New(),
            tenantId,
            channel,
            templateKey,
            recipientRef,
            correlationKey,
            requestedAtUtc);

        notification.AddDomainEvent(
            new NotificationRequested(
                tenantId,
                notification.Id,
                channel,
                templateKey,
                recipientRef,
                requestedAtUtc,
                correlationKey));

        return notification;
    }

    public bool MarkSent(string attemptKey, string providerMessageId, DateTimeOffset deliveredAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(attemptKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerMessageId);

        if (!_processedAttemptKeys.Add(attemptKey))
        {
            return false;
        }

        if (Status == NotificationDeliveryStatus.Sent)
        {
            return false;
        }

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

        if (!_processedAttemptKeys.Add(attemptKey))
        {
            return false;
        }

        if (Status == NotificationDeliveryStatus.Sent)
        {
            return false;
        }

        Status = NotificationDeliveryStatus.Failed;
        FailedAtUtc = failedAtUtc;
        FailureCode = failureCode;
        RetryCount += 1;

        AddDomainEvent(new NotificationFailed(TenantId, Id, Channel, failureCode, failedAtUtc, attemptKey, RetryCount, willRetry));
        return true;
    }

    private void AddDomainEvent(object domainEvent) => _domainEvents.Add(domainEvent);
}
