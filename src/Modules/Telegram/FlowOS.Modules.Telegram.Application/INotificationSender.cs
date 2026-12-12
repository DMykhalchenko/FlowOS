// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Telegram.Application;

public sealed record TelegramSendResult(bool Success, string? ProviderMessageId);

public interface INotificationSender
{
    // userLocale is a hint (e.g. the recipient's known Telegram client language); the sender falls
    // back to the tenant's bot-config default locale, then "en", when null/blank. `buttons` (DEC-338: at most two) become one row of inline buttons under the text; null = none.
    Task<TelegramSendResult> SendAsync(
        TenantId tenantId, long chatId, string templateKey, string? userLocale,
        CancellationToken cancellationToken, IReadOnlyDictionary<string, string>? parameters = null,
        IReadOnlyList<TelegramButton>? buttons = null);
}
