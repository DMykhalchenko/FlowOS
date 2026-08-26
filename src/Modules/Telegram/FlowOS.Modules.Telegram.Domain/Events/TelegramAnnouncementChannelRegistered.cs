// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Domain.ValueObjects;

namespace FlowOS.Modules.Telegram.Domain.Events;

public sealed record TelegramAnnouncementChannelRegistered(
    TenantId TenantId,
    TelegramAnnouncementChannelId ChannelId,
    long TelegramChatId,
    PlatformActorId RegisteredByActorId,
    DateTimeOffset OccurredAtUtc);
