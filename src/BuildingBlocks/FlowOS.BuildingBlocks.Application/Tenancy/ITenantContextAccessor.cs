// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Application.Tenancy;

public interface ITenantContextAccessor
{
    ITenantContext Current { get; }

    IDisposable BeginScope(TenantScope scope);
}
