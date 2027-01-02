// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.DeepLinks;
using Xunit;

namespace FlowOS.Tests.Unit.App;

// #13850 — where the main key of an event leads: the class in the app, everything else on the web.
public sealed class ShellTargetTests
{
    [Fact]
    public void AClass_OpensInTheApp() =>
        Assert.Equal("/me/feed?event=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b", ShellTarget.InApp("/me/event/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b"));

    // #13942 — the head of the app steps aside for the sent screen only.
    [Theory]
    [InlineData("/me/feedback?done=1&n=2041", true)]
    [InlineData("/me/feedback", false)]
    [InlineData("/me/feedback?screen=done=1", false)]
    [InlineData("/me/feed?done=1", false)]
    public void TheSentScreenOfAReport_IsKnownByItsAddress(string address, bool sent) => Assert.Equal(sent, ShellTarget.IsFeedbackSent(address));

    [Fact]
    public void HowItWent_OpensInTheApp() =>
        Assert.Equal("/me/feed?close=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b", ShellTarget.InApp("/me/close/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b"));

    // #13921: the web keeps a plan in the cell «Навчання» of the feed, the app on the page of the plans.
    [Theory]
    [InlineData("/me/feed?group=enrollments&item=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b", "/me/plans?plan=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b")]
    [InlineData("/me/feed/?item=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b&group=enrollments#top", "/me/plans?plan=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b")]
    [InlineData("/me/feed?group=enrollments", "/me/plans")]
    [InlineData("/me/feed?group=enrollments&item=not-a-plan", "/me/plans")]
    public void APlan_OpensInTheApp(string href, string expected) => Assert.Equal(expected, ShellTarget.InApp(href));

    [Theory]
    [InlineData("/me/feed?group=enrollments&q=yoga")]
    [InlineData("/me/feed?group=actual")]
    [InlineData("/me/plans?plan=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b")]
    [InlineData("/me/close/not-a-class")]
    [InlineData("/me/event/not-a-class")]
    [InlineData("/me/feed?group=studio&event=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b")]
    [InlineData("/me/notifications")]
    [InlineData("/me/payments")]
    public void AnyOtherPage_IsTheWebs(string href) => Assert.Null(ShellTarget.InApp(href));

    [Theory]
    [InlineData("/")]
    [InlineData("/me/feed")]
    [InlineData("/me/feed/")]
    [InlineData("/me/feed?menu=me")]
    [InlineData("/me/feed?event=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b")]
    [InlineData("/me/feed?group=actual")]
    [InlineData("/Me/Notifications")]
    [InlineData("/calendar")]
    [InlineData("/practitioners")]
    [InlineData("/practitioners?feed=teachers&locality=%D0%9A%D0%B8%D1%97%D0%B2&event=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b")]
    [InlineData("/classes")]
    [InlineData("/classes/kyiv?day=today&view=week")]
    [InlineData("/classes/online/yoga")]
    [InlineData("/s/lotus/classes")]
    [InlineData("/s/lotus/classes?view=month&month=2027-02&event=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b")]
    [InlineData("/classes/kyiv/yoga/podil?event=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b")]
    [InlineData("/me/payments")]
    [InlineData("/me/payments?payment=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b")]
    [InlineData("/me/messages")]
    [InlineData("/me/messages/c/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b")]
    [InlineData("/me/messages/c/new?support=1")]
    [InlineData("/me/messages/c/new?with=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b")]
    [InlineData("/me/messages/c/new?space=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b")]
    [InlineData("/settings")]
    [InlineData("/settings?active=profile")]
    [InlineData("/settings?active=notifications")]
    [InlineData("/settings?active=security")]
    [InlineData("/settings?active=privacy")]
    [InlineData("/me/whats-new")]
    [InlineData("/me/whats-new?for=client")]
    [InlineData("/me/teachers")]
    [InlineData("/me/settings/disciplines")]
    [InlineData("/me/settings/disciplines?direction=movement")]
    [InlineData("/me/teachers?tab=nearby")]
    [InlineData("/me/teachers?teacher=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b&sees=1")]
    [InlineData("/me/memberships")]
    [InlineData("/me/requests")]
    [InlineData("/me/requests?new=1")]
    [InlineData("/me/feedback")]
    [InlineData("/me/feedback?screen=Payment")]
    [InlineData("/me/requests?request=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b")]
    [InlineData("/me/plans")]
    [InlineData("/s/lotus?sheet=learning")]
    [InlineData("/s/lotus?plan=first-steps")]
    [InlineData("/p/olena-koval?sheet=learning")]
    [InlineData("/p/olena-koval?plan=first-steps")]
    [InlineData("/me/plans?plan=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b")]
    [InlineData("/me/memberships?membership=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b")]
    [InlineData("/p/olena-koval")]
    [InlineData("/p/olena-koval/")]
    [InlineData("/p/olena-koval?tab=about")]
    [InlineData("/p/olena-koval#pub-sessions")]
    [InlineData("/p/olena-koval?event=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b")]
    [InlineData("/s/lotus")]
    [InlineData("/s/lotus/")]
    [InlineData("/s/lotus?sheet=sched&day=2027-01-04")]
    [InlineData("/s/lotus?sheet=about&tab=rules")]
    [InlineData("/s/lotus?sheet=sched&event=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b")]
    [InlineData("/s/lotus/buy/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b")]
    [InlineData("/s/lotus/buy/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b?gift=1")]
    [InlineData("/s/lotus/buy/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b?utm_source=telegram")]
    [InlineData("/s/lotus/shop")]
    [InlineData("/s/lotus/shop?product=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b")]
    [InlineData("/gift/Ab3_efgh-j0123456789AB")]
    [InlineData("/gift/Ab3_efgh-j0123456789AB?utm_source=telegram")]
    [InlineData("/m/Ab3_efgh-j0123456789AB")]
    [InlineData("/m/Ab3_efgh-j0123456789AB?utm_source=telegram")]
    [InlineData("/invite/Ab3_efgh-j0123456789AB")]
    public void ThePagesOfTheApp_StayInIt(string path) => Assert.True(ShellTarget.Draws(path));

