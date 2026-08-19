// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.TrustLedger;

public readonly record struct TrustLedgerEntryId(Guid Value)
{
    public static TrustLedgerEntryId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString();
}
