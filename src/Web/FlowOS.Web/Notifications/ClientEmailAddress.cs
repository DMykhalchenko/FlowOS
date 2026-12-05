// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Notifications;

/// <summary>
/// #11922 (after #11914) — Email is «always works» only for a client who HAS an address, and which address is the one the letter is
/// written to: <see cref="EmailNotificationDispatchWorker"/> reads the ACCOUNT's e-mail for a client linked to an account and the
/// client's own snapshot only for one with no account. A phone-only guest who later adds an address to their account must therefore
/// still be told, so the question is asked of the same place the worker asks it. Without an account reader (a host that has none)
/// a linked client falls back to the snapshot, which is the answer these handlers had before.
/// </summary>
internal static class ClientEmailAddress
{
    public static async Task<bool> HasAsync(Client? client, UserManager<FlowOSUser>? users, CancellationToken cancellationToken)
    {
        if (client is not { IsErased: false })
            return false;

        if (client.LinkedActorId is { } actorId && users is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var account = await users.FindByIdAsync(actorId.Value.ToString()).ConfigureAwait(false);
            // #12190 — the worker writes to a linked client's CONFIRMED account address only, so that is what makes e-mail requestable.
            return account is not null && FlowOS.Web.Account.AccountIdentity.Of(account, null).ConfirmedEmail is not null;
        }

        return !string.IsNullOrWhiteSpace(client.Email);
    }

    public static async Task<IReadOnlyList<NotificationChannel>> RequestableAsync(
        Client? client, IReadOnlyList<NotificationChannel> channels, UserManager<FlowOSUser>? users, CancellationToken cancellationToken) =>
        await HasAsync(client, users, cancellationToken).ConfigureAwait(false)
            ? channels
            : [.. channels.Where(c => c != NotificationChannel.Email)];
}
