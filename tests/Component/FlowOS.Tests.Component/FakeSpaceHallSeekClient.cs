// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Leasing;

namespace FlowOS.Tests.Component;

internal sealed class FakeSpaceHallSeekClient(params SpaceHallSeekRow[] rows) : ISpaceHallSeekClient
{
    public Task<IReadOnlyList<SpaceHallSeekRow>> ListAsync(TenantId tenant, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<SpaceHallSeekRow>>(rows);
}
