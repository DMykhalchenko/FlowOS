// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Security;

/// <summary>The host-only registrations of the Security area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class SecurityWebExtensions
{
    public static IServiceCollection AddSecurityWeb(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, FlowOS.Web.Security.SpaceOwnerAuthorizationHandler>();

        services.AddScoped<FlowOS.Web.Security.ISpaceOwnerGuard, FlowOS.Web.Security.SpaceOwnerGuard>();

        services.AddScoped<FlowOS.Web.Security.ISpaceStaffGuard, FlowOS.Web.Security.SpaceStaffGuard>();

        // #5976 / DEC-141 §6 — how fast a security-stamp rotation («sign out everywhere», an operator lock) is noticed:
        // a cookie is re-checked against the account at most this often (Identity's default is 30 MINUTES, which
        // would leave a locked person signed in for half an hour), and an open Blazor circuit re-checks on the same
        // beat. The price is one account read per session per interval, accepted in the decision.
        services.Configure<Microsoft.AspNetCore.Identity.SecurityStampValidatorOptions>(
            o => o.ValidationInterval = FlowOS.Web.Security.FlowOSRevalidatingAuthenticationStateProvider.Interval);

        services.AddScoped<Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider,
            FlowOS.Web.Security.FlowOSRevalidatingAuthenticationStateProvider>();

        return services;
    }
}
