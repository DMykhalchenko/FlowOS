// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Domain.ValueObjects;

namespace FlowOS.Modules.Telegram.Domain.Events;

public sealed record TelegramIdentityBindingRevoked(
    TenantId TenantId,
    TelegramBindingId BindingId,
    long TelegramUserId,
    string Reason,
    DateTimeOffset OccurredAtUtc);
