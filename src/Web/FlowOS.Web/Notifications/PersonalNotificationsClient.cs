// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Web.Notifications;

// #2673 — THE TENANT IS GONE FROM THIS INTERFACE, and that is the fix.
//
// Every method used to take a `Guid tenantId`, and both callers had exactly one place to get one: the
// reader's `tenant_id` claim. A student has no such claim — they do not BELONG to a studio, they are a
// CLIENT of one, possibly of several. So NotificationsPage bailed to its ERROR state and MainLayout's bell
// never counted, for the only role that actually receives notifications.
//
// Asking the caller for a tenant was the bug. A person's notifications are theirs whichever studio sent
// them, so the identity is all that is needed — and this client resolves every ref that identity is
// addressed by, across every studio.
public interface IPersonalNotificationsClient
{
    Task<NotificationsAdminResult<IReadOnlyList<NotificationDto>>> GetMyNotificationsAsync(
        Guid actorId, CancellationToken cancellationToken);

    Task<NotificationsAdminResult<int>> GetMyUnreadCountAsync(
        Guid actorId, CancellationToken cancellationToken);

    Task<NotificationsAdminResult<bool>> MarkMyNotificationsReadAsync(
        Guid actorId, CancellationToken cancellationToken);

    // #2864 — mark ONE notification read (recipient-scoped, like the mark-all above). Value is true when a
    // previously-unread notification the caller owns was marked; false when the id was not theirs or already
    // read — so the caller need not re-fetch to know it took.
    Task<NotificationsAdminResult<bool>> MarkOneReadAsync(
        Guid actorId, Guid notificationId, CancellationToken cancellationToken);

    // #8762 layer 11 — «Сховати»: take ONE notification off the caller's list (recipient-scoped; hiding also reads it). True when something of theirs was hidden.
    // A default member so a test double that knows nothing of hiding stays valid.
    Task<NotificationsAdminResult<bool>> HideOneAsync(Guid actorId, Guid notificationId, CancellationToken cancellationToken)
        => Task.FromResult(NotificationsAdminResult<bool>.Success(false));
}

// #1964 — the personal "my notifications" surface. Direct Web-composition of the Notifications module's
// recipient-scoped handlers plus CRM's client-link lookup, mirroring CollaborationClient (#2325) and
// EventDetailClient (#1965): another module's Application query used straight from this client, no shared
// event bus. A recipient can be addressed under more than one RecipientRef scheme depending on which flow
// created the notification (a CRM "client:<guid>" for a booking, the platform "actor:<guid>" for a
// collaboration invite) — resolve them all so none is missed.
//
// #2673 — resolved PER OPERATION from a fresh scope (ADR-0014), no longer constructor-injected.
// The hazard is not hypothetical here, it is structural: MainLayout polls the unread count on a 30-second
// timer for the whole life of the circuit, and NotificationsPage loads through this same client on that
// same circuit. One DI scope per circuit means one DbContext shared between them, and two overlapping async
// reads on one DbContext is #2453 exactly — «A second operation was started on this context instance». The
// bell was a timer aimed at the page.
public sealed class PersonalNotificationsClient : IPersonalNotificationsClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PersonalNotificationsClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<NotificationsAdminResult<IReadOnlyList<NotificationDto>>> GetMyNotificationsAsync(
        Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var refs = await ResolveRecipientRefsAsync(sp, actorId, cancellationToken).ConfigureAwait(false);
        var notifications = await sp.GetRequiredService<GetNotificationsByRecipientQueryHandler>()
            .HandleAsync(new GetNotificationsByRecipientQuery(refs), cancellationToken)
            .ConfigureAwait(false);

        return NotificationsAdminResult<IReadOnlyList<NotificationDto>>.Success(notifications);
    }

    public async Task<NotificationsAdminResult<int>> GetMyUnreadCountAsync(
        Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var refs = await ResolveRecipientRefsAsync(sp, actorId, cancellationToken).ConfigureAwait(false);
        var count = await sp.GetRequiredService<GetUnreadNotificationCountByRecipientQueryHandler>()
            .HandleAsync(new GetUnreadNotificationCountByRecipientQuery(refs), cancellationToken)
            .ConfigureAwait(false);

        return NotificationsAdminResult<int>.Success(count);
    }

    public async Task<NotificationsAdminResult<bool>> MarkMyNotificationsReadAsync(
        Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var refs = await ResolveRecipientRefsAsync(sp, actorId, cancellationToken).ConfigureAwait(false);
        await sp.GetRequiredService<MarkNotificationsReadByRecipientHandler>()
            .HandleAsync(new MarkNotificationsReadByRecipientCommand(refs, DateTimeOffset.UtcNow), cancellationToken)
            .ConfigureAwait(false);

        return NotificationsAdminResult<bool>.Success(true);
    }

    public async Task<NotificationsAdminResult<bool>> MarkOneReadAsync(
        Guid actorId, Guid notificationId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var refs = await ResolveRecipientRefsAsync(sp, actorId, cancellationToken).ConfigureAwait(false);
        var marked = await sp.GetRequiredService<MarkNotificationReadByRecipientHandler>()
            .HandleAsync(
                new MarkNotificationReadByRecipientCommand(new NotificationId(notificationId), refs, DateTimeOffset.UtcNow),
                cancellationToken)
            .ConfigureAwait(false);

        return NotificationsAdminResult<bool>.Success(marked);
    }

    public async Task<NotificationsAdminResult<bool>> HideOneAsync(
        Guid actorId, Guid notificationId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var refs = await ResolveRecipientRefsAsync(sp, actorId, cancellationToken).ConfigureAwait(false);
        var hidden = await sp.GetRequiredService<HideNotificationByRecipientHandler>()
            .HandleAsync(
                new HideNotificationByRecipientCommand(new NotificationId(notificationId), refs, sp.GetRequiredService<TimeProvider>().GetUtcNow()),
                cancellationToken)
            .ConfigureAwait(false);

        return NotificationsAdminResult<bool>.Success(hidden);
    }

    // Every ref this person is addressed by, anywhere.
    //
    // `actor:<guid>` is the person themselves. `client:<guid>` is the identity a studio holds for them —
    // and a person can practise at several studios, which is one client row EACH. The old code asked CRM
    // for their client row IN ONE TENANT (the caller's claim), so even a staff member with a claim saw only
    // the notifications of the studio they happened to be standing in.
    internal static async Task<IReadOnlyList<string>> ResolveRecipientRefsAsync(
        IServiceProvider sp, Guid actorId, CancellationToken cancellationToken)
    {
        var actor = new PlatformActorId(actorId);
        var refs = new List<string> { $"actor:{actor.Value}" };

        var clients = await sp.GetRequiredService<IClientRepository>()
            .GetByLinkedActorAcrossTenantsAsync(actor, cancellationToken)
            .ConfigureAwait(false);

        refs.AddRange(clients.Select(c => $"client:{c.Id.Value}"));

        return refs;
    }
}
