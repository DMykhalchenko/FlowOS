// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Booking;
using FlowOS.Web.Presentation;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Group = FlowOS.Web.Components.Shared.Settings.SocialLinksSettings;

namespace FlowOS.Tests.Component;

// #7380 — the «Посилання для соцмереж» group against its spec (docs/ui/components/SocialLinksSettings/spec.md):
// one tagged link per network, a studio with no slug gets the state line instead of broken links, a failed
// load offers a retry. Assertions key on the invariant (English) resx values.
public sealed class SocialLinksSettingsTests : FlowOSTestContext
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private readonly IStudioPublicLinkClient _client = Substitute.For<IStudioPublicLinkClient>();

    public SocialLinksSettingsTests()
    {
        Services.AddSingleton(_client);
    }

    private IRenderedComponent<Group> RenderGroup(string? slug)
    {
        _client.GetSlugAsync(Tenant, Arg.Any<CancellationToken>()).Returns(slug);
        var cut = Render<Group>(p => p.Add(c => c.Tenant, Tenant));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".sls-skeleton")));
        return cut;
    }

    // A click re-renders the row, so each key is looked up again rather than held across the render.
    private static void OpenAll(IRenderedComponent<Group> cut)
    {
        for (var i = 0; i < ProfileLinks.Networks.Count; i++)
            cut.FindAll("[aria-expanded]")[i].Click();
    }

    [Fact]
    public void NoTenant_RendersNothing()
    {
        var cut = Render<Group>(p => p.Add(c => c.Tenant, null));

        Assert.Empty(cut.Markup.Trim());
        _client.DidNotReceive().GetSlugAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void WithASlug_ShowsOneTaggedLinkPerNetwork_OnceOpened()
    {
        var cut = RenderGroup("sintez");
        OpenAll(cut);

        var links = cut.FindAll(".sls-link").Select(e => e.TextContent).ToList();
        Assert.Equal(ProfileLinks.Networks.Count, links.Count);
        foreach (var network in ProfileLinks.Networks)
        {
            Assert.Contains(links, l => l.EndsWith(
                $"/s/sintez?utm_source={network.Key}&utm_medium=social&utm_campaign=profile", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void ByDefault_ShowsTheKeysAndNoLinkText()
    {
        var cut = RenderGroup("sintez");

        Assert.Empty(cut.FindAll(".sls-link"));
        Assert.Equal(ProfileLinks.Networks.Count, cut.FindAll("[aria-expanded=false]").Count);
        Assert.DoesNotContain("utm_source", cut.Markup);
    }

    [Fact]
    public void ShowLink_OpensOnlyThatRow_AndHideClosesIt()
    {
        var cut = RenderGroup("sintez");

        cut.FindAll("[aria-expanded]")[0].Click();
        Assert.Single(cut.FindAll(".sls-link"));
        Assert.Contains("utm_source=instagram", cut.Find(".sls-link").TextContent);
        Assert.Equal("true", cut.FindAll("[aria-expanded]")[0].GetAttribute("aria-expanded"));

        cut.FindAll("[aria-expanded]")[0].Click();
        Assert.Empty(cut.FindAll(".sls-link"));
    }

    [Fact]
    public void WithNoSlug_ShowsTheStateLine_AndNoLinks()
    {
        var cut = RenderGroup(null);

        Assert.Empty(cut.FindAll(".sls-key"));
        Assert.Contains("Set the studio's address to get the links", cut.Markup);
    }

    [Fact]
    public void LoadFailure_OffersARetry_ThatLoadsTheLinks()
    {
        _client.GetSlugAsync(Tenant, Arg.Any<CancellationToken>())
            .Returns(Task.FromException<string?>(new InvalidOperationException("down")), Task.FromResult<string?>("sintez"));
        var cut = Render<Group>(p => p.Add(c => c.Tenant, Tenant));
        cut.WaitForAssertion(() => Assert.Contains("Could not load the links", cut.Markup));

        cut.Find("button").Click();

        cut.WaitForAssertion(() => Assert.Equal(ProfileLinks.Networks.Count, cut.FindAll("[aria-expanded]").Count));
    }

    [Fact]
    public void EachCopyKey_IsNamedWithItsNetwork()
    {
        var cut = RenderGroup("sintez");

        var names = cut.FindAll(".sls-key").Select(e => e.GetAttribute("aria-label")).ToList();
        Assert.Contains("Copy the link for Instagram", names);
        Assert.Contains("Show the link for Instagram", names);
        Assert.Contains("Copy the link for WhatsApp", names);
    }

    [Fact]
    public void ALinkNeverCarriesATenantId()
    {
        var cut = RenderGroup("sintez");
        OpenAll(cut);

        Assert.DoesNotContain(Tenant.Value.ToString(), cut.Markup, StringComparison.OrdinalIgnoreCase);
    }
}
