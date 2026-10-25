// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// #8266 c — one «Чернетка» of a request, as its author reopens it. StartUtc/EndUtc/Capacity are null for a draft saved before they were given. The studio is the one the draft names
// (the organiser), never a caller's claim.
public sealed record HostingRequestDraftDetailDto(
    ScheduleSlotId Id,
    TenantId StudioTenantId,
    string Title,
    DateTimeOffset? StartUtc,
    DateTimeOffset? EndUtc,
    int? Capacity,
    string? Discipline,
    long? PriceKopecks,
    string? Description,
    ClassFormat Format,
    string? MeetingLink,
    PaymentTerms PaymentTerms,
    DateTimeOffset UpdatedAt);

// The actor comes from the session. A draft that is missing, is not a request draft, is not hers, or has been sent reads as null — the same answer for every case, because there is
// nothing the caller should be told apart (GetSlotForEditHandler's rule for a venue-less slot).
public sealed record GetOwnHostingRequestDraftQuery(ScheduleSlotId DraftId, PlatformActorId ActorId);

public sealed class GetOwnHostingRequestDraftHandler
{
    private readonly IScheduleSlotRepository _slots;

    public GetOwnHostingRequestDraftHandler(IScheduleSlotRepository slots) => _slots = slots;

    public async Task<HostingRequestDraftDetailDto?> HandleAsync(GetOwnHostingRequestDraftQuery query, CancellationToken cancellationToken)
    {
        var slot = await _slots.FindByIdAsync(query.DraftId, cancellationToken).ConfigureAwait(false);
        if (slot is null
            || !slot.IsHostingRequestDraft
            || slot.Owner.Id != query.ActorId.Value
            || slot.Status != ScheduleSlotStatus.Draft
            || !slot.CreationPending)
            return null;

        return new HostingRequestDraftDetailDto(
            slot.Id,
            new TenantId(slot.Organizer.Id),
            slot.Title,
            slot.TimeRange?.StartUtc,
            slot.TimeRange?.EndUtc,
            slot.Capacity,
            slot.Discipline,
            slot.PriceKopecks,
            slot.Description,
            slot.Format,
            slot.MeetingLink?.Value,
            slot.PaymentTerms,
            slot.UpdatedAt);
    }
}
