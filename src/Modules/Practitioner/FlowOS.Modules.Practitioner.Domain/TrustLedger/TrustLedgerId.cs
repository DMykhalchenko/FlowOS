// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.TrustLedger;

public readonly record struct TrustLedgerId(Guid Value)
{
    public static TrustLedgerId New() => new(Guid.NewGuid());
    public static TrustLedgerId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}
