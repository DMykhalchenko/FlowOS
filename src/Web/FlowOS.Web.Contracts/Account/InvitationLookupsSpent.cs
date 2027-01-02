// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Account;

/// <summary>The word the first-party API answers with when this address opened too many invitations, apart from the person's general limit (#14077).</summary>
public static class InvitationLookupsSpent
{
    public const string Error = "invitation_lookups_spent";
}
