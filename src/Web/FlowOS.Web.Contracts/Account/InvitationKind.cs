// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Account;

/// <summary>Whose invitation a link is (#7528).</summary>
public enum InvitationKind
{
    /// <summary>A teacher invites a person to be their student.</summary>
    Teacher = 0,

    /// <summary>A space invites an instructor.</summary>
    Instructor = 1,

    /// <summary>A space invites its client.</summary>
    Studio = 2,
}
