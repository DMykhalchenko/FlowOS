// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.Entities;

namespace FlowOS.Modules.Booking.Application.Queries;

public sealed record WaitlistDto(
    Guid Id,
    Guid ClientId,
    Guid SlotId,
    string Status,
    int Position,
    DateTimeOffset JoinedAtUtc,
    DateTimeOffset? PromotedAtUtc,
    DateTimeOffset? RemovedAtUtc,
    string? RemovalReasonCode)
{
    public static WaitlistDto From(WaitlistEntry e) => new(
        e.Id.Value,
        e.ClientId.Value,
        e.SlotId.Value,
        e.Status.ToString(),
        e.Position,
        e.JoinedAtUtc,
        e.PromotedAtUtc,
        e.RemovedAtUtc,
        e.RemovalReasonCode);
}
