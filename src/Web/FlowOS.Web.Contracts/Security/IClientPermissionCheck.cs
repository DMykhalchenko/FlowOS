// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;

namespace FlowOS.Web.Security;

// The shared "can I do X" primitive: one answer for a nav or gate check and for the policy it stands in for.
public interface IClientPermissionCheck
{
    Task<bool> IsAuthorizedAsync(ClaimsPrincipal user, string policyName);
}
