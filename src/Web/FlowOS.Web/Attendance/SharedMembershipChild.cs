// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Web.Attendance;

/// <summary>
/// #13667, DEC-451 — a child without an account is on the roster and their visit is drawn from the family's membership. Their trust subject is DEC-057's tenant surrogate
/// (the client card). Only a CHILD MEMBER of the booking's own membership: any other client with no account is handled as before.
/// </summary>
public static class SharedMembershipChild
{
    public static async Task<bool> IsAsync(IMembershipRepository memberships, TenantId tenant, Guid? membershipId, Guid clientId, CancellationToken cancellationToken)
    {
        if (membershipId is not { } id)
            return false;

        var membership = await memberships.FindAsync(new MembershipId(id), tenant, cancellationToken).ConfigureAwait(false);
        return membership?.Members.Any(m => m.IsChild && m.ClientId.Value == clientId) == true;
    }
}
