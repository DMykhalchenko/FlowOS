// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Telegram.Application.Commands;

public sealed record ConnectTelegramBotCommand(TenantId TenantId, string BotToken, string WebhookBaseUrl);

public sealed record ConnectTelegramBotResult(bool Success, string? BotUsername, string? WebhookUrl, string? Error);
