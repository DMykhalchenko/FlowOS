using FlowOS.Web.Components.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #8449 (owner 2026-10-24) — Discover is not a page: the catalogue is /practitioners. The /discover route survives
// only as a redirect, for any session, so inbound links written before that keep working.
public sealed class DiscoverPageTests : FlowOSTestContext
{
    [Fact]
    public void DiscoverPage_RedirectsToTheCatalogue()
    {
        var cut = Render<DiscoverPage>();

        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.EndsWith("/practitioners", nav.Uri);
    }

    [Fact]
    public void DiscoverPage_IsOpenToAnySession()
    {
        Assert.Contains(typeof(DiscoverPage).GetCustomAttributes(inherit: true),
            a => a is Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute);
    }
}
