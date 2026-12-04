// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Telegram.Application.Ports;

namespace FlowOS.Web.Platform;

// DEC-432 item 3 — the newest active binding of this Telegram id must be THIS account's: an id that was since bound to another
// account no longer vouches for this one.
internal sealed class TelegramKeyBinding(IPlatformTelegramBindingRepository bindings) : ITelegramKeyBinding
{
    public async Task<bool> IsBoundAsync(long telegramUserId, Guid accountId, CancellationToken cancellationToken) =>
        await bindings.FindActiveByTelegramUserIdAsync(telegramUserId, cancellationToken).ConfigureAwait(false) is { } binding
        && binding.ActorId.Value == accountId;
}
