// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;

namespace FlowOS.Modules.Payments.Application.Commands;

public sealed record IssueDiscountCouponCommand(TenantId TenantId, Guid ClientId, int Percent, Guid SourceGrantId);

// #8074 — the fulfilment of a reward rule that gives a discount. Idempotent on the grant; two deliveries at once are settled by the unique index.
public sealed class IssueDiscountCouponHandler
{
    private readonly IDiscountCouponRepository _coupons;
    private readonly TimeProvider _clock;

    public IssueDiscountCouponHandler(IDiscountCouponRepository coupons, TimeProvider clock)
    {
        _coupons = coupons;
        _clock = clock;
    }

    public async Task<bool> HandleAsync(IssueDiscountCouponCommand command, CancellationToken cancellationToken)
    {
        if (await _coupons.ExistsForGrantAsync(command.TenantId, command.SourceGrantId, cancellationToken).ConfigureAwait(false))
            return false;

        await _coupons.AddAsync(
            DiscountCoupon.Issue(command.TenantId, command.ClientId, command.Percent, command.SourceGrantId, _clock.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
        try
        {
            await _coupons.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await _coupons.AbandonUnitOfWorkAsync().ConfigureAwait(false);
            throw;
        }

        return true;
    }
}
