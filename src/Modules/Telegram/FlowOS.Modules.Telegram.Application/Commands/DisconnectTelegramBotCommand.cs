// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Telegram.Application.Commands;

public sealed record DisconnectTelegramBotCommand(TenantId TenantId);

public sealed record DisconnectTelegramBotResult(bool Success, string? Error);