    [Theory]
    [InlineData("/me/settings")]
    [InlineData("/settings?active=security&not-me=1")]
    [InlineData("/settings?active=appearance")]
    [InlineData("/settings?place=teach")]
    [InlineData("/me/messages/c/new")]
    [InlineData("/me/messages/c/new?with=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b&as=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b")]
    [InlineData("/me/messages/c/new?space=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b&card=teacher&d=Hatha")]
    [InlineData("/me/messages/c/new?with=somebody")]
    [InlineData("/me/messages/c/new?team=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b")]
    [InlineData("/me/messages/c/new?support=1&as=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b")]
    [InlineData("/me/messages/c/not-an-id")]
    [InlineData("/me/feed/more")]
    [InlineData("/me/feed?group=enrollments")]
    [InlineData("/me/feed?group=actual&q=%D0%A5%D0%B0%D1%82%D1%85%D0%B0")]
    [InlineData("/me/feed?group=studio&view=all")]
    [InlineData("/me/feed/?q=yoga&group=payments#top")]
    [InlineData("/classes/kyiv/yoga/podil/more")]
    [InlineData("/classes//yoga")]
    [InlineData("/s/lotus/classes/more")]
    [InlineData("/s//classes")]
    [InlineData("/s/")]
    [InlineData("/s/lotus/shop/more")]
    [InlineData("/s//shop")]
    [InlineData("/p/lotus/shop")]
    [InlineData("/s/lotus?sheet=propose")]
    [InlineData("/s/lotus?plan=first-steps&start=1")]
    [InlineData("/s/lotus?sheet=plans&handoff=1")]
    [InlineData("/s/lotus/buy")]
    [InlineData("/s/lotus/buy/a-plan")]
    [InlineData("/s/lotus/buy/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/more")]
    [InlineData("/s/lotus/buy/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b?purchase=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b")]
    [InlineData("/p/olena-koval/buy/a-plan")]
    [InlineData("/p/olena-koval/buy/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/more")]
    [InlineData("/p")]
    [InlineData("/p/")]
    [InlineData("/p/olena-koval/pages")]
    [InlineData("/p/olena-koval/pages/about/more")]
    [InlineData("/pages/lotus")]
    [InlineData("/pages/lotus/about/more")]
    [InlineData("/p/olena-koval?sheet")]
    [InlineData("/p/olena-koval?sheet=gifts&follow=1")]
    [InlineData("/p/olena-koval?plan=first-steps&start=1")]
    [InlineData("/p/olena-koval?follow=1")]
    [InlineData("/privacy")]
    [InlineData("/gift")]
    [InlineData("/gift/")]
    [InlineData("/gift/Ab3_efgh-j0123456789AB/more")]
    [InlineData("/m/")]
    [InlineData("/m/Ab3_efgh-j0123456789AB/more")]
    [InlineData("/invite/")]
    [InlineData("/invite/Ab3_efgh-j0123456789AB/accept")]
    public void APageTheAppDoesNotHave_IsTheWebs(string path) => Assert.False(ShellTarget.Draws(path));

