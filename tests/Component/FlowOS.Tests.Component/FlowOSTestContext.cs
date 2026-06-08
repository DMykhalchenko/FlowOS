using System.Security.Claims;
using Bunit;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FlowOS.Tests.Component;

public abstract class FlowOSTestContext : BunitContext
{
    protected FlowOSTestContext()
    {
        Services.AddAuthorization(options =>
            options.AddPolicy(AuthorizationPolicies.StudioStaff, p => p.RequireAuthenticatedUser()));
        Services.RemoveAll<IAuthorizationService>();
        Services.AddSingleton<IAuthorizationService, AllowAuthorizationService>();
    }

    internal sealed class AllowAuthorizationService : IAuthorizationService
    {
        public Task<AuthorizationResult> AuthorizeAsync(
            ClaimsPrincipal user,
            object? resource,
            IEnumerable<IAuthorizationRequirement> requirements)
            => Task.FromResult(AuthorizationResult.Success());

        public Task<AuthorizationResult> AuthorizeAsync(
            ClaimsPrincipal user,
            object? resource,
            string policyName)
            => Task.FromResult(AuthorizationResult.Success());
    }
}
