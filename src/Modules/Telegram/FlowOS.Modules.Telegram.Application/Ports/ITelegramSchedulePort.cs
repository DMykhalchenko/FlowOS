// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Telegram.Application.Ports;

public interface ITelegramSchedulePort
{
    Task<IReadOnlyList<TelegramSlotDto>> GetUpcomingSlotsAsync(TenantId tenantId, CancellationToken cancellationToken);
}

public sealed record TelegramSlotDto(
    Guid SlotId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Available);
