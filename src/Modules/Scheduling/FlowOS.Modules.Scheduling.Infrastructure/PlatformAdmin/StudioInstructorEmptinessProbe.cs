// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Scheduling.Infrastructure.PlatformAdmin;

/// <summary>#6078. <c>LinkedActorId</c> (DEC-032) is null until the practitioner accepts a StudioCollaboration — an unlinked roster row is nobody's account data, so only a linked one counts.</summary>
public sealed class StudioInstructorEmptinessProbe : IEmptinessProbe
{
    private readonly SchedulingDbContext _db;

    public StudioInstructorEmptinessProbe(SchedulingDbContext db) => _db = db;

    public string SourceName => "Scheduling.StudioInstructor";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.StudioInstructors
            .AnyAsync(i => i.LinkedActorId.HasValue && i.LinkedActorId.Value == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
