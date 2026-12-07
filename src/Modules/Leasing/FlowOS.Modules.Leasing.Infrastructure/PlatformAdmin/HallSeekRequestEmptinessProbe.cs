// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Leasing.Infrastructure.PlatformAdmin;

/// <summary>#12320. Any <c>HallSeekRequest</c> the teacher sent, whatever its status — a request is a record that person exists in, so an
/// account that sent one is not empty.</summary>
public sealed class HallSeekRequestEmptinessProbe : IEmptinessProbe
{
    private readonly LeasingDbContext _db;

    public HallSeekRequestEmptinessProbe(LeasingDbContext db) => _db = db;

    public string SourceName => "Leasing.HallSeekRequest";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.HallSeekRequests
            .AnyAsync(r => r.TeacherActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
