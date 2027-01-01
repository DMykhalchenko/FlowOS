// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.Modules.ContentHub.Application.Queries;
using Bunit.TestDoubles;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Public;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #12499 — what the prerender read is handed to the circuit of the same page load, so the first interactive render is the page already on screen instead of «Завантаження…».
public sealed class StudioPublicHomeHandoffTests
{
    // Two visitors open the same studio before either circuit has started (PageSpeed loads the phone and the desktop at once): neither circuit may read again.
    [Fact]
    public async Task TwoLoadsOfOneStudio_EachCircuitTakesItsOwnPrerender_AndReadsNothingAgain()
    {
        var handoff = new PrerenderHandoff<StudioHomeSnapshot>(TimeProvider.System);
        var home = new CountingStudioHomeClient();
        await using var phone = new Visitor(handoff, home);
        await using var desktop = new Visitor(handoff, home);

        await phone.PrerenderAsync();
        await desktop.PrerenderAsync();
        var first = phone.Connect();
        var second = desktop.Connect();

        Assert.Empty(first.FindAll(".sh-loading"));
        Assert.Empty(second.FindAll(".sh-loading"));
        Assert.NotEmpty(second.FindAll(".pub-desk-name"));
        Assert.Equal(2, home.Reads);
    }

    // A circuit that reconnects sets the page's parameters again: the page stays on screen while it reads.
    [Fact]
    public async Task ParametersSetAgainForTheSameStudio_ThePageStaysWhileItReads()
    {
        var home = new CountingStudioHomeClient();
        await using var visitor = new Visitor(new PrerenderHandoff<StudioHomeSnapshot>(TimeProvider.System), home);
        var page = visitor.Connect();
        var pending = home.Hold();

        visitor.SetAgain(page, "demo");

        Assert.Equal(2, home.Reads);
        Assert.Empty(page.FindAll(".sh-loading"));
        Assert.NotEmpty(page.FindAll(".pub-desk-name"));
        pending.SetResult();
    }

    // Another studio is another page: the one on screen is not it.
    [Fact]
    public async Task ParametersSetForAnotherStudio_ThePageSaysItIsLoading()
    {
        var home = new CountingStudioHomeClient();
        await using var visitor = new Visitor(new PrerenderHandoff<StudioHomeSnapshot>(TimeProvider.System), home);
        var page = visitor.Connect();
        var pending = home.Hold();

        visitor.SetAgain(page, "other");

        Assert.NotEmpty(page.FindAll(".sh-loading"));
        pending.SetResult();
    }

    // #13979 — studio A on screen, B asked and then A again while B is still read: B's late answer is not drawn under A's address.
    [Fact]
    public async Task TheAnswerForAStudioNoLongerAsked_IsDropped()
    {
        var home = new CountingStudioHomeClient();
        await using var visitor = new Visitor(new PrerenderHandoff<StudioHomeSnapshot>(TimeProvider.System), home);
        var page = visitor.Connect();
        var other = home.Hold("other");

        visitor.SetAgain(page, "other");
        visitor.SetAgain(page, "demo");
        other.SetResult();

        page.WaitForAssertion(() => Assert.Equal(home.Reads, home.Answered));
        Assert.Empty(page.FindAll(".sh-loading"));
        Assert.Contains("Demo Studio", page.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Other Studio", page.Markup, StringComparison.Ordinal);
    }

    // One browser: its own page state, the server's one handoff.
    private sealed class Visitor : FlowOSTestContext
    {
        private readonly BunitPersistentComponentState _state;
        private readonly Task<AuthenticationState> _anonymous = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity())));

        public Visitor(PrerenderHandoff<StudioHomeSnapshot> handoff, IStudioPublicHomeClient home)
        {
            Services.AddSingleton(handoff);
            Services.AddSingleton(home);
            Services.AddSingleton<IPublicContentClient>(new EmptyContentClient());
            _state = AddBunitPersistentComponentState();
        }

        public async Task PrerenderAsync()
        {
            AttachRequest(new DefaultHttpContext());
            RenderStudio();
            _state.TriggerOnPersisting();
            await DisposeComponentsAsync();
        }

        public IRenderedComponent<CascadingValue<Task<AuthenticationState>>> Connect()
        {
            AttachRequest(null!);
            return RenderStudio();
        }

        public void SetAgain(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> page, string slug)
            => page.Render(ps => ps
                .Add(p => p.Value, _anonymous)
                .AddChildContent<StudioPublicHomePage>(cps => cps.Add(p => p.Slug, slug)));

        private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderStudio()
            => Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
                .Add(p => p.Value, _anonymous)
                .AddChildContent<StudioPublicHomePage>(cps => cps.Add(p => p.Slug, "demo")));
    }

    private sealed class CountingStudioHomeClient : IStudioPublicHomeClient
    {
        private TaskCompletionSource? _gate;

        public int Reads { get; private set; }

        // The next reads wait until the test lets them go.
        public TaskCompletionSource Hold(string? slug = null)
        {
            _held = slug;
            return _gate = new TaskCompletionSource();
        }

        private string? _held;

        public int Answered { get; private set; }

        public async Task<StudioPublicHome?> GetAsync(string tenantSlug, CancellationToken cancellationToken)
        {
            Reads++;
            if (_gate is { } gate && (_held is null || _held == tenantSlug))
                await gate.Task;
            Answered++;
            return new StudioPublicHome(tenantSlug == "demo" ? "Demo Studio" : "Other Studio", tenantSlug, null, null, null, null, [], [], [], TenantId: Guid.NewGuid());
        }
    }

    private sealed class EmptyContentClient : IPublicContentClient
    {
        public Task<PublicContentPageDto?> GetPublishedPageBySlugAsync(string tenantSlug, string slug, CancellationToken cancellationToken)
            => Task.FromResult<PublicContentPageDto?>(null);

        public Task<IReadOnlyList<StudioContentPageLink>> ListPublishedPagesAsync(string tenantSlug, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudioContentPageLink>>([]);
    }
}
