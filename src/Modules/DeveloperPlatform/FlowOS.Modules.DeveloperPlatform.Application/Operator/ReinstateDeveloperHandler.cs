// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.DeveloperPlatform.Application.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;

namespace FlowOS.Modules.DeveloperPlatform.Application.Operator;

public sealed class ReinstateDeveloperHandler(IDeveloperAccountRepository developers, TimeProvider clock)
{
    public async Task HandleAsync(OperatorContext @operator, DeveloperAccountId developerId, string reason, CancellationToken cancellationToken)
    {
        var account = await developers.RequireAsync(developerId, cancellationToken).ConfigureAwait(false);
        account.ReinstateByOperator(@operator.Actor, reason, clock.GetUtcNow());
        await developers.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
