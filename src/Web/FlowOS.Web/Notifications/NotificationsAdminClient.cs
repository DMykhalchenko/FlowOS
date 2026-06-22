using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Web.Notifications;

public interface INotificationsAdminClient
{
    Task<NotificationsAdminResult<IReadOnlyList<NotificationDto>>> GetPendingAsync(
        Guid tenantId,
        CancellationToken cancellationToken);

    Task<NotificationsAdminResult<NotificationDto>> RequestAsync(
        Guid tenantId,
        NotificationRequestInput input,
        CancellationToken cancellationToken);

    Task<NotificationsAdminResult<IReadOnlyList<NotificationPreferenceDto>>> GetPreferencesAsync(
        Guid tenantId,
        string recipientId,
        CancellationToken cancellationToken);

    Task<NotificationsAdminResult<NotificationPreferenceDto>> SetPreferenceAsync(
        Guid tenantId,
        string recipientId,
        string notificationType,
        NotificationChannel channel,
        bool isEnabled,
        CancellationToken cancellationToken);

    Task<NotificationsAdminResult<int>> GetUnreadCountAsync(
        Guid tenantId,
        CancellationToken cancellationToken);

    Task<NotificationsAdminResult<bool>> MarkAllReadAsync(
        Guid tenantId,
        CancellationToken cancellationToken);
}

public sealed class NotificationsAdminClient : INotificationsAdminClient
{
    private readonly GetPendingNotificationsQueryHandler _getPending;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly GetNotificationPreferencesQueryHandler _getPreferences;
    private readonly SetNotificationPreferenceHandler _setPreference;
    private readonly GetUnreadNotificationCountQueryHandler _getUnreadCount;
    private readonly MarkNotificationsReadHandler _markRead;

    public NotificationsAdminClient(
        GetPendingNotificationsQueryHandler getPending,
        RequestNotificationHandler requestNotification,
        GetNotificationPreferencesQueryHandler getPreferences,
        SetNotificationPreferenceHandler setPreference,
        GetUnreadNotificationCountQueryHandler getUnreadCount,
        MarkNotificationsReadHandler markRead)
    {
        _getPending = getPending;
        _requestNotification = requestNotification;
        _getPreferences = getPreferences;
        _setPreference = setPreference;
        _getUnreadCount = getUnreadCount;
        _markRead = markRead;
    }

    public async Task<NotificationsAdminResult<IReadOnlyList<NotificationDto>>> GetPendingAsync(
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var notifications = await _getPending.HandleAsync(
            new GetPendingNotificationsQuery(new TenantId(tenantId)),
            cancellationToken).ConfigureAwait(false);

        return NotificationsAdminResult<IReadOnlyList<NotificationDto>>.Success(notifications);
    }

    public async Task<NotificationsAdminResult<NotificationDto>> RequestAsync(
        Guid tenantId,
        NotificationRequestInput input,
        CancellationToken cancellationToken)
    {
        try
        {
            var notification = await _requestNotification.HandleAsync(
                new RequestNotificationCommand(
                    new TenantId(tenantId),
                    input.Channel,
                    input.TemplateKey.Trim(),
                    input.RecipientRef.Trim(),
                    input.CorrelationKey.Trim(),
                    ChannelConfigured: true,
                    DuplicateRequest: false),
                cancellationToken).ConfigureAwait(false);

            return NotificationsAdminResult<NotificationDto>.Success(notification);
        }
        catch (ArgumentException)
        {
            return NotificationsAdminResult<NotificationDto>.ValidationError(
                "Template key, recipient, and correlation key are required.");
        }
        catch (InvalidOperationException ex) when (ex.Message == "notification.channel_not_configured")
        {
            return NotificationsAdminResult<NotificationDto>.ValidationError(
                "The selected notification channel is not configured for this studio.");
        }
        catch (InvalidOperationException ex) when (ex.Message == "notification.duplicate_request")
        {
            return NotificationsAdminResult<NotificationDto>.ValidationError(
                "This notification request already exists.");
        }
    }

    public async Task<NotificationsAdminResult<IReadOnlyList<NotificationPreferenceDto>>> GetPreferencesAsync(
        Guid tenantId,
        string recipientId,
        CancellationToken cancellationToken)
    {
        var preferences = await _getPreferences.HandleAsync(
            new GetNotificationPreferencesQuery(new TenantId(tenantId), recipientId),
            cancellationToken).ConfigureAwait(false);

        return NotificationsAdminResult<IReadOnlyList<NotificationPreferenceDto>>.Success(preferences);
    }

    public async Task<NotificationsAdminResult<NotificationPreferenceDto>> SetPreferenceAsync(
        Guid tenantId,
        string recipientId,
        string notificationType,
        NotificationChannel channel,
        bool isEnabled,
        CancellationToken cancellationToken)
    {
        try
        {
            var preference = await _setPreference.HandleAsync(
                new SetNotificationPreferenceCommand(
                    new TenantId(tenantId), recipientId, notificationType,
                    channel, isEnabled, IsMandatory: false),
                cancellationToken).ConfigureAwait(false);

            return NotificationsAdminResult<NotificationPreferenceDto>.Success(preference);
        }
        catch (InvalidOperationException ex) when (ex.Message == "notification.preference_update_denied")
        {
            return NotificationsAdminResult<NotificationPreferenceDto>.ValidationError(
                "This notification type is mandatory and cannot be disabled.");
        }
    }

    public async Task<NotificationsAdminResult<int>> GetUnreadCountAsync(
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var count = await _getUnreadCount.HandleAsync(
            new GetUnreadNotificationCountQuery(new TenantId(tenantId)),
            cancellationToken).ConfigureAwait(false);

        return NotificationsAdminResult<int>.Success(count);
    }

    public async Task<NotificationsAdminResult<bool>> MarkAllReadAsync(
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        await _markRead.HandleAsync(
            new MarkNotificationsReadCommand(new TenantId(tenantId), DateTimeOffset.UtcNow),
            cancellationToken).ConfigureAwait(false);

        return NotificationsAdminResult<bool>.Success(true);
    }
}

public sealed record NotificationRequestInput(
    NotificationChannel Channel,
    string TemplateKey,
    string RecipientRef,
    string CorrelationKey);

public sealed record NotificationsAdminResult<T>(
    NotificationsAdminResultKind Kind,
    T? Value = default,
    string? Message = null)
{
    public static NotificationsAdminResult<T> Success(T value) =>
        new(NotificationsAdminResultKind.Success, value);

    public static NotificationsAdminResult<T> ValidationError(string message) =>
        new(NotificationsAdminResultKind.ValidationError, Message: message);

    public static NotificationsAdminResult<T> Failure(string message) =>
        new(NotificationsAdminResultKind.Failure, Message: message);
}

public enum NotificationsAdminResultKind
{
    Success,
    ValidationError,
    Failure
}
