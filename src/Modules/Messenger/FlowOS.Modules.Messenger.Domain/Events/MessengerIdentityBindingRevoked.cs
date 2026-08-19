// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Domain.ValueObjects;

namespace FlowOS.Modules.Messenger.Domain.Events;

// PageScopedUserId, not ActorId (#3858) — mirrors TelegramIdentityBindingRevoked's use of
// TelegramUserId: ActorId is nullable now (a Pending binding may be revoked before anyone is
// correlated to it), but the platform-native id is always present.
public sealed record MessengerIdentityBindingRevoked(
    TenantId TenantId,
    MessengerBindingId BindingId,
    string PageScopedUserId,
    string Reason,
    DateTimeOffset OccurredAtUtc);
