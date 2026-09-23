// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Subscriptions;

public sealed class SubscriptionSubjectDisplayNameResolver : ISubscriptionSubjectDisplayNameResolver
{
    private readonly PlatformDbContext _db;

    public SubscriptionSubjectDisplayNameResolver(PlatformDbContext db) => _db = db;

    public Task<string?> ResolveAsync(SubscriptionSubject subject, CancellationToken cancellationToken) => subject.Kind switch
    {
        SubscriptionSubjectKind.Studio => _db.Tenants
            .Where(t => t.Id == new TenantId(subject.Id))
            .Select(t => t.Name)
            .FirstOrDefaultAsync(cancellationToken),
        _ => Task.FromResult<string?>(null),
    };
}
