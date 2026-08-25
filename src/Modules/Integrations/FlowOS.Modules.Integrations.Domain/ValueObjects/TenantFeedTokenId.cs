// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Domain.ValueObjects;

public readonly record struct TenantFeedTokenId(Guid Value)
{
    public static TenantFeedTokenId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString();
}
