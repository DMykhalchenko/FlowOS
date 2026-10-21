// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// A hall of the studio, as the confirm sheet offers it: it fits the class when its capacity holds the seats (CreateHostedClass refuses one too small,
// schedule.slot_capacity_exceeds_hall) and is free when no live class of the studio overlaps the window in it (#3352's check).
public sealed record HostingRequestHallOption(HallId Id, string Name, int Capacity, bool Fits, bool IsFree);

// What the studio sees of a request addressed to it (board HostingRequest): the class asked for, who asks, and the halls it could give. The requester is named by her
// actor id only — the name is composed by the Web layer, which owns the cross-module read.
public sealed record HostingRequestForStudioDto(
    SlotHostingRequestId Id,
    SlotHostingStatus Status,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Seats,
    string Discipline,
    long? PriceKopecks,
    ClassFormat Format,
    PlatformActorId RequesterActorId,
    IReadOnlyList<HostingRequestHallOption> Halls);

public sealed record GetHostingRequestForStudioQuery(TenantId StudioTenant, SlotHostingRequestId RequestId);

// The tenant scope IS the enforcement: only the target studio's own requests are found, so the requester and everyone else read «not found».
public sealed class GetHostingRequestForStudioHandler
{
    private readonly ISlotHostingRequestRepository _requests;
    private readonly IHallRepository _halls;
    private readonly IScheduleSlotRepository _slots;

    public GetHostingRequestForStudioHandler(ISlotHostingRequestRepository requests, IHallRepository halls, IScheduleSlotRepository slots)
    {
        _requests = requests;
        _halls = halls;
        _slots = slots;
    }

    public async Task<HostingRequestForStudioDto?> HandleAsync(GetHostingRequestForStudioQuery query, CancellationToken cancellationToken)
    {
        var request = await _requests.FindAsync(query.StudioTenant, query.RequestId, cancellationToken).ConfigureAwait(false);
        if (request is null)
            return null;

        var halls = new List<HostingRequestHallOption>();
        foreach (var hall in await _halls.GetByTenantAsync(query.StudioTenant, cancellationToken).ConfigureAwait(false))
        {
            var overlapping = await _slots
                .GetOverlappingAsync(query.StudioTenant, request.ProposedRange.StartUtc, request.ProposedRange.EndUtc, hall.Id, null, null, cancellationToken)
                .ConfigureAwait(false);
            halls.Add(new HostingRequestHallOption(hall.Id, hall.Name, hall.Capacity, hall.Capacity >= request.Capacity, overlapping.Count == 0));
        }

        return new HostingRequestForStudioDto(
            request.Id, request.Status, request.Title, request.ProposedRange.StartUtc, request.ProposedRange.EndUtc, request.Capacity, request.Discipline,
            request.PriceKopecks, request.Format, request.RequesterActorId, halls);
    }
}
