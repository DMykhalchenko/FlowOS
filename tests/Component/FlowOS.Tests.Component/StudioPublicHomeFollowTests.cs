// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #6668 — «Стежити» for a studio lives on its public front door, not in EventDetail's header (owner review
// 2026-09-30). The control is for a signed-in viewer who does not host this tenant, and it feeds the same
// studio-follow write path EventDetail used.
public sealed class StudioPublicHomeFollowTests : FlowOSTestContext
{
    private static readonly Guid Tenant = Guid.NewGuid();

    private RecordingFollowClient Setup()
    {
        var follow = new RecordingFollowClient();
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => follow);
        Services.AddSingleton<IStudioPublicHomeClient>(new TenantAwareStudioHomeClient());
        Services.AddSingleton<IPublicContentClient>(new EmptyContentClient());
        return follow;
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderAs(ClaimsPrincipal user)
        => Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<StudioPublicHomePage>(cps => cps.Add(p => p.Slug, "demo")));

    private static ClaimsPrincipal Viewer(Guid actor, Guid? hostOfTenant = null)
    {
        var claims = new List<Claim> { new(FlowClaimTypes.PlatformActorId, actor.ToString()) };
        if (hostOfTenant is { } t)
            claims.Add(new Claim("tenant_id", t.ToString()));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    [Fact]
    public void ASignedInViewer_SeesTheFollowAction_AndTogglingItWritesTheStudioFollow()
    {
        var follow = Setup();
        var actor = Guid.NewGuid();
        var cut = RenderAs(Viewer(actor));

        var button = cut.WaitForElement("button.pub-desk-fav");
        Assert.Equal("false", button.GetAttribute("aria-pressed"));

        button.Click();

        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find("button.pub-desk-fav").GetAttribute("aria-pressed")));
        var call = Assert.Single(follow.StudioWrites);
        Assert.Equal((actor, Tenant, true), (call.Actor, call.Tenant, call.Follow));
    }

    // #12499 — the circuit takes what the prerender read: nothing it still waits for may put «Завантаження…» over the page on screen.
    [Fact]
    public void TheCircuitsFirstPass_KeepsThePage_WhileTheFollowStateIsStillBeingRead()
    {
        var follow = Setup();
        follow.Pending = new TaskCompletionSource<bool>();
        var handoff = new FlowOS.Web.Public.PrerenderHandoff<StudioHomeSnapshot>(TimeProvider.System);
        var key = handoff.Put(new StudioHomeSnapshot(new StudioPublicHome("Demo Studio", "demo", null, null, null, null, [], [], [], TenantId: Tenant), null, [], [Plan()]));
        Services.AddSingleton(handoff);
        AddBunitPersistentComponentState().Persist(StudioPublicHomePage.HandoffState, key!);

        var cut = RenderAs(Viewer(Guid.NewGuid()));

        Assert.Empty(cut.FindAll(".sh-loading"));
        Assert.NotEmpty(cut.FindAll(".pub-desk-name"));
        // The learning plans came with the handoff: their key stays on the screen instead of leaving and coming back.
        Assert.NotEmpty(cut.FindAll("a[href*='sheet=learning']"));
        // No follow key until its state is read: an unpressed key would tell a follower they are not one, and a tap would follow again.
        Assert.Empty(cut.FindAll("button.pub-desk-fav"));

        follow.Pending.SetResult(true);
        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find("button.pub-desk-fav").GetAttribute("aria-pressed")));
    }

    private static FlowOS.Web.LearningPaths.PublicPlanView Plan() =>
        new(Guid.NewGuid(), "pershyi", "Перший рік", FlowOS.Modules.LearningPaths.Domain.ValueObjects.PathForm.Levels, null, null, 1, null, 0, []);

    // Controls for the test above: each of these must be able to say «no» for its own reason, or a page that
    // simply renders no follow control for everyone would pass all three.
    [Fact]
    public void AnAnonymousVisitor_SeesNoFollowAction()
    {
        Setup();
        var cut = RenderAs(new ClaimsPrincipal(new ClaimsIdentity()));

        cut.WaitForElement(".pub-desk-name");
        Assert.Empty(cut.FindAll("button.pub-desk-fav"));
        // #9979 — /s renders the phone hero AND the desktop frame; exactly one of them is an <h1>, the other a level-1 heading by role.
        Assert.Single(cut.FindAll("h1"));
        Assert.Equal("1", cut.Find("p.pub-desk-name").GetAttribute("aria-level"));
        Assert.Equal("heading", cut.Find("p.pub-desk-name").GetAttribute("role"));
    }

    [Fact]
    public void TheHostOfThisStudio_SeesNoFollowAction()
    {
        Setup();
        var cut = RenderAs(Viewer(Guid.NewGuid(), hostOfTenant: Tenant));

        cut.WaitForElement(".pub-desk-name");
        Assert.Empty(cut.FindAll("button.pub-desk-fav"));
        // #9979 — /s renders the phone hero AND the desktop frame; exactly one of them is an <h1>, the other a level-1 heading by role.
        Assert.Single(cut.FindAll("h1"));
        Assert.Equal("1", cut.Find("p.pub-desk-name").GetAttribute("aria-level"));
        Assert.Equal("heading", cut.Find("p.pub-desk-name").GetAttribute("role"));
    }

    [Fact]
    public void AnAlreadyFollowingViewer_SeesThePressedState()
    {
        var follow = Setup();
        follow.AlreadyFollowingStudio = true;
        var cut = RenderAs(Viewer(Guid.NewGuid()));

        Assert.Equal("true", cut.WaitForElement("button.pub-desk-fav").GetAttribute("aria-pressed"));
    }

    private sealed class TenantAwareStudioHomeClient : IStudioPublicHomeClient
    {
        public Task<StudioPublicHome?> GetAsync(string tenantSlug, CancellationToken cancellationToken)
            => Task.FromResult<StudioPublicHome?>(new StudioPublicHome(
                "Demo Studio", tenantSlug, null, null, null, null, [], [], [], TenantId: Tenant));
    }

    private sealed class EmptyContentClient : IPublicContentClient
    {
        public Task<PublicContentPageDto?> GetPublishedPageBySlugAsync(string tenantSlug, string slug, CancellationToken cancellationToken)
            => Task.FromResult<PublicContentPageDto?>(null);

        public Task<IReadOnlyList<StudioContentPageLink>> ListPublishedPagesAsync(string tenantSlug, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudioContentPageLink>>([]);
    }

    private sealed class RecordingFollowClient : FlowOS.Web.Student.IFollowClient
    {
        public bool AlreadyFollowingStudio { get; set; }
        public TaskCompletionSource<bool>? Pending { get; set; }
        public List<(Guid Actor, Guid Tenant, bool Follow)> StudioWrites { get; } = [];

        public Task<bool> IsFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task SetFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, bool follow, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> IsFollowingStudioAsync(PlatformActorId student, TenantId studio, CancellationToken cancellationToken) => Pending?.Task ?? Task.FromResult(AlreadyFollowingStudio);
        public Task SetFollowingStudioAsync(PlatformActorId student, TenantId studio, bool follow, CancellationToken cancellationToken)
        {
            StudioWrites.Add((student.Value, studio.Value, follow));
            return Task.CompletedTask;
        }
        public Task<bool> IsFollowingActorAsync(PlatformActorId follower, PlatformActorId followed, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task SetFollowingActorAsync(PlatformActorId follower, PlatformActorId followed, bool follow, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> FollowsAnyoneAsync(PlatformActorId follower, CancellationToken cancellationToken) => Task.FromResult(false);
    }
}
