// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Application.Identity;

// #5408/DEC-126 — the write path that moves the account KEY (UserName) to a number that is NOT yet
// anyone's key, for an already-authenticated actor. Deliberately actor-keyed, unlike
// IAccountPhoneConfirmation: that port resolves the account BY the phone itself
// (FindByNameAsync(phone.Value)), which assumes the phone already equals the current key — wrong here,
// since the whole point of this port is that newPhone does not yet key anyone's account.
public interface IAccountKeyPhoneChange
{
    /// Moves the account identified by <paramref name="actorId"/>'s key (UserName/NormalizedUserName) to
    /// <paramref name="newPhone"/>, and mirrors it into PhoneNumber/PhoneNumberConfirmed=true — the same
    /// pairing FlowOSUser.CreatePlatformUser/CreateTenantUser establish at birth. Never touches any
    /// PlatformTelegramBinding (DEC-126 ruling 2 — the key and the Telegram binding are independent
    /// facts about the account).
    Task<AccountKeyPhoneChangeResult> ChangeAsync(Guid actorId, AccountPhoneKey newPhone, CancellationToken cancellationToken);
}
