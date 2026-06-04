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
}

public sealed class NotificationsAdminClient : INotificationsAdminClient
{
    private readonly GetPendingNotificationsQueryHandler _getPending;
    private readonly RequestNotificationHandler _requestNotification;

    public NotificationsAdminClient(
        GetPendingNotificationsQueryHandler getPending,
        RequestNotificationHandler requestNotification)
    {
        _getPending = getPending;
        _requestNotification = requestNotification;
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
