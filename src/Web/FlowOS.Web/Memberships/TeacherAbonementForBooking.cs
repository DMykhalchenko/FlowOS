// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Adapters;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Memberships;

/// <summary>
/// #12666 — the abonement a student books a teacher's own class on: the student's valid abonement of THAT teacher (the class owner),
/// the one that ends soonest, on the class's studio-local day — the same pick the seal used before a booking recorded one. Picked
/// automatically, as a studio membership is; null with the release flag off, for a studio's class, or with nothing valid.
/// Read in its own scope (ADR-0014): the booking handler that records it takes the slot's capacity lock in the caller's.
/// </summary>
public sealed class TeacherAbonementForBooking
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IReleaseFlagGate _flags;
    private readonly StudioTime _studioTime;

    public TeacherAbonementForBooking(IServiceScopeFactory scopeFactory, IReleaseFlagGate flags, StudioTime studioTime)
    {
        _scopeFactory = scopeFactory;
        _flags = flags;
        _studioTime = studioTime;
    }

    public async Task<Guid?> FindAsync(ScheduleSlot slot, PlatformActorId student, CancellationToken cancellationToken)
    {
        if (slot.Owner.Kind != SlotOwnerKind.Practitioner || !_flags.IsEnabled(ReleaseFlags.MembershipsTeacherSales))
            return null;

        IReadOnlyList<TeacherMembershipDto> held;
        await using (var scope = _scopeFactory.CreateAsyncScope())
        {
            held = await scope.ServiceProvider.GetRequiredService<GetTeacherMembershipsForStudentsHandler>()
                .HandleAsync(new GetTeacherMembershipsForStudentsQuery(new PlatformActorId(slot.Owner.Id), [student]), cancellationToken)
                .ConfigureAwait(false);
        }

        var day = DateOnly.FromDateTime(_studioTime.ToDisplay(slot.ScheduledRange.StartUtc).Date);
        return TeacherVisitRedemption.Pick(held, student.Value, day)?.Id;
    }
}
