using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Commands;

public sealed record RequestNotificationCommand(
    TenantId TenantId,
    NotificationChannel Channel,
    string TemplateKey,
    string RecipientRef,
    string CorrelationKey);

public sealed class RequestNotificationHandler
{
    private readonly INotificationRepository _repository;
    private readonly INotificationPreferenceRepository _preferences;

    public RequestNotificationHandler(INotificationRepository repository, INotificationPreferenceRepository preferences)
    {
        _repository = repository;
        _preferences = preferences;
    }

    public async Task<NotificationDto> HandleAsync(RequestNotificationCommand command, CancellationToken cancellationToken)
    {
        // Telegram delivery resolves RecipientRef via a "client:<guid>" lookup — reject an unroutable
        // ref immediately rather than letting it silently fail in the background dispatcher after retries.
        if (command.Channel == NotificationChannel.Telegram && !IsValidClientRef(command.RecipientRef))
            throw new InvalidOperationException(DomainErrorCodes.Notification.InvalidRecipientRef);

        // ChannelConfigured / DuplicateRequest used to be caller-supplied and every caller hardcoded
        // them (true/false) — computed here instead so no future call site can get this wrong.
        var channelConfigured = await IsChannelConfiguredAsync(command, cancellationToken).ConfigureAwait(false);
        var duplicateRequest = await _repository.ExistsForCorrelationAsync(
            command.TenantId, command.RecipientRef, command.CorrelationKey, command.Channel, command.TemplateKey, cancellationToken)
            .ConfigureAwait(false);

        var notification = NotificationRequest.Create(
            command.TenantId,
            command.Channel,
            command.TemplateKey,
            command.RecipientRef,
            command.CorrelationKey,
            channelConfigured,
            duplicateRequest);

        await _repository.AddAsync(notification, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return NotificationDto.From(notification);
    }

    // TemplateKey doubles as the NotificationType key for preference lookup — no separate
    // notification-type concept exists anywhere in this module today (NotificationPreference.Create
    // uses whatever string SetNotificationPreferenceCommand was given, and the admin preferences UI
    // never derives it from a template catalog either). A recipient with no explicit preference row
    // for this (type, channel) pair defaults to enabled (opt-out model) — mandatory preferences
    // already can't be disabled via NotificationPreference.SetPreference's own isMandatory guard, so
    // there's no separate "must-configure-first" requirement to enforce here.
    private async Task<bool> IsChannelConfiguredAsync(RequestNotificationCommand command, CancellationToken cancellationToken)
    {
        var preference = await _preferences.FindAsync(
            command.TenantId, command.RecipientRef, command.TemplateKey, command.Channel, cancellationToken)
            .ConfigureAwait(false);
        return preference is null || preference.IsEnabled;
    }

    private static bool IsValidClientRef(string recipientRef)
    {
        var parts = recipientRef.Split(':', 2);
        return parts.Length == 2 && parts[0] == "client" && Guid.TryParse(parts[1], out _);
    }
}
