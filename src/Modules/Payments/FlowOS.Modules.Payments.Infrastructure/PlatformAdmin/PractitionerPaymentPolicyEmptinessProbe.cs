// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Payments.Infrastructure.PlatformAdmin;

/// <summary>#11745. Keyed by <c>ActorId</c> directly (one row per person) — any row means the person set payment rules of her own.</summary>
public sealed class PractitionerPaymentPolicyEmptinessProbe : IEmptinessProbe
{
    private readonly PaymentsDbContext _db;

    public PractitionerPaymentPolicyEmptinessProbe(PaymentsDbContext db) => _db = db;

    public string SourceName => "Payments.PractitionerPaymentPolicy";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.PractitionerPaymentPolicies
            .AnyAsync(p => p.ActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
