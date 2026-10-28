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
// «Інтерес» without having to re-select the facet. The circuit starts with no active facet (MainLayout
// restores the stored one asynchronously), so the page must not settle the request on the Host ring,
// which carries «Бронювання» but never the Teacher-only «Інтерес» sub-view.
public sealed class FeedPageInterestFirstLoadTests : FlowOSTestContext
{
    public FeedPageInterestFirstLoadTests()
    {
        foreach (var module in new[] { "feed-focus", "feed-prefs", "flow-ring" })
            JSInterop.SetupModule($"./js/{module}.js?v={AssetVersion.Current}").Mode = JSRuntimeMode.Loose;
    }

    private const string InterestLabel = "Interest";

    [Fact]
    public void HostAndTeacher_RequestingInterest_OnFreshCircuit_ShowsTheInterestSegmentOnceTeacherIsRestored()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new PolicyFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(Substitute.For<IFeedAssistProvider>());
        Services.AddSingleton<IStudentClient>(Substitute.For<IStudentClient>());
        var facets = Services.GetRequiredService<ActiveFacetState>();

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

        cut.InvokeAsync(() => facets.SetFacet(AppFacet.Teacher));

        Eventually(() => cut.FindComponent<FeedPage>().Options("view").Contains(InterestLabel));
    }

    [Fact]
    public void Control_TeacherActiveBeforeRender_ShowsTheInterestSegment()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new PolicyFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(Substitute.For<IFeedAssistProvider>());
        Services.AddSingleton<IStudentClient>(Substitute.For<IStudentClient>());
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Teacher);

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

        Eventually(() => cut.FindComponent<FeedPage>().Options("view").Contains(InterestLabel));
    }

    // The three orders the restore can land in against the first load, decided by a gate the test holds rather than by sleeping until a clock happens to hit them (#8754):
    // right after Render (before the load has even started), while the load is in flight, and after it has finished.
    public enum RestoreOrder { RightAfterRender, WhileTheLoadIsInFlight, AfterTheLoadFinished }

    [Theory]
    [InlineData(RestoreOrder.RightAfterRender)]
    [InlineData(RestoreOrder.WhileTheLoadIsInFlight)]
    [InlineData(RestoreOrder.AfterTheLoadFinished)]
    public void HostAndTeacher_TeacherRestoredWhileTheFirstLoadIsInFlight_StillShowsTheInterestSegment(RestoreOrder order)
    {
        var store = new PolicyFeedStore(gated: true);
        Services.AddScoped<IActiveFeedStore>(_ => store);
        Services.AddSingleton<IFeedAssistProvider>(Substitute.For<IFeedAssistProvider>());
        Services.AddSingleton<IStudentClient>(Substitute.For<IStudentClient>());
        var facets = Services.GetRequiredService<ActiveFacetState>();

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

        switch (order)
        {
            case RestoreOrder.RightAfterRender:
                cut.InvokeAsync(() => facets.SetFacet(AppFacet.Teacher));
                store.Open();
                break;
            case RestoreOrder.WhileTheLoadIsInFlight:
                Eventually(() => store.Entered > 0);
                Assert.True(store.InFlight > 0); // the order under test was reached, not assumed: the first load is still held at the gate
                cut.InvokeAsync(() => facets.SetFacet(AppFacet.Teacher));
                store.Open();
                break;
            case RestoreOrder.AfterTheLoadFinished:
                Eventually(() => store.Entered > 0);
                store.Open();
                Eventually(() => store.InFlight == 0);
                Assert.True(store.Entered > 0); // and here the first load has finished before the restore lands
                cut.InvokeAsync(() => facets.SetFacet(AppFacet.Teacher));
                break;
        }

        Eventually(() => cut.FindComponent<FeedPage>().Options("view").Contains(InterestLabel));
        // «Still shows» once the page has settled: every load the store was asked for has finished, so nothing later can take the segment away.
        Eventually(() => store.InFlight == 0);
        cut.InvokeAsync(() => { });
        Assert.Contains(InterestLabel, cut.FindComponent<FeedPage>().Options("view"));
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
