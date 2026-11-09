// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Scheduling;

// #8317 — «Із ваших занять» of the space's disciplines (board SpaceDisc): what the studio's own classes already carry.
public interface ISpaceTaughtDisciplinesClient
{
    Task<IReadOnlyList<string>> GetAsync(TenantId tenantId, CancellationToken cancellationToken);
}

// Resolves the reader per operation from a fresh DI child scope (ADR-0014): the body shares a circuit-scoped DbContext with the rest of the settings page otherwise.
public sealed class SpaceTaughtDisciplinesClient : ISpaceTaughtDisciplinesClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public SpaceTaughtDisciplinesClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<string>> GetAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ITenantTaughtDisciplinesReader>().GetAsync(tenantId, cancellationToken).ConfigureAwait(false);
    }
}
