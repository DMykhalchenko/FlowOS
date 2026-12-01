// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Payments.Infrastructure.Persistence;

public sealed class PractitionerPaymentPolicyRepository : IPractitionerPaymentPolicyRepository
{
    private readonly PaymentsDbContext _db;

    public PractitionerPaymentPolicyRepository(PaymentsDbContext db) => _db = db;

    public Task<PractitionerPaymentPolicy?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => _db.PractitionerPaymentPolicies.FirstOrDefaultAsync(p => p.ActorId == actorId, cancellationToken);

    public Task AddAsync(PractitionerPaymentPolicy policy, CancellationToken cancellationToken)
    {
        _db.PractitionerPaymentPolicies.Add(policy);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
