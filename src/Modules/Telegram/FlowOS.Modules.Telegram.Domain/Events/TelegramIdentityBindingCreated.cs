// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Domain.ValueObjects;

namespace FlowOS.Modules.Telegram.Domain.Events;

public sealed record TelegramIdentityBindingCreated(
    TenantId TenantId,
    TelegramBindingId BindingId,
    long TelegramUserId,
    DateTimeOffset OccurredAtUtc);
