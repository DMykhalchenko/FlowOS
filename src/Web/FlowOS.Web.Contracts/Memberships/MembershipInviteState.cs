// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Memberships;

/// <summary>What an invitation link into a shared membership reads as (DEC-451, board MembershipJoin).</summary>
public enum MembershipInviteState
{
    /// <summary>The text is not a code, or no invitation has it.</summary>
    Unknown,

    /// <summary>Used, withdrawn or out of date, or the membership has nothing left.</summary>
    Gone,

    /// <summary>Every place of the membership is taken.</summary>
    Full,

    AlreadyOn,

    Offer,

    /// <summary>This very press added the person.</summary>
    Joined,

    /// <summary>The space must act first: the person's card there is blocked, erased or merged.</summary>
    Blocked,

    /// <summary>The address asked too often; whether the code exists is not told.</summary>
    TooMany,
}