    // #14024 — the app's sign-in does not come back to a link, so a gift opened by a signed-out person is the site's; everything else is decided by the address alone.
    [Theory]
    [InlineData("/gift/Ab3_efgh-j0123456789AB", true, true)]
    [InlineData("/gift/Ab3_efgh-j0123456789AB", false, false)]
    [InlineData("/m/Ab3_efgh-j0123456789AB", true, true)]
    [InlineData("/m/Ab3_efgh-j0123456789AB", false, false)]
    [InlineData("/invite/Ab3_efgh-j0123456789AB", true, true)]
    [InlineData("/invite/Ab3_efgh-j0123456789AB", false, false)]
    [InlineData("/p/olena-koval/buy/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b", true, true)]
    [InlineData("/p/olena-koval/buy/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b?order=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b", false, false)]
    [InlineData("/p/olena-koval?sheet=gifts", true, true)]
    [InlineData("/me/feed", false, true)]
    [InlineData("/privacy", true, false)]
    [InlineData("/s/lotus/шукаю", true, true)]
    [InlineData("/s/lotus/шукаю?format=group", false, false)]
    [InlineData("/шукаю", false, false)]
    public void AGift_IsOpenedInTheApp_OnlyForOneWhoIsSignedIn(string path, bool signedIn, bool drawn) => Assert.Equal(drawn, ShellTarget.DrawsFor(signedIn, path));

    // #14059 — what a teacher or a space wrote is public on the site; the app reads it as the person.
    [Theory]
    [InlineData("/p/olena-koval/pages/about", true, true)]
    [InlineData("/P/olena-koval/Pages/about/?from=feed#what", true, true)]
    [InlineData("/pages/lotus/first-class", true, true)]
    [InlineData("/p/olena-koval/pages/about", false, false)]
    [InlineData("/pages/lotus/first-class", false, false)]
    public void AWrittenPage_IsOpenedInTheApp_OnlyForOneWhoIsSignedIn(string path, bool signedIn, bool drawn)
    {
        Assert.Equal(drawn, ShellTarget.DrawsFor(signedIn, path));
        Assert.True(ShellTarget.IsWritten(path));
        Assert.False(ShellTarget.IsTeacher(path));
    }

    // #14041 — the help is public on the site; the app reads it as the person, and only its own two addresses.
    [Theory]
    [InlineData("/help", true, true)]
    [InlineData("/Help/", true, true)]
    [InlineData("/help/create-series", true, true)]
    [InlineData("/help", false, false)]
    [InlineData("/help/create-series", false, false)]
    [InlineData("/help/shots/create-series", true, false)]
    [InlineData("/helper", true, false)]
    [InlineData("/guides", true, false)]
    public void TheHelp_IsOpenedInTheApp_OnlyForOneWhoIsSignedIn(string path, bool signedIn, bool drawn) => Assert.Equal(drawn, ShellTarget.DrawsFor(signedIn, path));

    [Theory]
    [InlineData("/help", true)]
    [InlineData("/help/create-series?x=1#step", true)]
    [InlineData("/help/a/b", false)]
    [InlineData("/me/feed", false)]
    public void AReadingPageOfTheHelp_IsKnownByItsAddress(string address, bool help) => Assert.Equal(help, ShellTarget.IsHelp(address));

    [Theory]
    [InlineData("/p/olena-koval", true)]
    [InlineData("/p/olena-koval?event=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b", true)]
    [InlineData("/p/olena-koval/pages/about", false)]
    [InlineData("/p/", false)]
    [InlineData("/practitioners", false)]
    public void ThePageOfATeacher_IsTheWholeScreen(string path, bool whole) => Assert.Equal(whole, ShellTarget.IsTeacher(path));

    [Theory]
    [InlineData("/s/lotus?sheet=sched", true)]
    [InlineData("/s/lotus/classes", false)]
    [InlineData("/s/lotus/shop", false)]
    [InlineData("/s/", false)]
    [InlineData("/spaces", false)]
    public void ThePageOfASpace_IsTheWholeScreen(string path, bool whole) => Assert.Equal(whole, ShellTarget.IsSpace(path));

