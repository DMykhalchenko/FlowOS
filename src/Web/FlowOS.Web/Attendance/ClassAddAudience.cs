// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Attendance;

// Who may add a person to a class (EventDetail canon, #6362): before the start, a Host of the studio or the class's
// teacher — the #6125 audience plus the teacher; from the start, the conductor only (DEC-147). Never a cancelled class.
// #6397 — the booking's phase 3 asks the same question, so the phone door and its payment cannot drift apart.
internal static class ClassAddAudience
{
    public static async Task<string?> RefusalForAsync(
        IServiceProvider sp, IAttendanceAdminClient attendance, DateTimeOffset now, EventDetailDto detail, PlatformActorId actor,
        CancellationToken cancellationToken)
    {
        if (detail.TenantId is not { } tenantGuid)
            return "schedule.slot_not_found";
        if (detail.Status == "Cancelled")
            return "schedule.slot_cancelled";

        if (now < detail.StartUtc)
        {
            var isTeacher = detail.InstructorActorId == actor.Value;
            var isHost = await sp.GetRequiredService<ITenantHostResolver>()
                .IsHostOfTenantAsync(new TenantId(tenantGuid), actor, cancellationToken).ConfigureAwait(false);
            return isTeacher || isHost ? null : "act.not_conductor";
        }

        return await attendance.MayConductAsync(tenantGuid, detail.SlotId, actor.Value, cancellationToken).ConfigureAwait(false)
            ? null
            : "act.not_conductor";
    }
}
