// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Payments.Domain.Aggregates;

namespace FlowOS.Modules.Payments.Application.Queries;

public interface IPractitionerPaymentPolicyRepository
{
    Task<PractitionerPaymentPolicy?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task AddAsync(PractitionerPaymentPolicy policy, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
