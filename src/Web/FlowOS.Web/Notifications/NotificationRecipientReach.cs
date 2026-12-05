// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Messenger.Application;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Web.Notifications;

/// <summary>
/// #3893 — "can this channel actually reach this person right now", asked by the REQUEST side and the
/// DISPATCH side through the same code.
/// </summary>
/// <remarks>
/// <para><b>Why this exists as shared code rather than a check copied into the handlers.</b> The bug was
/// that the host-addressed handlers requested Telegram unconditionally, so a host with no binding got a
/// row that could only ever fail — measured on staging, <c>recipient_not_resolved</c> on 4 of 4, three
/// retries each. The obvious fix is to ask the same question before writing the row. The trap is that
/// "the same question" is only the same until one side gains a step: the Messenger side already has three
/// conditions (Active status, a non-empty PSID, and a Page connection that is not Disconnected), and
/// #3858 added the Pending status that the second of those exists to exclude. A copy would not fail
/// loudly when that happens — it would quietly go back to writing rows that cannot be delivered, which is
/// exactly this bug returning. Same reasoning as <see cref="BookingHostRecipientResolver"/> (#3871).</para>
///
/// <para><b>Deliberately not covering Email.</b> Email needs no binding — it addresses the person's own
/// address, which is why it was the first channel to reach a practitioner at all (#1967). Its own
/// "no address on file" case is a different fact with its own terminal failure code (#3862), and gating
/// on it here would mean a host with no e-mail silently gets no notification row at all, rather than a
/// visible failure a studio can act on.</para>
///
/// <para>Static, with the repositories passed in, so the dispatch workers can keep calling it from their
/// own DI scope without a signature change to their unit-tested <c>ProcessOneAsync</c> entry points.</para>
/// </remarks>
public static class NotificationRecipientReach
{
    /// <summary>
    /// Resolves a RecipientRef to the person it names — the same resolution the Telegram and Messenger
    /// dispatch workers each used to hand-roll privately, and now the one the REQUEST side needs too
    /// (#5248, so a channel gate can be asked before the row is written, not only after).
    /// </summary>
    /// <remarks>
    /// Both kinds of recipient resolve to the SAME actor, because a binding names a person (#2671):
    /// <c>actor:&lt;guid&gt;</c> IS the person — the only form a teacher or a host can be addressed by,
    /// since they hold no CRM client. <c>client:&lt;guid&gt;</c> is the studio's own row for one of its
    /// customers, resolved THROUGH to the person behind it — a client always has an actor to point at,
    /// while an actor need not have a client. An erased client has no person to deliver to any more, and
    /// that is the point of erasing them (#2369); a client with no linked actor (a walk-in never invited
    /// to the platform) has none either.
    /// </remarks>
    public static async Task<PlatformActorId?> ResolveActorAsync(
        TenantId? tenantId,
        RecipientRef recipient,
        IClientRepository clients,
        CancellationToken cancellationToken)
    {
        if (recipient.IsActor)
            return new PlatformActorId(recipient.Id);

        // DEC-366 — a client ref is a studio's row; a request with no studio is addressed by `actor:` only, so this is unreachable for one.
        if (tenantId is not { } studio)
            return null;

        var client = await clients
            .FindAsync(new ClientId(recipient.Id), studio, cancellationToken)
            .ConfigureAwait(false);

        return client is null || client.IsErased ? null : client.LinkedActorId;
    }

    /// <summary>
    /// The Telegram binding that can actually be delivered to, or null. An Active binding with no chat id
    /// is NOT deliverable — the chat id is what the send needs, and a binding can exist without one.
    /// </summary>
    public static async Task<TelegramIdentityBinding?> DeliverableTelegramBindingAsync(
        TenantId tenantId,
        PlatformActorId actorId,
        ITelegramIdentityBindingRepository bindings,
        CancellationToken cancellationToken)
    {
        var binding = await bindings
            .FindActiveByActorIdAsync(tenantId, actorId, cancellationToken)
            .ConfigureAwait(false);

        return binding?.TelegramChatId is null ? null : binding;
    }

