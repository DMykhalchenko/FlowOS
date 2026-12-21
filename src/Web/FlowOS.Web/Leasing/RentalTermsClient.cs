// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Leasing;

public sealed class RentalTermsClient : IRentalTermsClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public RentalTermsClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<RentalTermsDto?> GetAsync(TenantId landlordTenantId, Guid? hallId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<GetRentalTermsHandler>()
            .HandleAsync(new GetRentalTermsQuery(landlordTenantId, hallId), cancellationToken).ConfigureAwait(false);
    }

    public async Task<RentableHallQuotaDto> GetQuotaAsync(TenantId landlordTenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<GetRentableHallQuotaHandler>()
            .HandleAsync(new GetRentableHallQuotaQuery(landlordTenantId), cancellationToken).ConfigureAwait(false);
    }

    public async Task<RentableHallQuotaDto> GetNewSpaceQuotaAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<GetNewSpaceRentableHallQuotaHandler>()
            .HandleAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<RentalTermsDto> SaveAsync(TenantId landlordTenantId, RentalTermsForm input, CancellationToken cancellationToken)
    {
        await using (var write = _scopeFactory.CreateAsyncScope())
        {
            await write.ServiceProvider.GetRequiredService<SetRentalTermsHandler>()
                .HandleAsync(input.ToCommand(landlordTenantId), cancellationToken).ConfigureAwait(false);
        }

        // Read back in a SECOND scope, so the row is what the store holds and not the tracked instance the save just touched.
        return (await GetAsync(landlordTenantId, input.HallId, cancellationToken).ConfigureAwait(false))!;
    }

    public async Task CheckForNewHallAsync(TenantId landlordTenantId, RentalTermsForm input, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        await scope.ServiceProvider.GetRequiredService<CheckNewHallRentalTermsHandler>()
            .HandleAsync(new CheckNewHallRentalTermsQuery(landlordTenantId, input), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Guid>> GetRentableHallIdsAsync(TenantId landlordTenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<GetRentableHallIdsHandler>()
            .HandleAsync(new GetRentableHallIdsQuery(landlordTenantId), cancellationToken).ConfigureAwait(false);
    }
}
