using System.Security.Claims;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// Components under test use <AuthorizeView Policy="studio.staff" />. The policy must be
// registered in the test DI or the policy provider throws before any decision is made;
// the actual allow/deny decision comes from the injected IAuthorizationService.
internal static class AuthorizationTestSetup
{
    public static void AddStudioStaffPolicy(this IServiceCollection services) =>
        services.AddAuthorizationCore(options =>
            options.AddPolicy(AuthorizationPolicies.StudioStaff, policy => policy.RequireAuthenticatedUser()));

    public sealed class AllowAuthorizationService : IAuthorizationService
    {
        public Task<AuthorizationResult> AuthorizeAsync(
            ClaimsPrincipal user, object? resource, IEnumerable<IAuthorizationRequirement> requirements)
            => Task.FromResult(AuthorizationResult.Success());

        public Task<AuthorizationResult> AuthorizeAsync(
            ClaimsPrincipal user, object? resource, string policyName)
            => Task.FromResult(AuthorizationResult.Success());
    }
}