    /// <summary>
    /// The actor's Messenger bindings that could be delivered to, newest-first.
    /// </summary>
    /// <remarks>
    /// Status is filtered explicitly rather than trusted from the query name — #3858 appends a Pending
    /// status to <see cref="MessengerBindingStatus"/>, and a Pending binding has no deliverable PSID.
    ///
    /// Ordered newest-first because <c>FindAllForActorAsync</c> has no OrderBy: a person bound on both
    /// Facebook and Instagram would otherwise be addressed on whichever row Postgres happened to return
    /// first, and that can differ between two calls for the same notification.
    /// </remarks>
    public static async Task<IReadOnlyList<MessengerIdentityBinding>> ActiveMessengerBindingsAsync(
        TenantId tenantId,
        PlatformActorId actorId,
        IMessengerIdentityBindingRepository bindings,
        CancellationToken cancellationToken)
    {
        var all = await bindings
            .FindAllForActorAsync(tenantId, actorId, cancellationToken)
            .ConfigureAwait(false);

        return [.. all
            .Where(b => b.Status == MessengerBindingStatus.Active && !string.IsNullOrWhiteSpace(b.PageScopedUserId))
            .OrderByDescending(b => b.ActivatedAtUtc)];
    }

    /// <summary>
    /// #12203 — the chat of the person's own binding to the PLATFORM bot, the one they signed in with (D52-X63g: a notice goes
    /// «туди, через що людина увійшла»), or null when the platform bot cannot reach them.
    /// </summary>
    /// <remarks>
    /// Asked by the dispatch worker, by <see cref="HostChannelReachability"/> and by the account page alike, so the page cannot
    /// list a Telegram the worker would not deliver to. A bot with no token reaches nobody: that is null too, not a chat.
    /// The most recently activated binding wins when the person has bound twice.
    /// </remarks>
    public static async Task<long?> DeliverablePlatformTelegramChatAsync(
        PlatformActorId actorId,
        IPlatformTelegramBindingRepository bindings,
        bool botConfigured,
        CancellationToken cancellationToken)
    {
        if (!botConfigured)
            return null;

        var active = await bindings.ListActiveByActorAsync(actorId, cancellationToken).ConfigureAwait(false);
        return active
            .Where(b => b.IsActive && b.TelegramChatId is not null)
            .OrderByDescending(b => b.ActivatedAtUtc)
            .Select(b => b.TelegramChatId)
            .FirstOrDefault();
    }

    /// <summary>
    /// The person's active bindings on the FLOWOS-OPERATED platform Page that could be delivered to right now
    /// (#7121, DEC-167), most recently heard from first.
    /// </summary>
    /// <remarks>
    /// Keyed on the person alone — a platform binding has no tenant, and the notification's tenant decides
    /// content, never routing. A binding counts only while the platform account for its surface is configured
    /// AND is the very account the binding was made against: a PSID is valid on one Page only, so an operator
    /// who changed the configured account leaves every older binding undeliverable, not silently misrouted.
    /// Most-recent-contact first because that is the likeliest to have an open 24 h window.
    /// </remarks>
    public static async Task<IReadOnlyList<PlatformMessengerBinding>> DeliverablePlatformMessengerBindingsAsync(
        PlatformActorId actorId,
        IPlatformMessengerBindingRepository bindings,
        PlatformMessengerOptions options,
        CancellationToken cancellationToken)
    {
        var all = await bindings.FindAllForActorAsync(actorId, cancellationToken).ConfigureAwait(false);

        return [.. all
            .Where(b => b.IsActive
                && !string.IsNullOrWhiteSpace(b.PageScopedUserId)
                && options.AccountIdFor(b.Surface) == b.PageId)
            .OrderByDescending(b => b.LastMessageAtUtc ?? b.ActivatedAtUtc)];
    }

    /// <summary>
    /// The first candidate whose Page is still connected, or null when none is.
    /// </summary>
    /// <remarks>
    /// Falls through to the next binding rather than failing on the first: a person bound on two surfaces
    /// whose studio connected only one of them is reachable, and picking the unreachable row first is an
    /// accident of ordering, not a delivery decision.
    ///
    /// Looked up by the binding's OWN PageId, not merely by tenant+surface. The two differ exactly when a
    /// studio disconnects one Page and connects another: bindings still name the old Page, while a
    /// tenant+surface lookup happily returns the new one. A Degraded connection is deliberately still
    /// deliverable — degraded means the token last misbehaved, not that delivery is impossible.
    /// </remarks>
    public static async Task<MessengerIdentityBinding?> ChooseDeliverableMessengerBindingAsync(
        TenantId tenantId,
        IReadOnlyList<MessengerIdentityBinding> candidates,
        IMessengerPageConnectionRepository pages,
        CancellationToken cancellationToken)
    {
        foreach (var candidate in candidates)
        {
            var connection = await pages
                .FindAsync(tenantId, candidate.PageId, candidate.Surface, cancellationToken)
                .ConfigureAwait(false);

            if (connection is not null && connection.Status != MessengerPageConnectionStatus.Disconnected)
                return candidate;
        }

        return null;
    }
}
