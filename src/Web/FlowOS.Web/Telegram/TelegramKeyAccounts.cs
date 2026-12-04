// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Telegram;

/// <summary>DEC-432 item 9 — which account a Telegram id is the KEY of (<c>tg-&lt;id&gt;</c>), and which Telegram id an account is keyed by: the two
/// questions connecting a Telegram account asks before it may write a binding.</summary>
public interface ITelegramKeyAccounts
{
    Task<Guid?> AccountKeyedByAsync(long telegramUserId, CancellationToken cancellationToken);

    Task<long?> KeyIdOfAsync(Guid accountId, CancellationToken cancellationToken);
}

internal sealed class TelegramKeyAccounts(UserManager<FlowOSUser> users) : ITelegramKeyAccounts
{
    public async Task<Guid?> AccountKeyedByAsync(long telegramUserId, CancellationToken cancellationToken) =>
        (await users.FindByNameAsync(FlowOSUser.TelegramKey(telegramUserId)).ConfigureAwait(false))?.Id;

    public async Task<long?> KeyIdOfAsync(Guid accountId, CancellationToken cancellationToken) =>
        (await users.FindByIdAsync(accountId.ToString()).ConfigureAwait(false))?.TelegramKeyId;
}
