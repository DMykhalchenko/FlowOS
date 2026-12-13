// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// D49-D8 (#7669, DEC-353 item 7) — a class takes its discipline from the list of the person who leads it. The aggregate cannot see another module's profile, so the handlers ask here.
// Whose list is decided by the OWNER of the class, never by whether it has a tenant: a practitioner's class in a rented hall carries the hall studio's TenantId (learned-gotchas).
//  - owned by a practitioner: the owner's list;
//  - owned by a studio: the list of the part's leader, through the roster's linked account — a leader with no linked account, or no leader at all, has no list, so nothing is checked.
// Behind SchedulingOwnDisciplineCheck. With the flag on and no reader wired the check fails closed, like the other optional gates of these handlers.
internal static class TeacherOwnDisciplineGuard
{
    public static async Task EnsureAsync(
        IReleaseFlagGate? flags,
        ITeacherOwnDisciplinesReader? reader,
        IStudioInstructorRepository? roster,
        SlotOwner owner,
        TenantId? tenantId,
        IEnumerable<(string? Discipline, StudioInstructorId? Leader)> checks,
        CancellationToken cancellationToken)
    {
        if (flags?.IsEnabled(ReleaseFlags.SchedulingOwnDisciplineCheck) != true)
            return;

        foreach (var (discipline, leader) in checks)
        {
            if (string.IsNullOrWhiteSpace(discipline))
                continue;

            var actor = await ActorOfAsync(roster, owner, tenantId, leader, cancellationToken).ConfigureAwait(false);
            if (actor is null)
                continue;

            if (reader is null)
                throw new InvalidOperationException(DomainErrorCodes.Schedule.DisciplineNotOwn);

            var list = await reader.GetAsync(actor.Value, cancellationToken).ConfigureAwait(false);
            if (!list.Contains(discipline.Trim(), StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException(DomainErrorCodes.Schedule.DisciplineNotOwn);
        }
    }

    private static async Task<PlatformActorId?> ActorOfAsync(
        IStudioInstructorRepository? roster, SlotOwner owner, TenantId? tenantId, StudioInstructorId? leader, CancellationToken cancellationToken)
    {
        if (owner.Kind == SlotOwnerKind.Practitioner)
            return new PlatformActorId(owner.Id);

        if (leader is not { } leaderId || tenantId is not { } tenant || roster is null)
            return null;

        var instructor = await roster.FindAsync(leaderId, tenant, cancellationToken).ConfigureAwait(false);
        return instructor?.LinkedActorId;
    }
}
