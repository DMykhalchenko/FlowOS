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
    string? RemovalReasonCode,
    // #6294 — a teacher's queue spans studios, so a row must say which studio's queue it is in: that is
    // the tenant «Прибрати» acts in. Always set — WaitlistEntry is ITenantOwned.
    Guid TenantId)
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
        e.RemovalReasonCode,
        e.TenantId.Value);
}
