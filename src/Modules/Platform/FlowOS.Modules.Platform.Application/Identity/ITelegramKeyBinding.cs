// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Identity;

/// <summary>
/// DEC-432 item 3 — a Telegram-keyed account passes the hard gate only while the Telegram id of its key is actively bound to
/// it. The binding belongs to the Telegram module, which Platform may not reference, so the Web host answers this question
/// (the shape of <see cref="IAccountLockNotifier"/>).
/// </summary>
public interface ITelegramKeyBinding
{
    /// <summary>Whether <paramref name="telegramUserId"/> is actively bound to the account <paramref name="accountId"/> now.</summary>
    Task<bool> IsBoundAsync(long telegramUserId, Guid accountId, CancellationToken cancellationToken);
}
