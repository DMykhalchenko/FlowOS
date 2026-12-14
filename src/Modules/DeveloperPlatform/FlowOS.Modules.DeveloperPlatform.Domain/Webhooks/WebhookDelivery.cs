// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Events;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;

namespace FlowOS.Modules.DeveloperPlatform.Domain.Webhooks;

// One event on its way to one studio's installation. The retry bound is here, not in the worker's configuration.
public sealed class WebhookDelivery : ITenantOwned, IHasDomainEvents
{
    public const int MaxAttempts = 5;
    public const int ErrorMaxLength = 200;

    private static readonly TimeSpan[] Backoff =
        [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(30), TimeSpan.FromHours(2)];

    private readonly List<object> _domainEvents = [];

    public WebhookDeliveryId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public AppInstallationId InstallationId { get; private set; }
    public AppScope Scope { get; private set; }
    public Guid SourceMessageId { get; private set; }
    public string EventName { get; private set; } = string.Empty;
    public string Body { get; private set; } = string.Empty;
    public WebhookDeliveryStatus Status { get; private set; }
    public int Attempts { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset NextAttemptAt { get; private set; }
    public DateTimeOffset? FinishedAt { get; private set; }
    public string? LastError { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();
    public void ClearDomainEvents() => _domainEvents.Clear();

    private WebhookDelivery() { }

    public static WebhookDelivery Enqueue(
        TenantAppInstallation installation, AppScope scope, Guid sourceMessageId, string eventName, string body, DateTimeOffset now)
    {
        if (!installation.IsLive)
            throw new InvalidOperationException("developer_platform.installation_revoked");
        if (!installation.Scopes.Contains(scope))
            throw new InvalidOperationException("developer_platform.consent_invalid");

        var delivery = new WebhookDelivery
        {
            Id = WebhookDeliveryId.New(),
            TenantId = installation.TenantId,
            InstallationId = installation.Id,
            Scope = scope,
            SourceMessageId = sourceMessageId,
            EventName = eventName,
            Body = body,
            CreatedAt = now,
            NextAttemptAt = now,
        };
        delivery._domainEvents.Add(new WebhookDeliveryEnqueued(delivery.Id, delivery.TenantId, delivery.InstallationId, eventName, now));
        return delivery;
    }

    public void RecordSuccess(DateTimeOffset now)
    {
        RequirePending();
        Attempts++;
        Status = WebhookDeliveryStatus.Delivered;
        FinishedAt = now;
        LastError = null;
        _domainEvents.Add(new WebhookDeliveryAttempted(Id, TenantId, InstallationId, Attempts, now));
        _domainEvents.Add(new WebhookDeliveryDelivered(Id, TenantId, InstallationId, now));
    }

    public void RecordFailure(string error, DateTimeOffset now)
    {
        RequirePending();
        Attempts++;
        LastError = error.Length > ErrorMaxLength ? error[..ErrorMaxLength] : error;
        _domainEvents.Add(new WebhookDeliveryAttempted(Id, TenantId, InstallationId, Attempts, now));
        if (Attempts < MaxAttempts)
        {
            NextAttemptAt = now + Backoff[Attempts - 1];
            return;
        }

        Status = WebhookDeliveryStatus.Failed;
        FinishedAt = now;
        _domainEvents.Add(new WebhookDeliveryFailed(Id, TenantId, InstallationId, now));
    }

    public void Cancel(DateTimeOffset now)
    {
        RequirePending();
        Status = WebhookDeliveryStatus.Cancelled;
        FinishedAt = now;
    }

    private void RequirePending()
    {
        if (Status != WebhookDeliveryStatus.Pending)
            throw new InvalidOperationException("developer_platform.delivery_finished");
    }
}
