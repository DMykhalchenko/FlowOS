// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Authorization;

namespace FlowOS.Web.Security;

/// <summary>
/// The role requirements behind every <see cref="AuthorizationPolicies"/> name.
/// </summary>
/// <remarks>
/// Extracted from <c>Program.cs</c> so the rules can be ASSERTED rather than only registered (#3567).
/// A policy defined inline in the host's startup path is reachable by nothing but the running
/// application: "Host cannot publish the platform's Privacy Policy" is then a claim held up by reading
/// the file, and a later edit that widens it fails no test.
/// </remarks>
public static class FlowOSAuthorizationPolicies
{
    public static void Configure(AuthorizationOptions options)
    {
        options.AddPolicy(AuthorizationPolicies.StudioStaff, policy =>
        {
            policy.RequireAuthenticatedUser();
            policy.RequireRole(FlowOSRoles.Host);
        });
        options.AddPolicy(AuthorizationPolicies.SpaceOwner, policy =>
        {
            policy.RequireAuthenticatedUser();
            policy.RequireRole(FlowOSRoles.Host);
            policy.AddRequirements(new SpaceOwnerRequirement());
        });
        options.AddPolicy(AuthorizationPolicies.Practitioner, policy =>
        {
            policy.RequireAuthenticatedUser();
            policy.RequireRole(FlowOSRoles.Teacher);
        });
        options.AddPolicy(AuthorizationPolicies.PractitionerOrHost, policy =>
        {
            policy.RequireAuthenticatedUser();
            policy.RequireRole(FlowOSRoles.Teacher, FlowOSRoles.Host);
        });
        // Host is NOT accepted — a Host runs a studio, and a studio is a tenant. Letting one edit the
        // platform's legal instruments is the TenantId defect arriving through authorization instead of
        // through the model (DEC-075). See AuthorizationPolicies.PlatformAdmin.
        options.AddPolicy(AuthorizationPolicies.PlatformAdmin, policy =>
        {
            policy.RequireAuthenticatedUser();
            policy.RequireRole(FlowOSRoles.PlatformOwner, FlowOSRoles.PlatformAdmin);
        });
        options.AddPolicy(AuthorizationPolicies.PlatformLegal, policy =>
        {
            policy.RequireAuthenticatedUser();
            policy.RequireRole(FlowOSRoles.PlatformOwner, FlowOSRoles.PlatformAdmin, FlowOSRoles.PlatformLegal);
        });
        AddPlatformLevel(options, AuthorizationPolicies.PlatformSupport, FlowOSRoles.SupportAdmin);
        AddPlatformLevel(options, AuthorizationPolicies.PlatformOperator, FlowOSRoles.PlatformOperator);
        AddPlatformLevel(options, AuthorizationPolicies.PlatformOwner, FlowOSRoles.PlatformOwner);
    }

    private static void AddPlatformLevel(AuthorizationOptions options, string policyName, string lowestRole)
    {
        options.AddPolicy(policyName, policy =>
        {
            policy.RequireAuthenticatedUser();
            policy.RequireRole(PlatformRoleHierarchy.AtOrAbove(lowestRole));
        });
    }
}
