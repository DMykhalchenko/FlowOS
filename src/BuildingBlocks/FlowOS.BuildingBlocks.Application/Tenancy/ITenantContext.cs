// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.BuildingBlocks.Application.Tenancy;

public interface ITenantContext
{
    TenantScope Scope { get; }

    bool HasTenant => Scope.IsTenantScope;

    TenantId TenantId => Scope.TenantId ?? throw new InvalidOperationException("Tenant scope is not available.");
}
