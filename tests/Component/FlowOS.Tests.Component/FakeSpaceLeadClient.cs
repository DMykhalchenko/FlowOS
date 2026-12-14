// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Relationships;

namespace FlowOS.Tests.Component;

internal sealed class FakeSpaceLeadClient(params DemandLeadClass[] classes) : ISpaceLeadClient
{
    public Task<IReadOnlyList<DemandLeadClass>> GetClassesAsync(TenantId space, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<DemandLeadClass>>(classes);
}
