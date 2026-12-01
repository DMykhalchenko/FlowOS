// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Memberships.Domain.ValueObjects;

/// <summary>
/// Where a gift stands (D52-X39). Persisted as a STRING, so a value may be added anywhere and renamed without renumbering anything stored; none of them is ever read back as an ordinal.
/// <see cref="Expired"/> is a STATE, not the absence of a membership: an unactivated gift past its date is stored as Expired by a sweep and created no membership.
/// </summary>
public enum GiftState
{
    /// <summary>Bought and paid, waiting for the recipient to activate it.</summary>
    Issued,

    /// <summary>The recipient pressed «Активувати»: an ordinary membership in their name exists and the gift is spent.</summary>
    Activated,

    /// <summary>Past its date unactivated; no membership was created and the money goes back to the buyer as an ordinary prepayment.</summary>
    Expired,

    /// <summary>The buyer was paid back; the gift can no longer be activated.</summary>
    Refunded,
}
