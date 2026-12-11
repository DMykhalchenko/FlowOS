// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.PlatformAdmin;

public sealed record GetPaymentProviderActivityForOperatorQuery(OperatorContext Operator, PaymentProvider Provider, DateTimeOffset FailuresSinceUtc);

/// <summary>
/// One payment provider's row of the operator's table of providers (DEC-321, D37-I1, #7585): the newest payment it settled or
/// failed, of any studio or teacher, and how many failed since the moment asked for. Counts and a date only, so no read-audit
/// entry (ADR-0022 §2). A callback that never became a payment is not recorded anywhere and so is not counted.
/// </summary>
public sealed class GetPaymentProviderActivityForOperatorHandler
{
    private readonly IPlatformAdminPaymentActivityRepository _payments;

    public GetPaymentProviderActivityForOperatorHandler(IPlatformAdminPaymentActivityRepository payments) => _payments = payments;

    public Task<ProviderActivity> HandleAsync(GetPaymentProviderActivityForOperatorQuery query, CancellationToken cancellationToken)
        => _payments.GetActivityAsync(query.Provider, query.FailuresSinceUtc, cancellationToken);
}
