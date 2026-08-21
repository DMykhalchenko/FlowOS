// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Billing;

public sealed class BillingReceiptEmailResolver : IBillingReceiptEmailResolver
{
    private readonly PlatformDbContext _db;

    public BillingReceiptEmailResolver(PlatformDbContext db) => _db = db;

    public async Task<string?> ResolveAsync(SubscriptionSubject subject, CancellationToken cancellationToken)
    {
        return subject.Kind switch
        {
            SubscriptionSubjectKind.Studio => await _db.Tenants
                .Where(t => t.Id == new TenantId(subject.Id))
                .Select(t => t.BillingContactEmail)
                .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false) is { } email
                    ? email.Value
                    : null,
            SubscriptionSubjectKind.Practitioner => await _db.Users
                .Where(u => u.Id == subject.Id)
                .Select(u => u.Email)
                .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false),
            _ => null,
        };
    }
}
