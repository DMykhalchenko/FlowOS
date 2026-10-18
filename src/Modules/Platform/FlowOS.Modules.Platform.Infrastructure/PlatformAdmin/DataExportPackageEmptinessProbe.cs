// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.PlatformAdmin;

/// <summary>#6078. Any export package built for this actor's own account (DEC-011 (only its InstructorAssignment part is DEC-031's) — platform-scoped, the dossier spans every tenant the person takes part in).</summary>
public sealed class DataExportPackageEmptinessProbe : IEmptinessProbe
{
    private readonly PlatformDbContext _db;

    public DataExportPackageEmptinessProbe(PlatformDbContext db) => _db = db;

    public string SourceName => "Platform.DataExportPackage";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.DataExportPackages
            .AnyAsync(p => p.ActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
