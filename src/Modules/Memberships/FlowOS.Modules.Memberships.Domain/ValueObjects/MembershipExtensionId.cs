// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Memberships.Domain.ValueObjects;

// One extension of one membership, as the payment for it knows it: minted when the studio opens «Продовжити», carried on the payment's order, and the key of
// the record that says the extension was paid for (#9826).
public readonly record struct MembershipExtensionId(Guid Value)
{
    public static MembershipExtensionId New() => new(Guid.NewGuid());
}
