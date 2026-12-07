// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Leasing;

namespace FlowOS.Tests.Component;

internal sealed class FakeSpaceHallSeekClient(params SpaceHallSeekRow[] rows) : ISpaceHallSeekClient
{
    public List<SpaceHallSeekOfferChoice> Offers { get; } = [];

    public Task<IReadOnlyList<SpaceHallSeekRow>> ListAsync(TenantId tenant, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<SpaceHallSeekRow>>(rows);

    public Task OfferAsync(TenantId tenant, SpaceHallSeekOfferChoice choice, CancellationToken cancellationToken)
    {
        Offers.Add(choice);
        return Task.CompletedTask;
    }
}
