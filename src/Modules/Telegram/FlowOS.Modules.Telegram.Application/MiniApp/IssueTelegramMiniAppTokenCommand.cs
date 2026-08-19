// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Telegram.Application.MiniApp;

public sealed record IssueTelegramMiniAppTokenCommand(TenantId TenantId, string InitData);

public sealed record IssueTelegramMiniAppTokenResult(bool IsValid, string? Token, bool IsLinked);
