// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Conversations.Application;
using FlowOS.Modules.Scheduling.Application.Queries;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;
using SchedulingSlotId = FlowOS.Modules.Scheduling.Domain.ValueObjects.ScheduleSlotId;

namespace FlowOS.Web.Conversations;

// DEC-416: the leader of a class writes as the space to the people booked on THAT class and to nobody else. A composition in Web because
// only here are Scheduling (whose class, whose leader), Booking (who holds a seat) and CRM (who has an account) all visible.
public sealed class ClassBroadcastAuthority : IClassBroadcastAuthority
{
    private readonly IScheduleSlotRepository _slots;
    private readonly IsActorSlotInstructorHandler _leader;
    private readonly IBookingRepository _bookings;
    private readonly IClientRepository _clients;

    public ClassBroadcastAuthority(
        IScheduleSlotRepository slots, IsActorSlotInstructorHandler leader, IBookingRepository bookings, IClientRepository clients)
    {
        _slots = slots;
        _leader = leader;
        _bookings = bookings;
        _clients = clients;
    }

    public async Task<bool> MayBroadcastAsync(
        PlatformActorId actor, TenantId space, Guid classId, PlatformActorId recipient, CancellationToken cancellationToken)
    {
        if (await _slots.FindAsync(new SchedulingSlotId(classId), space, cancellationToken).ConfigureAwait(false) is null)
            return false;

        if (!await _leader.HandleAsync(new IsActorSlotInstructorQuery(new SchedulingSlotId(classId), actor), cancellationToken).ConfigureAwait(false))
            return false;

        var bookings = await _bookings.GetBySlotAsync(space, new BookingSlotId(classId), cancellationToken).ConfigureAwait(false);
        var clientIds = bookings
            .Where(b => b.Status == BookingStatus.Confirmed && b.SubjectKind == BookingSubjectKind.Client)
            .Select(b => new CrmClientId(b.SubjectId))
            .Distinct()
            .ToList();
        if (clientIds.Count == 0)
            return false;

        var clients = await _clients.GetByIdsAsync(space, clientIds, cancellationToken).ConfigureAwait(false);
        return clients.Any(c => c.LinkedActorId == recipient);
    }
}
