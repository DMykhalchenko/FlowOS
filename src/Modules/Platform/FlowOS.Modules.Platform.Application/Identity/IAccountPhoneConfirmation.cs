// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Application.Identity;

// The one place this feature touches an EXISTING FlowOSUser — kept behind a port because
// UserManager&lt;FlowOSUser&gt; is an ASP.NET Core Identity infrastructure concern, not something the
// application layer constructs itself (mirrors how FlowOsUserClaimsPrincipalFactory keeps it in
// Infrastructure).
public interface IAccountPhoneConfirmation
{
    /// Flips <c>PhoneNumberConfirmed</c> true for the account whose <c>UserName</c> equals this phone's
    /// canonical value, if one exists. Returns false when no such account exists yet — the REGISTRATION
    /// door, not this port, is responsible for minting a new account with the confirmed key; this
    /// feature only proves the code was right and hands the confirmed <see cref="AccountPhoneKey"/> back
    /// for that caller to use. Also returns false, WITHOUT writing, when another account has already
    /// CONFIRMED this number (#5557) — a caller must not rely on this write to have happened and should
    /// ask the same conflict question itself for its own door-specific refusal.
    Task<bool> ConfirmAsync(AccountPhoneKey phone, CancellationToken cancellationToken);
}
