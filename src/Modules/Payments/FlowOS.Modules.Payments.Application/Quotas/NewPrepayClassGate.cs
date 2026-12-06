// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Quotas;

// D52-X66b (2): closed from the moment the teacher's online-payment limit of the month is reached — the same reading «Оплата» shows.
public sealed class NewPrepayClassGate(OnlinePaymentQuota quota) : INewPrepayClassGate
{
    public async Task<bool> IsClosedAsync(PlatformActorId practitioner, CancellationToken cancellationToken) =>
        quota.LimitsOn
        && (await quota.ReadAsync(ConnectionOwner.Practitioner(practitioner), cancellationToken).ConfigureAwait(false)).IsReached;
}
