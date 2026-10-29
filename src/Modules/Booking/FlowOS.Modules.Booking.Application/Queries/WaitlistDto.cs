// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;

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
    Guid TenantId,
    // DEC-282 (#8781) — `ClientId` is the wire name of the waiting person's id and stays so; for a PlatformActor entry it holds the ACTOR's id
    // and this says so. A reader that resolves a CRM client from it must check the kind first.
    BookingSubjectKind SubjectKind = BookingSubjectKind.Client)
{
    public static WaitlistDto From(WaitlistEntry e) => new(
        e.Id.Value,
        e.SubjectId,
        e.SlotId.Value,
        e.Status.ToString(),
        e.Position,
        e.JoinedAtUtc,
        e.PromotedAtUtc,
        e.RemovedAtUtc,
        e.RemovalReasonCode,
        e.TenantId.Value,
        e.SubjectKind);
}
