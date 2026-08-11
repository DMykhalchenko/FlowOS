using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Domain.Events;

public sealed record NotificationRequested(
    TenantId TenantId,
    NotificationId NotificationId,
    NotificationChannel Channel,
    string TemplateKey,
    string RecipientRef,
    DateTimeOffset RequestedAtUtc,
    string CorrelationKey,
    IReadOnlyDictionary<string, string> Parameters);