    [Theory]
    [InlineData("/s/lotus/classes", true)]
    [InlineData("/s/lotus/classes/?view=week", true)]
    [InlineData("/s/lotus", false)]
    [InlineData("/s/lotus/shop", false)]
    [InlineData("/classes", false)]
    public void TheScheduleOfASpace_IsTheWholeScreen(string path, bool whole) => Assert.Equal(whole, ShellTarget.IsSpaceClasses(path));

    [Theory]
    [InlineData("/practitioners", true)]
    [InlineData("/practitioners?feed=teachers", true)]
    [InlineData("/classes", true)]
    [InlineData("/classes/", true)]
    [InlineData("/classes/kyiv/yoga?view=week", true)]
    [InlineData("/classes?event=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b", true)]
    [InlineData("/me/feed", false)]
    [InlineData("/calendar", false)]
    [InlineData("/me/teachers", false)]
    [InlineData("/p/olena-koval", false)]
    [InlineData("/practitioner/find-space", false)]
    public void TheCatalogue_HasThePublicHead_AndNoDock(string path, bool catalogue) => Assert.Equal(catalogue, ShellTarget.IsCatalogue(path));

    // #14038 — a link from outside brings the word escaped, a key inside brings it as written.
    [Theory]
    [InlineData("/шукаю", true, "/me/feed")]
    [InlineData("/%D1%88%D1%83%D0%BA%D0%B0%D1%8E?city=kyiv", true, "/me/feed")]
    [InlineData("/s/lotus/шукаю?sent=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b", true, "/s/lotus")]
    [InlineData("/p/olena-koval/%D1%88%D1%83%D0%BA%D0%B0%D1%8E", true, "/p/olena-koval")]
    [InlineData("/s//шукаю", false, null)]
    [InlineData("/x/lotus/шукаю", false, null)]
    [InlineData("/s/lotus/shop", false, null)]
    [InlineData("/me/requests", false, null)]
    public void TheFormOfARequest_IsKnown_AndLeadsBackToWhoseItIs(string path, bool seek, string? above)
    {
        Assert.Equal(seek, ShellTarget.IsSeek(path));
        if (seek)
            Assert.Equal((true, above), (ShellTarget.Draws(path), ShellTarget.AboveSeek(path)));
    }

    [Theory]
    [InlineData("/p/olena-koval?book=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b", "/p/olena-koval?event=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b")]
    [InlineData("/p/olena-koval?book=soon", null)]
    [InlineData("/p/olena-koval", null)]
    [InlineData("/s/lotus/book/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b", "/s/lotus?event=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b")]
    [InlineData("/s/lotus/book/soon", null)]
    [InlineData("/s/lotus/book/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/pay", null)]
    [InlineData("/s/lotus", null)]
    public void AClassBookedOverAPage_OpensThere(string href, string? inApp) => Assert.Equal(inApp, ShellTarget.InApp(href));

    // #14071 — a guest has the site's page, where a phone and a code are enough.
    [Theory]
    [InlineData("/events/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/book", true, "/me/feed?event=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b")]
    [InlineData("/events/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/book?utm_source=x", true, "/me/feed?event=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b")]
    [InlineData("/events/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/book", false, null)]
    [InlineData("/events/soon/book", true, null)]
    [InlineData("/events/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b", true, null)]
    [InlineData("/me/event/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b", false, "/me/feed?event=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b")]
    public void AClassWithNoSpace_OpensInTheAppForASignedInPerson(string href, bool signedIn, string? inApp)
    {
        Assert.Equal(inApp, ShellTarget.InApp(signedIn, href));
        if (!signedIn && inApp is null)
            Assert.False(ShellTarget.Draws(href));
    }

    // #13832: a page added to the app and not to the rule would open in the browser.
    [Fact]
    public void EveryPageOfTheApp_IsKnownToTheRule()
    {
        var pages = Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src", "App", "FlowOS.App", "Components", "Pages"), "*.razor")
            .SelectMany(File.ReadLines)
            .Where(line => line.StartsWith("@page ", StringComparison.Ordinal))
            .Select(line => line.Split('"')[1])
            .ToList();

        Assert.Contains("/me/feed", pages);
        Assert.All(pages, page => Assert.True(ShellTarget.Draws(page.Replace("{PlanId:guid}", Guid.Empty.ToString(), StringComparison.Ordinal)), page));
    }

    private static string RepoRoot()
    {
        for (var at = new DirectoryInfo(AppContext.BaseDirectory); at is not null; at = at.Parent)
        {
            if (File.Exists(Path.Combine(at.FullName, "FlowOS.sln")))
                return at.FullName;
        }

        throw new InvalidOperationException("The repository root was not found.");
    }
}
