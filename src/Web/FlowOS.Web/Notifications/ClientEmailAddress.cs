// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Web.Notifications;

/// <summary>
/// #11922 (after #11914) — Email is «always works» only for a client who HAS an address. A client who booked with a phone alone has none, and a
/// row requested for them could only fail at dispatch and show in their bell as «Немає адреси для Email». No address, no e-mail attempt: the
/// other channels the reachability check allows are untouched.
/// </summary>
internal static class ClientEmailAddress
{
    public static bool Has(Client? client) => client is { IsErased: false } && !string.IsNullOrWhiteSpace(client.Email);

    public static IReadOnlyList<NotificationChannel> Requestable(Client? client, IReadOnlyList<NotificationChannel> channels) =>
        Has(client) ? channels : [.. channels.Where(c => c != NotificationChannel.Email)];
}
