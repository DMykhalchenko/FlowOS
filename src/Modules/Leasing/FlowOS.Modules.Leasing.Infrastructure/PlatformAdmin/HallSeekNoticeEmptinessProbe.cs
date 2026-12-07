// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Leasing.Infrastructure.PlatformAdmin;

/// <summary>#12320 layer 9. Any <c>HallSeekNotice</c> of this actor: the memory that they were told a hall exists is theirs, so an account that was told is not empty.</summary>
public sealed class HallSeekNoticeEmptinessProbe : IEmptinessProbe
{
    private readonly LeasingDbContext _db;

    public HallSeekNoticeEmptinessProbe(LeasingDbContext db) => _db = db;

    public string SourceName => "Leasing.HallSeekNotice";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.HallSeekNotices
            .AnyAsync(n => n.TeacherActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
