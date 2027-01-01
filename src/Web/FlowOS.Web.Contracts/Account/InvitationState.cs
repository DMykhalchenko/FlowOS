// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Account;

/// <summary>Why a link does not open, one reason each (board LinkExpired).</summary>
public enum InvitationState
{
    Pending = 0,
    Expired = 1,
    Revoked = 2,
    Accepted = 3,

    /// <summary>A token no space knows; says nothing about whether one ever existed.</summary>
    Unknown = 4,

    /// <summary>The address asked too often; the link was not looked up (board InviteTooMany).</summary>
    TooMany = 5,
}
