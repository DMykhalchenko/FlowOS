// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Payments.Application.PlatformAdmin;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Payments.Infrastructure.PlatformAdmin;

public sealed class PlatformAdminPaymentActivityRepository : IPlatformAdminPaymentActivityRepository
{
    private readonly PaymentsDbContext _db;

    public PlatformAdminPaymentActivityRepository(PaymentsDbContext db) => _db = db;

    public async Task<ProviderActivity> GetActivityAsync(
        PaymentProvider provider, DateTimeOffset failuresSinceUtc, CancellationToken cancellationToken)
    {
        var payments = _db.Payments.AsNoTracking().Where(p => p.Provider == provider);

        var lastCompleted = await payments.MaxAsync(p => p.CompletedAt, cancellationToken).ConfigureAwait(false);
        var lastFailed = await payments.MaxAsync(p => p.FailedAt, cancellationToken).ConfigureAwait(false);
        var failures = await payments.CountAsync(p => p.FailedAt >= failuresSinceUtc, cancellationToken).ConfigureAwait(false);

        return new ProviderActivity(Latest(lastCompleted, lastFailed), failures);
    }

    private static DateTimeOffset? Latest(DateTimeOffset? a, DateTimeOffset? b) => (a, b) switch
    {
        (null, _) => b,
        (_, null) => a,
        _ => a > b ? a : b,
    };
}
