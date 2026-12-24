using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Components.Shared.Settings;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #6954 — «Сторінки» / «Сторінки студії» catalogue body, the page index moved out of the feed into the
// settings tree. Studio=false reads the actor's own pages (Викладач → Сторінки, /practitioner/content/*);
// Studio=true reads the tenant's pages (Простір → Сторінки студії, /admin/content/*). Rows drill straight
// into the editor; the catalogue only lists and links.
public sealed class ContentPagesSettingsBodyTests : FlowOSTestContext
{
    private readonly IContentAdminClient _studio = Substitute.For<IContentAdminClient>();
    private readonly IPlatformContentAdminClient _teacher = Substitute.For<IPlatformContentAdminClient>();

    public ContentPagesSettingsBodyTests()
    {
        Services.AddSingleton(_studio);
        Services.AddSingleton(_teacher);
    }

    private static ContentPageListItemDto Page(Guid id, string title, string status) =>
        new(id, title.ToLowerInvariant().Replace(' ', '-'), title, status, null, DateTimeOffset.UtcNow);

    [Fact]
    public void Teacher_RendersOwnPages_LinkingToPractitionerEditor()
    {
        var id = Guid.NewGuid();
        _teacher.GetPagesAsync(Arg.Any<PlatformActorId>(), Arg.Any<ContentPageStatus?>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(PagedResult<ContentPageListItemDto>.From([Page(id, "Про мене", "Published")], 1, PageRequest.Of(1, 200)));

        var cut = RenderBody(studio: false, tenant: null);

        cut.WaitForAssertion(() =>
        {
            var hrefs = cut.FindAll("a").Select(a => a.GetAttribute("href")).ToList();
            Assert.Contains("/practitioner/content/new", hrefs);
            Assert.Contains($"/practitioner/content/{id}", hrefs);
            Assert.Contains("Про мене", string.Concat(cut.Nodes.Select(n => n.TextContent)));
        });
    }

    [Fact]
    public void Studio_RendersTenantPages_LinkingToAdminEditor()
    {
        var id = Guid.NewGuid();
        var tenant = new TenantId(Guid.NewGuid());
        _studio.GetAllPagesAsync(tenant, Arg.Any<CancellationToken>())
            .Returns([Page(id, "Розклад студії", "Draft")]);

        var cut = RenderBody(studio: true, tenant: tenant);

        cut.WaitForAssertion(() =>
        {
            var hrefs = cut.FindAll("a").Select(a => a.GetAttribute("href")).ToList();
            Assert.Contains("/admin/content/new", hrefs);
            Assert.Contains($"/admin/content/{id}", hrefs);
        });
    }

    [Fact]
    public void NoPages_RendersOnlyTheAddRow_NoEmptyParagraph()
    {
        _teacher.GetPagesAsync(Arg.Any<PlatformActorId>(), Arg.Any<ContentPageStatus?>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(PagedResult<ContentPageListItemDto>.From([], 0, PageRequest.Of(1, 200)));

        var cut = RenderBody(studio: false, tenant: null);

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll("[aria-busy]"));
            Assert.DoesNotContain("No pages yet", string.Concat(cut.Nodes.Select(n => n.TextContent)));
            Assert.Empty(cut.FindAll("p"));
            // The add-row is the whole empty state.
            Assert.Contains("/practitioner/content/new", cut.FindAll("a").Select(a => a.GetAttribute("href")));
        });
    }

    [Fact]
    public void Rows_SayTheAddressOfAPublishedPage_AndThatADraftIsNotPublished()
    {
        _teacher.GetPagesAsync(Arg.Any<PlatformActorId>(), Arg.Any<ContentPageStatus?>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(PagedResult<ContentPageListItemDto>.From([Page(Guid.NewGuid(), "About", "Published"), Page(Guid.NewGuid(), "Classes", "Draft"), Page(Guid.NewGuid(), "Old", "Archived")], 3, PageRequest.Of(1, 200)));

        var cut = RenderBody(studio: false, tenant: null, publicPathBase: "/p/olena/pages/");

        cut.WaitForAssertion(() =>
        {
            var subs = cut.FindAll(".cps-sub").Select(e => e.TextContent).ToList();
            Assert.Contains("/p/olena/pages/about", subs[0]);
            Assert.DoesNotContain("/p/olena/pages/classes", subs[1]);
            Assert.Contains("not published yet", subs[1]);
            Assert.DoesNotContain("/p/olena/pages/old", subs[2]);
            Assert.Contains("under the", cut.Find(".cps-note").TextContent);
        });
    }

    [Fact]
    public void LoadFailure_RendersErrorState()
    {
        _teacher.GetPagesAsync(Arg.Any<PlatformActorId>(), Arg.Any<ContentPageStatus?>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns<PagedResult<ContentPageListItemDto>>(_ => throw new InvalidOperationException("boom"));

        var cut = RenderBody(studio: false, tenant: null);

        cut.WaitForAssertion(() =>
            Assert.Contains("Couldn't load pages", string.Concat(cut.Nodes.Select(n => n.TextContent))));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderBody(bool studio, TenantId? tenant, string? publicPathBase = null)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Teacher"),
            new Claim("platform_actor_id", Guid.NewGuid().ToString())
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<ContentPagesSettingsBody>(child => child
                .Add(p => p.PublicPathBase, publicPathBase)
                .Add(b => b.Studio, studio)
                .Add(b => b.Tenant, tenant)));
    }
}
