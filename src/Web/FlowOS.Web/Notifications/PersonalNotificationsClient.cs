using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;

namespace FlowOS.Web.Notifications;

public interface IPersonalNotificationsClient
{
    Task<NotificationsAdminResult<IReadOnlyList<NotificationDto>>> GetMyNotificationsAsync(
        Guid tenantId, Guid actorId, CancellationToken cancellationToken);

    Task<NotificationsAdminResult<int>> GetMyUnreadCountAsync(
        Guid tenantId, Guid actorId, CancellationToken cancellationToken);

    Task<NotificationsAdminResult<bool>> MarkMyNotificationsReadAsync(
        Guid tenantId, Guid actorId, CancellationToken cancellationToken);
}

// #1964 — the personal "my notifications" surface. Direct Web-composition of the Notifications
// module's recipient-scoped handlers plus CRM's client-link lookup, mirroring CollaborationClient
// (#2325) and EventDetailClient (#1965): another module's Application query injected straight into
// this client, no shared event bus. A recipient can be addressed under more than one RecipientRef
// scheme depending on which flow created the notification (a real CRM "client:<guid>" for a booking,
// the platform "actor:<guid>" for a collaboration invite) — resolve both so neither is missed.
public sealed class PersonalNotificationsClient : IPersonalNotificationsClient
{
    private readonly GetNotificationsByRecipientQueryHandler _getByRecipient;
    private readonly GetUnreadNotificationCountByRecipientQueryHandler _getUnreadCount;
    private readonly MarkNotificationsReadByRecipientHandler _markRead;
    private readonly IClientRepository _clients;

    public PersonalNotificationsClient(
        GetNotificationsByRecipientQueryHandler getByRecipient,
        GetUnreadNotificationCountByRecipientQueryHandler getUnreadCount,
        MarkNotificationsReadByRecipientHandler markRead,
        IClientRepository clients)
    {
        _getByRecipient = getByRecipient;
        _getUnreadCount = getUnreadCount;
        _markRead = markRead;
        _clients = clients;
    }

    public async Task<NotificationsAdminResult<IReadOnlyList<NotificationDto>>> GetMyNotificationsAsync(
        Guid tenantId, Guid actorId, CancellationToken cancellationToken)
    {
        var refs = await ResolveRecipientRefsAsync(tenantId, actorId, cancellationToken).ConfigureAwait(false);
        var notifications = await _getByRecipient.HandleAsync(
            new GetNotificationsByRecipientQuery(new TenantId(tenantId), refs),
            cancellationToken).ConfigureAwait(false);

        return NotificationsAdminResult<IReadOnlyList<NotificationDto>>.Success(notifications);
    }

    public async Task<NotificationsAdminResult<int>> GetMyUnreadCountAsync(
        Guid tenantId, Guid actorId, CancellationToken cancellationToken)
    {
        var refs = await ResolveRecipientRefsAsync(tenantId, actorId, cancellationToken).ConfigureAwait(false);
        var count = await _getUnreadCount.HandleAsync(
            new GetUnreadNotificationCountByRecipientQuery(new TenantId(tenantId), refs),
            cancellationToken).ConfigureAwait(false);

        return NotificationsAdminResult<int>.Success(count);
    }

    public async Task<NotificationsAdminResult<bool>> MarkMyNotificationsReadAsync(
        Guid tenantId, Guid actorId, CancellationToken cancellationToken)
    {
        var refs = await ResolveRecipientRefsAsync(tenantId, actorId, cancellationToken).ConfigureAwait(false);
        await _markRead.HandleAsync(
            new MarkNotificationsReadByRecipientCommand(new TenantId(tenantId), refs, DateTimeOffset.UtcNow),
            cancellationToken).ConfigureAwait(false);

        return NotificationsAdminResult<bool>.Success(true);
    }

    private async Task<IReadOnlyList<string>> ResolveRecipientRefsAsync(
        Guid tenantId, Guid actorId, CancellationToken cancellationToken)
    {
        var tenant = new TenantId(tenantId);
        var actor = new PlatformActorId(actorId);
        var refs = new List<string> { $"actor:{actor.Value}" };

        var linkedClient = await _clients.FindByLinkedActorAsync(tenant, actor, cancellationToken).ConfigureAwait(false);
        if (linkedClient is not null)
            refs.Add($"client:{linkedClient.Id.Value}");

        return refs;
    }
}
