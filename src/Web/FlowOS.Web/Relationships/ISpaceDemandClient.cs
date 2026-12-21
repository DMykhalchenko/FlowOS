// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Relationships;

// ADR-0014 (#2454/#3154): the handler is resolved from a fresh child scope per call, so two components of one circuit never share one DbContext.
public sealed class SpaceDemandClient : ISpaceDemandClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public SpaceDemandClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<SpaceDemandDto> GetAsync(PlatformActorId actor, TenantId space, string timeZoneId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetSpaceDemandHandler>()
            .HandleAsync(new GetSpaceDemandQuery(actor, space, timeZoneId), cancellationToken).ConfigureAwait(false);
    }
}
