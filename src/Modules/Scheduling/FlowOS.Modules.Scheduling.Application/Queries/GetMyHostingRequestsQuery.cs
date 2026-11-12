// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// A request the teacher sent to a foreign studio that nobody has answered yet — a SlotHostingRequest, the aggregate the studio answers (DEC-249). It carries what the author's own sheet draws
// (board HostingRequestAuthor, #8518): the seats, the price and the format of the class she asked for, so opening the sheet needs no second read.
public sealed record MyPendingHostingRequestDto(
    SlotHostingRequestId Id, TenantId StudioTenantId, string Title, DateTimeOffset StartUtc, DateTimeOffset EndUtc, DateTimeOffset RequestedAt, int Seats, long? PriceKopecks, ClassFormat Format);

// The teacher's unsent «Чернетка» of such a request (DEC-373): her own slot, kept by her alone. StartUtc/EndUtc are null for a draft saved before it was given a time.
public sealed record MyHostingRequestDraftDto(
    ScheduleSlotId Id, TenantId StudioTenantId, string Title, DateTimeOffset? StartUtc, DateTimeOffset? EndUtc, DateTimeOffset UpdatedAt);

// What «Календар» draws for the author on the board MyRequestsCalendar (#8265). The dated drafts and the undated ones are returned APART: the dated ones sit on their day, the
// undated ones in the group «Без дати» — which grid day an undated draft touches is the view's call, never the reader's.
public sealed record MyHostingRequestsDto(
    IReadOnlyList<MyPendingHostingRequestDto> Pending,
    IReadOnlyList<MyHostingRequestDraftDto> DatedDrafts,
    IReadOnlyList<MyHostingRequestDraftDto> UndatedDrafts);

// The actor comes from the session, never from a request field: both reads below match on it alone and cross tenants on purpose.
public sealed record GetMyHostingRequestsQuery(PlatformActorId ActorId);

public sealed class GetMyHostingRequestsHandler
{
    private readonly ISlotHostingRequestRepository _requests;
    private readonly IScheduleSlotRepository _slots;

    public GetMyHostingRequestsHandler(ISlotHostingRequestRepository requests, IScheduleSlotRepository slots)
    {
        _requests = requests;
        _slots = slots;
    }

    public async Task<MyHostingRequestsDto> HandleAsync(GetMyHostingRequestsQuery query, CancellationToken cancellationToken)
    {
        var requests = await _requests.ListForRequesterAsync(query.ActorId, cancellationToken).ConfigureAwait(false);
        var drafts = await _slots.ListHostingRequestDraftsAsync(query.ActorId, cancellationToken).ConfigureAwait(false);

        var pending = requests
            .Where(r => r.Status == SlotHostingStatus.Pending)
            .OrderBy(r => r.ProposedRange.StartUtc)
            .Select(r => new MyPendingHostingRequestDto(r.Id, r.TenantId, r.Title, r.ProposedRange.StartUtc, r.ProposedRange.EndUtc, r.RequestedAt, r.Capacity, r.PriceKopecks, r.Format))
            .ToList();

        var dtos = drafts
            .Where(d => d.IsHostingRequestDraft)
            .Select(d => new MyHostingRequestDraftDto(d.Id, new TenantId(d.Organizer.Id), d.Title, d.TimeRange?.StartUtc, d.TimeRange?.EndUtc, d.UpdatedAt))
            .ToList();

        return new MyHostingRequestsDto(
            pending,
            [.. dtos.Where(d => d.StartUtc is not null).OrderBy(d => d.StartUtc).ThenByDescending(d => d.UpdatedAt)],
            [.. dtos.Where(d => d.StartUtc is null).OrderByDescending(d => d.UpdatedAt)]);
    }
}
