// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Tenancy;

public interface ITenantOwned
{
    TenantId TenantId { get; }
}
