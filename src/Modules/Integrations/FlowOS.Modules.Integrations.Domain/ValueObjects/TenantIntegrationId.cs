// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Domain.ValueObjects;

public readonly record struct TenantIntegrationId(Guid Value)
{
    public static TenantIntegrationId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString();
}
