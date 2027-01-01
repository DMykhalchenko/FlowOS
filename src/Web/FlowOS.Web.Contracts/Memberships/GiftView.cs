// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Memberships;

/// <summary>Which of the boards `GiftRedeem*` a gift reads as (D52-X39c, #11551).</summary>
public enum GiftView
{
    /// <summary>The text is not a code, or no gift has it.</summary>
    Unknown,

    /// <summary>The address asked too often; whether the code exists is not told.</summary>
    TooMany,

    /// <summary>It can be activated.</summary>
    Offer,

    /// <summary>It can be activated by someone, but not now: the space is suspended, or the viewer is blocked there. The gift does not burn.</summary>
    Blocked,

    /// <summary>This very press made the membership.</summary>
    Activated,

    /// <summary>The viewer activated it earlier.</summary>
    Mine,

    /// <summary>It was activated from another account (or the viewer is not signed in).</summary>
    Taken,

    Expired,

    Refunded,

    /// <summary>The viewer is the teacher who sells it: there is nothing for them to activate.</summary>
    Own,
}
