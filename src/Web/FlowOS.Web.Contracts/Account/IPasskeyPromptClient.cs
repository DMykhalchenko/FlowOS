// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Account;

public interface IPasskeyPromptClient
{
    // Whether the offer banner should show for this account right now (#5619, owner ruling
    // 2026-09-14): the account has zero passkeys, and either it has never dismissed the offer or the
    // 7-day floor from its last dismissal has passed.
    Task<bool> ShouldOfferAsync(Guid userId, CancellationToken cancellationToken);

    Task DismissAsync(Guid userId, CancellationToken cancellationToken);
}
