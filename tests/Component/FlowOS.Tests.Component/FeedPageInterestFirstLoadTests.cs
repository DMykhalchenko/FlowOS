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

    // #11642 — an account that holds both roles opens on the space's view, whose ring has no «Запити» but does have the stand-in «Розклад».
    // The live id still names its own cell, so the teaching view is the one shown: the link of «Новий запит на заняття» and the bare one.
    [Theory]
    [InlineData("/me/feed?group=bookings&view=interest")]
    [InlineData("/me/feed?group=bookings")]
    public void TeacherWhoOwnsASpace_OpensTheInterestCell(string url)
    {
        var cut = RenderAs(url, FlowOSRoles.Teacher, FlowOSRoles.Host);

        Eventually(() => cut.FindAll(".fd-empty-msg").Any(m => m.TextContent.Contains(InterestEmpty, StringComparison.Ordinal)));
        Assert.DoesNotContain("group=studio", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    // #11680 — boards FeedInterest / DeskFeedInterest draw the person's name in small capitals above the title «Запити».
    [Fact]
    public void TheHeadOfTheInterestCell_NamesThePersonAboveTheTitle()
    {
        var practitioners = Substitute.For<FlowOS.Web.Practitioner.IPractitionerClient>();
        Services.AddSingleton(practitioners);
        practitioners.GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(call =>
            new FlowOS.Modules.Practitioner.Application.Queries.PractitionerProfileDto(Guid.NewGuid(), call.ArgAt<PlatformActorId>(0).Value, "Олена Коваль", "olena", "Active", [], [], null, null, DateTimeOffset.UnixEpoch));

        var cut = RenderAs("/me/feed?group=bookings&view=interest", FlowOSRoles.Teacher);

        Eventually(() => cut.FindAll(".me-feed-eyebrow").Count == 1);
        Assert.Equal("Олена Коваль", cut.Find(".me-feed-eyebrow").TextContent.Trim());
        Assert.NotNull(cut.Find(".me-feed-eyebrow + .me-feed-title"));
    }

    // #11733 — boards FeedStudiosLeases / FeedStudiosSent and FeedTrust / FeedTrustHistory draw the person's name above the title like FeedInterest; the cells that do not (the schedule) draw none.
    [Theory]
    [InlineData("/me/feed?group=trust", true)]
    [InlineData("/me/feed?group=studio-relations", true)]
    [InlineData("/me/feed?group=studio-relations&view=sent", true)]
    [InlineData("/me/feed?group=schedule", false)]
    public void TheHeadOfTheTrustAndSpacesCells_NamesThePersonAboveTheTitle_AndOtherCellsDoNot(string url, bool eyebrow)
    {
        var practitioners = Substitute.For<FlowOS.Web.Practitioner.IPractitionerClient>();
        Services.AddSingleton(practitioners);
        practitioners.GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(call =>
            new FlowOS.Modules.Practitioner.Application.Queries.PractitionerProfileDto(Guid.NewGuid(), call.ArgAt<PlatformActorId>(0).Value, "Олена Коваль", "olena", "Active", [], [], null, null, DateTimeOffset.UnixEpoch));

        var cut = RenderAs(url, FlowOSRoles.Teacher);

        if (eyebrow)
        {
            Eventually(() => cut.FindAll(".me-feed-eyebrow").Count == 1);
            Assert.Equal("Олена Коваль", cut.Find(".me-feed-eyebrow").TextContent.Trim());
            Assert.NotNull(cut.Find(".me-feed-eyebrow + .me-feed-title"));
        }
        else
        {
            Eventually(() => cut.FindAll(".me-feed-head, .me-space-head, .fd-empty-msg").Count > 0);
            Assert.Empty(cut.FindAll(".me-feed-eyebrow"));
        }
    }

    [Fact]
    public void TheHeadOfTheInterestCell_WithoutAProfile_DrawsNoEyebrow()
    {
        var cut = RenderAs("/me/feed?group=bookings&view=interest", FlowOSRoles.Teacher);

        Eventually(() => cut.FindAll(".fd-empty-msg").Count > 0);
        Assert.Empty(cut.FindAll(".me-feed-eyebrow"));
    }

    // The schedule stays the landing of a link whose cell the person cannot reach, of the retired queue link (the queue is read in the class, D52-E14)
    // and of a stored booking link, which names a booking and not a request.
    [Theory]
    [InlineData("/me/feed?group=bookings", false)]
    [InlineData("/me/feed?group=waitlist", true)]
    [InlineData("/me/feed?group=bookings&item=0b7a3c52-6f0e-4f55-9a57-0f1f2f3c4d5e", true)]
    public void ASpaceOwner_LandsOnTheSchedule(string url, bool alsoTeaches)
    {
        RenderAs(url, alsoTeaches ? [FlowOSRoles.Teacher, FlowOSRoles.Host] : [FlowOSRoles.Host]);

        var navigation = Services.GetRequiredService<NavigationManager>();
        Eventually(() => new Uri(navigation.Uri).Query.StartsWith("?group=studio", StringComparison.Ordinal));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderAs(string url, params string[] roles)
    {
        Services.AddScoped<IActiveFeedStore>(_ => new PolicyFeedStore());
        Services.AddSingleton<IFeedAssistProvider>(Substitute.For<IFeedAssistProvider>());
        Services.AddSingleton<IStudentClient>(Substitute.For<IStudentClient>());
        Services.AddScoped<FlowOS.Web.Security.IClientPermissionCheck, ClaimsRolePermissionCheck>();

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()), .. roles.Select(r => new Claim(ClaimTypes.Role, r))], "test"));

        Services.GetRequiredService<NavigationManager>().NavigateTo(url);
        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());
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
