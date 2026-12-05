// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Account;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Notifications;

// #12190 (owner 05.12) — the address a letter to an ACCOUNT goes to: its confirmed e-mail, read from AccountIdentity, or none. An address
// typed and never confirmed gets no letter; the one exception, the letter of the very action in which the person typed it, does not come
// through here — its address is captured on the request (NotificationParameterKeys.RecipientAddress) or is the client's own snapshot.
internal static class AccountEmail
{
    public static async Task<string?> ConfirmedAsync(UserManager<FlowOSUser> users, Guid actorId)
    {
        var user = await users.FindByIdAsync(actorId.ToString()).ConfigureAwait(false);
        return user is null ? null : AccountIdentity.Of(user, null).ConfirmedEmail;
    }
}
