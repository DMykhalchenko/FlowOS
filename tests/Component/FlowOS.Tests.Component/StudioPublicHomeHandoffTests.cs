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

    // One browser: its own page state, the server's one handoff.
    private sealed class Visitor : FlowOSTestContext
    {
        private readonly BunitPersistentComponentState _state;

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

        private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderStudio()
            => Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
                .Add(p => p.Value, Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity()))))
                .AddChildContent<StudioPublicHomePage>(cps => cps.Add(p => p.Slug, "demo")));
    }

    private sealed class CountingStudioHomeClient : IStudioPublicHomeClient
    {
        public int Reads { get; private set; }

        public Task<StudioPublicHome?> GetAsync(string tenantSlug, CancellationToken cancellationToken)
        {
            Reads++;
            return Task.FromResult<StudioPublicHome?>(new StudioPublicHome("Demo Studio", tenantSlug, null, null, null, null, [], [], [], TenantId: Guid.NewGuid()));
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
