// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Shared;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Feed;
using FlowOS.Web.Student;
using Bunit.TestDoubles;
using NSubstitute;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #6823 — a Host+Teacher account opening /me/feed?group=bookings&view=interest on a fresh circuit sees
// «Запити» without having to re-select the facet (D52-E14: the cell's one view since «Бронювання» and «Черга» left it). The
// circuit starts with no active facet (MainLayout restores the stored one asynchronously), so the page must not settle the
// request on the Host ring, which has no such cell at all and would land on the schedule.
public sealed class FeedPageInterestFirstLoadTests : FlowOSTestContext
{
    public FeedPageInterestFirstLoadTests()
    {
        foreach (var module in new[] { "feed-focus", "feed-prefs", "flow-ring" })
            JSInterop.SetupModule($"./js/{module}.js?v={AssetVersion.Current}").Mode = JSRuntimeMode.Loose;
    }

    private const string InterestEmpty = "No one has asked you for a session yet.";

    [Fact]
    public void Control_TeacherActiveBeforeRender_ShowsTheInterestCell()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new PolicyFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(Substitute.For<IFeedAssistProvider>());
        Services.AddSingleton<IStudentClient>(Substitute.For<IStudentClient>());
        ViewAs(AppFacet.Teacher);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, FlowOSRoles.Teacher),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
        ], "test"));

        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/feed?group=bookings&view=interest");
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        Eventually(() => cut.FindAll(".fd-empty-msg").Any(m => m.TextContent.Contains(InterestEmpty, StringComparison.Ordinal)));
    }

    // The axis is read through the filter row (S2b), which is a click on a page that is still loading: a click can land on a handler a render has just replaced, and a failed
    // WaitForAssertion is only retried by the NEXT render — a page that has settled never renders again. So the wait polls on a clock instead.
    private static void Eventually(Func<bool> condition)
    {
        var until = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < until)
        {
            try
            {
                if (condition())
                    return;
            }
            catch (Exception e) when (e.GetType().Name is "UnknownEventHandlerIdException" or nameof(InvalidOperationException) or nameof(ArgumentException))
            {
            }

            Thread.Sleep(50);
        }

        Assert.True(condition());
    }

    // A store whose group load can be held at a gate: `Entered` counts loads that have started, `InFlight` those not yet finished, and `Open()` lets every
    // held and later load through. Un-gated (the default) it answers at once, as the other tests in this file expect.
    private sealed class PolicyFeedStore(bool gated = false) : IActiveFeedStore
    {
        private static readonly Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> Empty =
            (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _entered;
        private int _inFlight;

        public int Entered => Volatile.Read(ref _entered);

        public int InFlight => Volatile.Read(ref _inFlight);

        public void Open() => _gate.TrySetResult();

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId) => Empty;

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles) => Empty;

        public async Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
        {
            Interlocked.Increment(ref _inFlight);
            Interlocked.Increment(ref _entered);
            try
            {
                if (gated)
                    await _gate.Task;
                return [.. FeedGroupPolicy.Resolve(roles).Select(Bind)];
            }
            finally
            {
                Interlocked.Decrement(ref _inFlight);
            }
        }

        private static FeedGroup Bind(FeedGroupDescriptor d) => new(d.Id, d.LabelKey, d.AllowsCreate, d.Role, Empty,
            d.ViewId, d.SubViews is { Count: > 0 } v ? [.. v.Select(Bind)] : null);
    }
}
