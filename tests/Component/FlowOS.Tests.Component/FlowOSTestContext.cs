using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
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

        // Mirror the app's cross-cutting localization DI so any component/layout that embeds a
        // localized control (e.g. FlowLanguageSwitcher in the header) renders under bUnit.
        Services.AddLogging();
        Services.AddLocalization(options => options.ResourcesPath = "Resources");

        // FlowIcon injects IIconRegistry; register the real singleton so any component that
        // uses FlowIcon (directly or transitively) can render without injection errors.
        Services.AddSingleton<IIconRegistry, IconRegistry>();

        // DiscoverPage and FlowFeed inject IActiveFeedStore; register a no-op stub so
        // components render without requiring the real StudentFeedSource → IStudentClient chain.
        Services.AddScoped<IActiveFeedStore, NullActiveFeedStore>();
    }

    private sealed class NullActiveFeedStore : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);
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
