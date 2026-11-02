using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Security;

namespace FlowOS.Tests.Component;

// The component-test context allows every policy, so "the person does not hold this role" cannot be shown with it.
// Register this one (last registration wins) to answer from the role claims of the signed-in user, 1:1 with the facet roles.
internal sealed class ClaimsRolePermissionCheck : IClientPermissionCheck
{
    public Task<bool> IsAuthorizedAsync(ClaimsPrincipal user, string policyName) => Task.FromResult(policyName switch
    {
        AuthorizationPolicies.Practitioner => user.IsInRole(FlowOSRoles.Teacher),
        AuthorizationPolicies.StudioStaff => user.IsInRole(FlowOSRoles.Host),
        _ => true,
    });
}
