// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Telegram.Application.MiniApp;

public interface ITelegramMiniAppAuthService
{
    Task<TelegramInitDataValidationResult> ValidateAsync(
        TenantId tenantId,
        string initData,
        CancellationToken cancellationToken);
}

public sealed record TelegramInitDataValidationResult(bool IsValid, TelegramUserInfo? User);

public sealed record TelegramUserInfo(long TelegramUserId, string? FirstName, string? LanguageCode);
